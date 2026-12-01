using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using DseCecil;
using DseCecil.Cil;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using UnityEngine;

namespace ProbablyOverhaul.InputChecks;

internal static class Offline
{
    private static ResourceId Id(string key)=>ResourceId.Parse("ps::"+key);
    private static void Check(bool ok,string message){if(!ok) throw new InvalidOperationException(message);Console.WriteLine("PASS "+message);}
    static int Main(string[] args)
    {
        string game=Path.GetFullPath(args[0]), package=Path.GetFullPath(args[1]);
        AssemblyLoadContext.Default.Resolving+=(c,n)=>{
            foreach(string dir in new[]{package,game})
            {
                string path=Path.Combine(dir,n.Name+".dll"); if(File.Exists(path))return c.LoadFromAssemblyPath(path);
            }
            return null;
        };
        VerifyRoutes(game);
        VerifyShop(package);
        return 0;
    }
    // These are compiled input-route checks. Pixel rendering and pointer hits are exercised by the Unity mod separately.
    private static void VerifyRoutes(string game)
    {
        using var core=ModuleDefinition.ReadModule(typeof(UnityShopScene).Assembly.Location);
        using var native=ModuleDefinition.ReadModule(Path.Combine(game,"UnityEngine.UI.dll"));
        static IEnumerable<MethodDefinition> Methods(TypeDefinition t) =>
            t.Methods.Concat(t.NestedTypes.SelectMany(Methods));
        static bool Calls(MethodDefinition method,string target)=>method.HasBody &&
            method.Body.Instructions.Any(i=>i.Operand is MemberReference m && m.Name==target);
        TypeDefinition T(string shortName)=>core.Types.Single(t=>t.Name==shortName);
        var mouse=native.Types.Single(t=>t.Name=="StandaloneInputModule");
        Check(Methods(mouse).Any(m=>Calls(m,"get_eligibleForClick") && Calls(m,"get_pointerClickHandler")),
            "installed Unity mouse release checks click eligibility before dispatching a click");
        var begin=T("OutingWindow").Methods.Single(m=>m.Name=="Begin");
        Check(begin.Body.Instructions.Any(i=>i.Operand is MethodReference f && f.Name=="set_eligibleForClick" &&
            i.Previous.OpCode.Code==Code.Ldc_I4_0),"outing Begin disables click eligibility on the accepted drag");
        var click=T("ShopInnerSlot").Methods.Single(m=>m.Name=="OnPointerClick");
        Check(Calls(click,"ClearQuickTool") && Calls(click,"ShowItemMenu"),"machine slot click dispatches to tool cancellation and the item menu");
        var scene=T("UnityShopScene");
        var menu=scene.Methods.Single(m=>m.Name=="ShowItemMenu" && m.Parameters[0].ParameterType.Name=="ShopInnerSlot");
        Check(Calls(menu,"ShowOrganization") && Calls(menu,"ShowItemMenu"),"empty slots route to organization or host actions and occupied slots route to the child menu");
        var tablet=T("ShopTradeWindow");
        Check(Methods(tablet).Any(m=>Calls(m,"TryShowMerchantStockPage")) && Methods(tablet).Any(m=>Calls(m,"Exchange")),
            "installed tablet controls bind stock navigation and quote settlement");
        Check(Methods(scene).Any(m=>m.Name=="ShowDestination" && Calls(m,"OpenTrade")) && Methods(T("VanillaTransitLayout")).Any(m=>Calls(m,"GetFrontCounterPosition") && Calls(m,"GetBackCounterPosition")),
            "destination tablet binds OpenTrade and uses the two installed REV13 position callbacks");
        var refLayout=new DrJacksonLocation();
        var layout=ProbablyOverhaul.Adapters.Vanilla.VanillaTransitLayout.MerchantStage(default,refLayout);
        foreach(var (w,h) in new[]{(768,432),(1366,768),(1920,1080)})
        {
            var positions=new Dictionary<ShopArea,Vector2>();
            layout.PositionCounters(new Vector2(w,h),positions.Add);
            Check(positions.Count==2 && positions[ShopArea.FrontCounter]==refLayout.GetFrontCounterPosition(w,h) &&
                positions[ShopArea.Counter]==refLayout.GetBackCounterPosition(w,h),
                $"viewport {w}x{h} assigns front {positions[ShopArea.FrontCounter]} and back {positions[ShopArea.Counter]} to the proper tables");
        }
    }
    private sealed class MenuCapture : IShopItemMenu
    {
        internal IGameItem Target; internal IReadOnlyList<ItemContextAction> Actions;
        public void Show(IGameItem item,Vector2 _,IReadOnlyList<ItemContextAction> actions){Target=item; Actions=actions;}
        public void Mount(WindowHost host) {}
        public void Unmount() {}
    }
    private static void VerifyShop(string package)
    {
        using var events=new EventBus(e=>throw e);
        var assets=new AssetCatalog(packageRoots:new Dictionary<string,string>{{ResourceId.VanillaSource,package}});
        var content=new ContentRegistration(new ItemRegistry(),events,assets);
        content.Load(new ContentMod[]{new BaseGameContent()});
        var setup=new NewGameSetup(content.NewGame,content.Perks,false);
        setup.TrySelectScenario(Id("scenario/apprentice")); setup.SelectDifficulty(Id("difficulty/normal")); setup.TrySetSkipIntro(true);
        using var run=GameRun.Create(setup.CreateRequest(),content);
        var shop=run.Shop;
        var runtime=new ProbablyOverhaul.Runtime.ItemRuntimeContext(events);
        run.Mount(runtime);shop.Mount(runtime);
        IGameItem Item(string key)=>content.ItemFactory.Create(Id("item/"+key));
        var cage=Item("animal_cage");var rat=Item("rat");
        Check(shop.Counter.PlaceInFirstSpace(cage),"place machine");
        var layout=((ItemInventoryWindow)ItemInventoryWindow.FromItem(cage)).Layout;
        int slot=layout.Region(2).Start;
        Check(cage.Storage.TryPutItem(rat,slot),"place live rat in a machine");
        var frame=new UnityShopScene();
        typeof(UnityShopScene).GetField("shop",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(frame,shop);
        using var windows=new WindowHost(frame);
        typeof(UnityShopScene).GetProperty("Windows").SetValue(frame,windows);
        var capture=new MenuCapture();
        windows.Register(ShopWindows.ItemMenu,()=>capture);
        var host=new ShopWindowTarget(ShopArea.Counter,cage);
        var child=new ShopWindowTarget(host,cage.Storage,slot,rat);
        frame.ShowItemMenu(child,Vector2.zero,null);
        Check(capture.Target==rat && capture.Actions.Any(a=>a.Available?.Invoke()!=false),"machine child opens its own menu with available actions");
        frame.ShowItemMenu(host,Vector2.zero,null);
        Check(capture.Target==cage && capture.Actions.Any(a=>a.Available?.Invoke()!=false),"machine host has its own usable actions");
        shop.SetShutterOpen(true);
        while(!shop.CanCloseShutter && shop.TryCallNextCustomer())
        {
            for(int line=0;line<25 && shop.Conversation.IsActive;line++) shop.Conversation.Advance();
            if(!shop.TryDismissCustomer())break;
        }
        shop.SetShutterOpen(false);
        Check(shop.TryTravelTo(Id("outside_destination/dumping_ground")),"travel to scavenging");
        var ground=shop.OutingGround;
        var a=Item("water_test_strip"); var b=Item("water_test_strip");
        Check(ground.Place(a,1,0) && ground.Place(b,2,0),"place two fixture items");
        Check(shop.TryOutingSurface(OutingPocket.Ground,out var surface) &&
            shop.TryPlaceSelection(surface,surface,new HashSet<IGameItem>{a,b},default,0,1) &&
            ground.GetItem(1,1)==a && ground.GetItem(2,1)==b && ground.GetItem(1,0)==null && ground.GetItem(2,0)==null,"scavenging handles the two selected items through normal drop settlement");
        Check(shop.TryReturnFromOutside(true),"return from ground");
        run.SetDay(2); // Jackson is closed on Monday, the first day.
        shop.Player.SetCredits(100000);
        Check(shop.TryTravelTo(Id("outside_destination/dr_jackson")),"enter Jackson");
        for(int i=0; i<25 && shop.Conversation.IsActive;i++)shop.Conversation.Advance();
        Check(shop.CanDiscussTrade,"finish Jackson opening dialogue");
        for(int i=0;i<128 && shop.MerchantStockPageCount<2;i++)
            if(!shop.OfferCounterItem(Item("animal_cage")))throw new Exception("could not add stock");
        Check(shop.MerchantStockPageCount>=2 && !shop.TryShowMerchantStockPage(0),"overflow available and page 0 rejected");
        var first=shop.FrontCounter.Placed.Where(p=>shop.IsCustomerStock(p.Item)).Select(p=>p.Item).ToHashSet();
        Check(first.Count>0 && shop.TryShowMerchantStockPage(2) && shop.FrontCounter.Placed.Any(p=>!first.Contains(p.Item)),
            "second page displays other registered stock");
        Check(shop.TryShowMerchantStockPage(1) && first.SetEquals(shop.FrontCounter.Placed.Where(p=>shop.IsCustomerStock(p.Item)).Select(p=>p.Item)),
            "return to the first page restores the same lot");
        var offer=shop.FrontCounter.Placed.First(p=>shop.IsCustomerStock(p.Item) && shop.Counter.FindInput(p.Item)>=0);
        int target=shop.Counter.FindInput(offer.Item);
        Check(shop.TryMove(ShopArea.FrontCounter,offer.MainIndex%shop.FrontCounter.Width,offer.MainIndex/shop.FrontCounter.Width,
            ShopArea.Counter,target%shop.Counter.Width,target/shop.Counter.Width),"weigh the selected Jackson offer");
        var quote=new ShopTabletQuote(shop,shop.ShowingCustomerOffer());
        Check(quote.Merchant && quote.Weighed.Count==1 && quote.Weighed.Price>0,"actual tablet quote recognises the single item");
        long funds=shop.Player.Credits;
        Check(quote.Exchange(false) && shop.Player.Credits==funds-quote.Weighed.Price && !shop.IsCustomerStock(offer.Item) &&
            !quote.Exchange(false),"one checkout settles price, transfers ownership and rejects the stale quote");
    }
}
