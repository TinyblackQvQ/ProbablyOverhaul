using ProbablyOverhaul.Dialogue;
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
using ProbablyOverhaul.Players;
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
        var scene=T("UnityShopScene");
        var secondary=scene.Methods.Single(m=>m.Name=="CancelSecondaryAction");
        var cancel=click.Body.Instructions.Single(i=>i.Operand is MethodReference m && m.Name==secondary.Name);
        var show=click.Body.Instructions.Single(i=>i.Operand is MethodReference m && m.Name=="ShowItemMenu");
        Check(cancel.Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S && cancel.Offset < show.Offset &&
            ((Instruction)cancel.Next.Operand).OpCode.Code==Code.Ret &&
            Calls(secondary,"CancelMode") && Calls(secondary,"ClearQuickTool"),
            "machine right-click consumes coordinator picking or the current tool before opening its item menu");
        var menu=scene.Methods.Single(m=>m.Name=="ShowItemMenu" && m.Parameters[0].ParameterType.Name=="ShopInnerSlot");
        Check(Calls(menu,"CanOrganize") && Calls(menu,"ShowOrganization") && Calls(menu,"ShowItemMenu"),
            "empty slots resolve their own region's organization and occupied slots resolve the child menu");
        var tablet=T("ShopTradeWindow");
        Check(Methods(tablet).Any(m=>Calls(m,"TryShowMerchantStockPage")) && Methods(tablet).Any(m=>Calls(m,"Exchange")),
            "installed tablet controls bind stock navigation and quote settlement");
        Check(Methods(scene).Any(m=>m.Name=="ShowDestination" && Calls(m,"ShowMerchantView")) &&
            Methods(scene).Any(m=>m.Name=="ShowMerchantView" && Calls(m,"OpenTrade") && Calls(m,"RequestReturn")) &&
            Methods(T("VanillaTransitLayout")).Any(m=>Calls(m,"GetFrontCounterPosition") && Calls(m,"GetBackCounterPosition")),
            "destination tablet binds OpenTrade and uses the two installed REV13 position callbacks");
        var refLayout=new DrJacksonLocation();
        var layout=ProbablyOverhaul.Adapters.Vanilla.VanillaTransitLayout.MerchantStage(refLayout);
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
        var region=layout.Region(2);
        Check(InventoryOrganization.CanOrganize(cage.Storage,layout,2) && !InventoryOrganization.CanOrganize(cage.Storage,layout,0),
            "cage storage offers sorting and its dedicated dispenser socket does not");
        Check(InventoryOrganization.TrySort(cage.Storage,layout,region,layout.VisibleWidth(2),InventoryOrder.Bottom,true,out var undo) &&
            layout.TryGetPlacement(rat,out var sorted) && sorted.OriginIndex!=slot && InventoryOrganization.Rearrange(cage.Storage,region,undo) &&
            layout.TryGetPlacement(rat,out var restored) && restored.OriginIndex==slot,"machine region sorts then undoes without exporting the animal");
        var map=shop.Get<InventoryWindowPositions>();
        map.Track(cage,10,-9)(63,-45);
        using (var loaded=GameRun.Restore(run.SaveData(),content))
        {
            var restoredCage=loaded.Shop.Counter.ContainedItems.Single(item=>item.Definition.Id.Equals(cage.Definition.Id));
            Check(loaded.Shop.Get<InventoryWindowPositions>().TryGet(restoredCage,out var position) && position == (63,-45),
                "saving an open machine window preserves its dragged position on the restored instance");
        }
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        while(!shop.Get<ShopStorefront>().CanCloseShutter && shop.Get<ShopVisitQueue>().TryCallNext())
        {
            for(int line=0;line<25 && shop.Get<DialogueSession>().IsActive;line++) shop.Get<DialogueSession>().Advance();
            if(!shop.TryDismissCustomer())break;
        }
        shop.Get<ShopStorefront>().SetShutterOpen(false);
        Check(shop.Get<ShopTravel>().TryTravelTo(Id("outside_destination/dumping_ground")),"travel to scavenging");
        var ground=shop.Get<ShopTravel>().OutingGround;
        var a=Item("water_test_strip"); var b=Item("water_test_strip");
        Check(ground.Place(a,1,0) && ground.Place(b,2,0),"place two fixture items");
        Check(shop.Get<ShopTravel>().TryOutingSurface(OutingPocket.Ground,out var surface) &&
            shop.TryPlaceSelection(surface,surface,new HashSet<IGameItem>{a,b},default,0,1) &&
            ground.GetItem(1,1)==a && ground.GetItem(2,1)==b && ground.GetItem(1,0)==null && ground.GetItem(2,0)==null,"scavenging handles the two selected items through normal drop settlement");
        var bag=Item("fanny_pack");
        Check(shop.Get<ShopTravel>().DropOnOutingGround(bag) && shop.Get<ShopTravel>().TryMoveOutingItem(bag,OutingPocket.LeftHand),"collect a storage item from the dump into a free hand");
        var bagTarget=new ShopWindowTarget(OutingPocket.LeftHand,bag);
        var plain=((ItemInventoryWindow)ItemInventoryWindow.FromItem(bag)).Layout;
        var inside=new InventorySurface(shop,bagTarget,plain,bag.Storage,0);
        var p=ground.Position(a);
        Check(shop.Get<ShopItemActions>().CanOpenWindow(bagTarget) && shop.TryPlaceSelection(surface,inside,new HashSet<IGameItem>{a},default,
            1-p.OriginIndex%ground.Width,1-p.OriginIndex/ground.Width) && inside.At(1,1)==a,
            "ground drop in the opened collected bag lands at the chosen cell");
        Check(shop.Get<ShopItemActions>().DropOn(new ShopWindowTarget(OutingPocket.Ground,b),bagTarget)==ItemDropResult.Accept &&
            plain.TryGetPlacement(b,out _),"dropping directly on a hand-held container uses its available storage");
        Check(shop.Get<ShopTravel>().TryMoveOutingItem(bag,OutingPocket.Ground,0,2),"return the filled bag to the ground before leaving");
        Check(shop.Get<ShopTravel>().TryReturnFromOutside(true),"return from ground");
        run.SetDay(2); // Jackson is closed on Monday, the first day.
        shop.Player.Get<IPlayerWallet>().SetBalance(100000);
        var homeCounter = shop.Counter;
        var fillers = new List<IGameItem>();
        foreach (var grid in new[] { homeCounter, shop.Storage, shop.GetGrid(ShopArea.DisplayCase) })
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                    if (grid.GetItem(x,y) == null)
                    {
                        var filler = Item("small_morsel");
                        if (!grid.Place(filler, x, y)) throw new InvalidOperationException("Could not fill the home inventory.");
                        if (grid == homeCounter) fillers.Add(filler);
                    }
        fillers[0].Destroy(); // One home cell fits the small purchase immediately on return.
        var travellingBag = Item("fanny_pack");
        var carried = Item("small_morsel");
        var material = Item("common_electronic");
        Check(travellingBag.Storage.TryPutItem(material, 0), "pack a material Jackson buys");
        Check(shop.Player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.Backpack,travellingBag) &&
            shop.Player.Get<PlayerCarryInventory>().TryEquip(CarrySlot.LeftHand,carried),"equip supplies for the merchant visit");
        Check(shop.Get<ShopTravel>().TryTravelTo(Id("outside_destination/dr_jackson"),travellingBag) &&
            shop.Player.Get<PlayerCarryInventory>()[CarrySlot.Backpack] == travellingBag &&
            shop.Player.Get<PlayerCarryInventory>()[CarrySlot.LeftHand] == carried && shop.Counter.IsEmpty,
            "enter Jackson with the selected bag and pocket item still equipped and an empty weighing counter");
        Check(shop.Get<ShopCounterTrade>().CanDiscussTrade,"Jackson's wall tablet can trade immediately after arrival");
        var counterSurface = new InventorySurface(shop, ShopArea.Counter);
        Check(shop.Get<ShopTravel>().TryOutingSurface(OutingPocket.BagContents, out var bagSurface) &&
            shop.TryPlaceSelection(bagSurface, counterSurface, new HashSet<IGameItem>{material}, default, 0, 0),
            "drag a player-owned material out of the bag onto Jackson's weighing counter");
        var sale = new ShopTabletQuote(shop, shop.Get<ShopCounterTrade>().ShowingCustomerOffer());
        long beforeSale = shop.Player.Get<IPlayerWallet>().Balance;
        Check(!sale.Merchant && sale.Sales.Count == 1 && sale.Sales[0].Item == material && sale.Total > 0 &&
            sale.Exchange(false) && shop.Player.Get<IPlayerWallet>().Balance == beforeSale + sale.Total, "Jackson pays the tablet quote for the material");
        var ids = JacksonInventory(shop);
        var required = new[] { "satchel", "storage_bay", "machine_bay", "furnace", "fridge" }
            .Where(id => shop.Player.HeldItems.Count(content.Items.Get(Id("item/"+id))) == 0).ToList();
        required.AddRange(new[] { "current_converter", "energy_credit_ext", "energy_credit", "energy_credit" });
        required.AddRange(new[] { "magnifier","labeler","labeler_blue","ingot_book","toolbox","water_guide",
            "sign_water","sign_food","sign_medical","sign_household","sign_material","black_lamp","cigarette_guide","cigarette_color" }
            .Where(id => shop.Player.HeldItems.Count(content.Items.Get(Id("item/"+id))) == 0));
        int index = -1;
        foreach (var id in required)
            if ((index = ids.IndexOf(id,index+1)) < 0) throw new InvalidOperationException("Missing or misplaced normal stock: "+id);
        Check(!ids.Contains("intake_hopper") && !ids.Contains("outlet_hopper"),"Jackson's early normal stock follows REV13 order and excludes day-21 hoppers");
        for(int i=0;i<128 && shop.Get<ShopCounterTrade>().MerchantStockPageCount<2;i++)
            if(!shop.CurrentVisit.Get<ICustomerStock>().TryOffer(Item("animal_cage")))throw new Exception("could not add stock");
        Check(shop.Get<ShopCounterTrade>().MerchantStockPageCount>=2 && !shop.Get<ShopCounterTrade>().TryShowMerchantStockPage(0),"overflow available and page 0 rejected");
        var first=shop.FrontCounter.Placed.Where(p=>VisitTradeStock.Contains(shop.CurrentVisit, p.Item)).Select(p=>p.Item).ToHashSet();
        Check(first.Count>0 && shop.Get<ShopCounterTrade>().TryShowMerchantStockPage(2) && shop.FrontCounter.Placed.Any(p=>!first.Contains(p.Item)),
            "second page displays other registered stock");
        Check(shop.Get<ShopCounterTrade>().TryShowMerchantStockPage(1) && first.SetEquals(shop.FrontCounter.Placed.Where(p=>VisitTradeStock.Contains(shop.CurrentVisit, p.Item)).Select(p=>p.Item)),
            "return to the first page restores the same lot");
        var offer=shop.FrontCounter.Placed.First(p=>VisitTradeStock.Contains(shop.CurrentVisit, p.Item) && p.Item.Shape.Grid.Width * p.Item.Shape.Grid.Height > 1 && shop.Counter.FindInput(p.Item)>=0);
        var shelf = new InventorySurface(shop, ShopArea.FrontCounter);
        Check(shop.Get<ShopTravel>().TryOutingSurface(OutingPocket.Ground, out var marketGround) &&
            !shop.MayTransfer(shelf, marketGround, offer.Item) && !shop.MayTransfer(shelf, bagSurface, offer.Item),
            "unpaid shelf stock cannot move to personal storage or ground");
        int target=shop.Counter.FindInput(offer.Item);
        Check(shop.MayTransfer(shelf, counterSurface, offer.Item) && shop.TryPlaceSelection(shelf, counterSurface,
            new HashSet<IGameItem>{offer.Item}, default, target%shop.Counter.Width - offer.OriginIndex%shop.FrontCounter.Width,
            target/shop.Counter.Width - offer.OriginIndex/shop.FrontCounter.Width) && VisitTradeStock.Contains(shop.CurrentVisit, offer.Item),
            "weigh the selected Jackson offer through the drag path, retaining merchant title");
        var quote=new ShopTabletQuote(shop,shop.Get<ShopCounterTrade>().ShowingCustomerOffer());
        Check(quote.Merchant && quote.Weighed.Count==1 && quote.Weighed.Price>0,"actual tablet quote recognises the single item");
        long funds=shop.Player.Get<IPlayerWallet>().Balance;
        Check(quote.Exchange(false) && shop.Player.Get<IPlayerWallet>().Balance==funds-quote.Weighed.Price && !VisitTradeStock.Contains(shop.CurrentVisit, offer.Item) &&
            !quote.Exchange(false),"one checkout settles price, transfers ownership and rejects the stale quote");
        var purchased = offer.Item;
        var small = Item("small_morsel");
        bool boughtSmall = false;
        using (shop.Events.Subscribe<ShopStockOffer>(listing =>
        {
            if (ReferenceEquals(listing.Item, small)) boughtSmall = listing.TryPurchase(1);
        }))
            Check(shop.CurrentVisit.Get<ICustomerStock>().TryOffer(small) && boughtSmall,
                "buy one small item with the rest of the personal inventory full");
        var unpaid = shop.FrontCounter.Placed.First(p => VisitTradeStock.Contains(shop.CurrentVisit, p.Item)).Item;
        Check(shop.Get<ShopTravel>().TryMoveOutingItem(carried,OutingPocket.Ground,0,0) && !shop.Get<ShopTravel>().TryReturnFromOutside() &&
            shop.Get<ShopTravel>().OutingGround.Contains(carried), "goods left on Jackson's ground require the destination's return confirmation");
        Check(shop.Get<ShopTravel>().TryReturnFromOutside(true) && carried.Lifecycle == ItemLifecycle.Alive && shop.Player.HeldItems.Contains(carried) &&
            purchased.Lifecycle == ItemLifecycle.Alive &&
            homeCounter.WaitingForSpace.Contains(purchased) && shop.Player.HeldItems.Contains(purchased),
            "paid goods left with Jackson wait on the full home counter without carry space");
        Check(homeCounter.Contains(small), "the smaller purchase occupies the available home cell upon return");
        Check(unpaid.Lifecycle == ItemLifecycle.Destroyed && !shop.Player.HeldItems.Contains(unpaid),
            "unpaid merchant stock does not return with the player");
        foreach (var filler in fillers.Skip(1)) filler.Destroy();
        shop.OnFixedUpdate(.02);
        Check(homeCounter.Contains(purchased) && !homeCounter.WaitingForSpace.Contains(purchased),
            "the same paid instance appears on the home counter when space opens");
        foreach (var id in new[] { "jackson1","jackson2","jackson_special_stock" })
            Check(shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(Id("network_upgrade/"+id)),"unlock Jackson stock tier "+id);
        run.SetDay(22); // Monday with both investments and the special-stock permission.
        Check(shop.Get<ShopTravel>().TryTravelTo(Id("outside_destination/dr_jackson")), "visit the unlocked Monday market");
        var specials = JacksonInventory(shop);
        var fixedOffers = new[] { "machine_bay_ext","storage_bay_large","energy_credit_breeder","energy_credit_breeder",
            "energy_credit_dis","energy_credit_dis","current_converter","current_converter","current_converter",
            "intake_hopper","outlet_hopper","intake_hopper","outlet_hopper","crypto_module_cmd","crypto_module_eng",
            "crypto_module_med","crypto_module_sec","crypto_module_ser","module_bay_expansion_kit","module_bay_expansion_kit",
            "module_extractor_advanced","advanced_flux_agent","turbo_booster_adv","turbo_booster_adv" };
        var modules = new[] { "node_medium","system_module_performance","system_module_efficiancy","system_module_quality",
            "system_module_overclock","system_module_eco","system_module_fineness" }.SelectMany(id => Enumerable.Repeat(id,5));
        Check(specials.SequenceEqual(fixedOffers.Concat(modules)),"all 59 special-market offers match the REV13 sequence across shelf pages");
    }

    private static List<string> JacksonInventory(ShopSession shop)
    {
        var items = new List<IGameItem>();
        for (int page=1;page<=shop.Get<ShopCounterTrade>().MerchantStockPageCount;page++)
        {
            if (!shop.Get<ShopCounterTrade>().TryShowMerchantStockPage(page)) throw new InvalidOperationException("Cannot inspect Jackson stock page "+page);
            items.AddRange(shop.FrontCounter.ContainedItems.Where(item => VisitTradeStock.Contains(shop.CurrentVisit, item)));
        }
        shop.Get<ShopCounterTrade>().TryShowMerchantStockPage(1);
        return items.OrderBy(item=>item.InstanceId).Select(item=>item.Definition.Id.Id).ToList();
    }
}
