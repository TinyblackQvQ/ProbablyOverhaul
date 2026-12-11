using ProbablyOverhaul.Players;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace ProbablyOverhaul.InputChecks;

// The probe loads its own fixture in the shared test installation.
public sealed class InputCheckMod : IMod
{
    public void Init(ModManifest m) {}
    public void OnDisable() {}
    public void OnEnable()
    {
        if (!Environment.GetCommandLineArgs().Contains("-po-input-check")) return;
        var installed=ModHelper.Lookup<InstalledGameContent>(InstalledGameContent.ModId,InstalledGameContent.ServiceKey);
        var go=new GameObject("PO input verification");
        Object.DontDestroyOnLoad(go);
        var runner=go.AddComponent<InputScenarios>();
        installed.Register(new MountedShop(scene => runner.Scene=scene));
        runner.Install(installed);
    }
    sealed class MountedShop : ContentMod
    {
        readonly Action<UnityShopScene> enter;
        internal MountedShop(Action<UnityShopScene> enter) : base("input_check") { this.enter=enter; }
        public override void ConfigureRegistration(RegistrationPlan p)
        {
            InputScenarios.ObserveSounds(p);
            if (InputScenarios.CheckHostCore) InputScenarios.RegisterHostCore(p);
            p.OnPostRegister(BuiltInFlows.Scenes,w=>w.Scenes.Get<UnityShopScene>(ShopSession.StoreScene).Extend(enter));
        }
    }
}

internal sealed partial class InputScenarios : MonoBehaviour
{
    internal UnityShopScene Scene;
    private InstalledGameContent installed;
    private PointerDevice pointer;
    private GameRun fixture;
    internal void Install(InstalledGameContent content) { installed=content; StartCoroutine(Run()); }
    private static ResourceId Id(string path)=>ResourceId.Parse("ps::"+path);
    private static void Check(bool value,string message)
    {
        if (!value) throw new InvalidOperationException(message);
        Debug.Log("[PO.InputCheck] PASS "+message);
    }
    private IEnumerator Run()
    {
        var tasks=new Stack<IEnumerator>(); tasks.Push(Scenarios()); float start=Time.realtimeSinceStartup;
        while(tasks.Count>0)
        {
            object step=null;
            try
            {
                if (Time.realtimeSinceStartup-start>180) throw new TimeoutException("waiting for UI");
                var task=tasks.Peek();
                if (!task.MoveNext()) { tasks.Pop(); continue; }
                step=task.Current;
                if(step is IEnumerator nested) { tasks.Push(nested); continue; }
            }
            catch(Exception e) { Debug.LogError("[PO.InputCheck] FAILED "+e); pointer?.Detach(); Application.Quit(2); yield break; }
            yield return step;
        }
        pointer.Detach(); Debug.Log("[PO.InputCheck] COMPLETE"); Application.Quit();
    }
    private IEnumerator Scenarios()
    {
        InstalledRunMenu menu=null;
        while(!installed.IsReady || !(menu=Object.FindObjectOfType<InstalledRunMenu>()) || !(Object.FindObjectOfType<UnitySceneApplication>()?.Host?.Active is MainMenuScene)) yield return null;
        var content=installed.Framework;
        var setup=new NewGameSetup(content.NewGame,content.Perks,false);
        bool machineViews = Environment.GetCommandLineArgs().Contains("-po-machine-views");
        bool buyout = Environment.GetCommandLineArgs().Contains("-po-buyout-save");
        setup.TrySelectScenario(Id(machineViews ? "scenario/chemist" : "scenario/apprentice")); setup.SelectDifficulty(Id("difficulty/normal")); setup.TrySetSkipIntro(true);
        if (CheckHostCore)
        {
            Check(setup.TrySetMode(HostMode, true) && setup.TryTogglePerk(HostPerk), "select the registered mode and a starting perk");
        }
        var saves = new RunSaveLibrary(System.IO.Path.Combine(ModHelper.GetModDataFolder("tinyblack.po.uiinputs"), "Runs"));
        var slot = CheckHostCore || buyout ? Guid.NewGuid() : new Guid("9ab7caea-79da-4fa7-ae4c-b02e06cf9235");
        using (var seed = GameRun.Create(setup.CreateRequest(), content, CheckHostCore ? HostOwner : Player.DefaultOwnerId))
        {
            if (CheckHostCore) seed.Player.Get<IPlayerWallet>().SetBalance(HostBalance);
            if (buyout)
            {
                seed.SetDay(seed.Shop.GetLease().DueDay);
                seed.Player.Get<IPlayerWallet>().SetBalance(50000);
            }
            saves.Save(slot, seed, PlayerStore.VERSION, LocHelper.GetCurrentLocaleCode(), 1);
        }
        var revision = saves.ListSlots().Single(saved => saved.Id == slot).Latest.Id;
        typeof(InstalledRunMenu).GetField("saves", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(menu, saves);
        typeof(InstalledRunMenu).GetMethod("Begin", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(menu, new object[]{null, slot, revision});
        while(Scene==null || !Scene.WindowRoot) yield return null;
        fixture=(GameRun)typeof(InstalledRunMenu).GetField("run",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(menu);
        for(int i=0;i<12;i++) yield return null;
        pointer=gameObject.AddComponent<PointerDevice>(); pointer.Attach();
        if (buyout) { yield return BuyoutSave(menu, saves, slot, revision); yield break; }
        if (CheckHostCore) { yield return HostCore(saves, slot); yield break; }
        if (Environment.GetCommandLineArgs().Contains("-po-summary-views")) { yield return SummaryViews(); yield break; }
        if (Environment.GetCommandLineArgs().Contains("-po-counter-effects")) { yield return CounterEffects(); yield break; }
        if (Environment.GetCommandLineArgs().Contains("-po-heating-view")) { yield return HeatingPlateView(); yield break; }
        if (machineViews) { yield return MachineViews(); yield break; }
        yield return ExchangeSheet();
        if (Environment.GetCommandLineArgs().Contains("-po-views-only"))
        {
            yield return AppraisalTypes();
            fixture.SetDay(2);
            Scene.Session.Player.Get<IPlayerWallet>().SetBalance(100000);
            Check(Scene.Session.Get<ShopTravel>().TryTravelTo(Id("outside_destination/dr_jackson")), "enter Jackson for the capture");
            Check(Scene.Session.Get<ShopCounterTrade>().CanDiscussTrade,"the wall tablet is available directly on arrival");
            yield return CaptureJackson(Scene.Session);
            yield break;
        }
        yield return CounterPresentation();
        yield return AppraisalTypes();
        yield return CoordinatorSettings();
        yield return Wilde();
        yield return ShopAndMachineAudio();
        yield return Machine();
        yield return RechargerPanel();
        yield return TabletVisitorNames();
        yield return ArrestEscort();
        yield return Ground();
        yield return Market();
    }
    private IGameItem Item(string id)=>installed.Framework.ItemFactory.Create(Id("item/"+id));
    private static IEnumerator Screenshot(string name)
    {
        string output=System.IO.Path.Combine(ViewCapture.OutputDirectory(System.IO.Path.GetDirectoryName(Application.dataPath)),"ui-check-"+name+".png");
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(output);
        yield return null;
    }
    private IEnumerator Machine()
    {
        var shop=Scene.Session;
        var cage=Item("animal_cage"); var rat=Item("rat");
        Check(shop.Counter.PlaceInFirstSpace(cage),"place cage fixture");
        var view=(ItemInventoryWindow)ItemInventoryWindow.FromItem(cage);
        Check(cage.Storage.TryPutItem(rat,view.Layout.Region(2).Start),"place original rat");
        Scene.DoubleClickItem(new ShopWindowTarget(ShopArea.Counter,cage),null); yield return null;
        var slots=Scene.WindowRoot.GetComponentsInChildren<ShopInnerSlot>().Where(c=>c.Target.Item==cage && c.Section==2).ToList();
        var filled=slots.First(c=>c.Item==rat && c.Index!=c.MainIndex);
        yield return pointer.Click(filled,1);
        Check(Scene.Windows.IsOpen(ShopWindows.ItemMenu),"right click on the secondary occupied cell opens the rat menu");
        yield return Screenshot("machine-context");
        Scene.Windows.Close(ShopWindows.ItemMenu);
        yield return pointer.Click(slots.First(s=>s.Item==null),1);
        var labels=Scene.WindowRoot.GetComponentsInChildren<Button>().Where(b=>b.transform.parent.name=="Actions")
            .ToDictionary(b=>b.GetComponentInChildren<TMPro.TMP_Text>().text);
        string ActionName(string id)=>shop.Texts.Bind(ItemActionText.Menu,id).Value;
        Check(labels.ContainsKey(ActionName("sort_bottom")) && !labels.ContainsKey(ActionName("open")) &&
            !labels.ContainsKey(ActionName("unload")) && !labels.ContainsKey(ActionName("pin")),
            "empty machine grid offers region sorting without host-item commands");
        yield return pointer.Click(labels[ActionName("sort_bottom")]);
        Check(view.Layout.TryGetPlacement(rat,out var sorted) && sorted.OriginIndex!=view.Layout.Region(2).Start,
            "sorting in the real cage menu moves the rat inside the selected region");
        var socket=Scene.WindowRoot.GetComponentsInChildren<ShopInnerSlot>().First(s=>s.Target.Item==cage && s.Section==0 && s.Index>=0);
        yield return pointer.Click(socket,1);
        Check(!Scene.Windows.IsOpen(ShopWindows.ItemMenu),"empty dedicated machine socket does not show host commands or sorting");
        Scene.DoubleClickItem(new ShopWindowTarget(ShopArea.Counter,cage),null); yield return null;
    }
    private IEnumerator Ground()
    {
        var shop=Scene.Session;
        if(!shop.Get<ShopStorefront>().IsShutterOpen)shop.Get<ShopStorefront>().SetShutterOpen(true);
        while(!shop.Get<ShopStorefront>().CanCloseShutter && shop.Get<ShopVisitQueue>().TryCallNext())
        {
            for(int i=0;i<25 && shop.Get<DialogueSession>().IsActive;i++) shop.Get<DialogueSession>().Advance();
            if(!shop.TryDismissCustomer())break;
        }
        shop.Get<ShopStorefront>().SetShutterOpen(false);
        yield return WednesdayTransitCard();
        Check(shop.Get<ShopTravel>().TryTravelTo(Id("outside_destination/dumping_ground")),"enter dumping ground");
        var a=Item("water_test_strip"); var b=Item("water_test_strip");
        var grid=shop.Get<ShopTravel>().OutingGround;
        Check(grid.Place(a,1,0) && grid.Place(b,2,0),"place two separate items with free cells before and after them");
        yield return null; yield return null;
        var hit=Scene.TravelLayer.GetComponentsInChildren<OutingGridInput>().Single(o=>o.Pocket==OutingPocket.Ground);
        Vector2 At(float x,float y)
        {
            var r=hit.Rect.rect;
            return pointer.Screen(hit.Rect,new Vector2(r.xMin+x*r.width/hit.Width,r.yMax-y*r.height/hit.Height));
        }
        yield return pointer.Drag(hit,At(.18f,.15f),At(3.77f,.87f));
        var field=typeof(OutingWindow).GetField("selection",BindingFlags.Instance|BindingFlags.NonPublic);
        var retained=(HashSet<IGameItem>)field.GetValue(hit.Owner);
        Check(retained.Count==2 && retained.Contains(a) && retained.Contains(b),"marquee ending over empty floor retains both selected items after release");
        yield return Screenshot("ground-selection");
        yield return pointer.Drag(hit,At(1.4f,.4f),At(1.4f,1.4f));
        Check(grid.GetItem(1,1)==a && grid.GetItem(2,1)==b,"dragging one of the selected items moves both on the ground");
        yield return GroundPointerChecks();
        yield return GroundContainerChecks(a,b);
        Check(shop.Get<ShopTravel>().TryReturnFromOutside(true),"return from scavenging");
        fixture.SetDay(2);
        yield return null;
    }
    private IEnumerator Market(bool resize = true, bool quitAtMerchant = false)
    {
        var shop=Scene.Session;
        shop.Player.Get<IPlayerWallet>().SetBalance(100000);
        Check(shop.Get<ShopTravel>().TryTravelTo(Id("outside_destination/dr_jackson")),"enter Jackson's independent counters");
        Check(shop.Get<ShopCounterTrade>().CanDiscussTrade,"Jackson is open for trade on arrival");
        yield return CaptureJackson(shop);
        for(int n=0;n<128 && shop.Get<ShopCounterTrade>().MerchantStockPageCount<2;n++)
            Check(shop.CurrentVisit.Get<ICustomerStock>().TryOffer(Item("animal_cage")),"offer a stock fixture");
        Check(shop.Get<ShopCounterTrade>().MerchantStockPageCount>=2,"stock overflows the first page");
        yield return null; yield return null;
        var layer=Scene.TravelLayer;
        var area=layer.Find("Merchant counters") as RectTransform;
        var front=area.Find("FrontCounter") as RectTransform; var back=area.Find("Counter") as RectTransform;
        var reference=AfterhourLocation.Get("dr_jackson");
        void CheckViewport()
        {
            var viewport=area.rect;
            Check(front.anchoredPosition==reference.GetFrontCounterPosition((int)viewport.width,(int)viewport.height) + new Vector2(2,-2) &&
                  back.anchoredPosition==reference.GetBackCounterPosition((int)viewport.width,(int)viewport.height) + new Vector2(2,-2),"both counter positions match native coordinates "+viewport.size);
        }
        CheckViewport();
        VerifyJacksonControls(shop,area);
        yield return Screenshot("jackson");
        var tablet=layer.GetComponentsInChildren<Button>().Single(b=>b.name=="Trade tablet");
        yield return pointer.Click(tablet);
        Check(Scene.Windows.IsOpen(ShopWindows.Trade),"Jackson's pictured tablet receives a click");
        if (quitAtMerchant) yield break;
        var buttons=Scene.WindowRoot.GetComponentsInChildren<Button>();
        var next=buttons.Single(b=>b.name=="Stock ▶"); var prev=buttons.Single(b=>b.name=="Stock ◀");
        Check(!prev.interactable && next.interactable,"first page disables previous and enables next");
        yield return Screenshot("paging");
        yield return pointer.Click(next);
        Check(shop.Get<ShopCounterTrade>().MerchantStockPage==2 && prev.interactable,"next page responds to mouse");
        if (resize) yield return ResizeJackson(shop, area, tablet);
        CheckViewport();
        prev=Scene.WindowRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Stock ◀");
        yield return pointer.Click(prev);
        Check(shop.Get<ShopCounterTrade>().MerchantStockPage==1,"previous page returns to one");
        var offer=shop.FrontCounter.Placed.First(p=>shop.Counter.FindInput(p.Item)>=0 && shop.HomeGrid(ShopArea.Counter).FindInput(p.Item)>=0);
        var previousOwner = offer.Item.OwnerId;
        int index=shop.Counter.FindInput(offer.Item);
        Check(shop.TryMove(ShopArea.FrontCounter,offer.MainIndex%shop.FrontCounter.Width,offer.MainIndex/shop.FrontCounter.Width,
                 ShopArea.Counter,index%shop.Counter.Width,index/shop.Counter.Width),"weigh one real item");
        yield return null; yield return null;
        var quote=shop.Get<ShopCounterTrade>().QuoteWeighedPurchase();
        Check(quote!=null && quote.Count==1,"weighed purchase has one item");
        Check(VisitTradeStock.Contains(shop.CurrentVisit, offer.Item) && Nullable.Equals(previousOwner, offer.Item.OwnerId),
            "weighing keeps the item in the current visit's stock and ownership");
        long balance=shop.Player.Get<IPlayerWallet>().Balance;
        var actions=Scene.WindowRoot.GetComponentsInChildren<Button>().Where(b=>b.transform.parent.name=="Actions" && b.interactable).ToList();
        Check(actions.Count>0,"checkout action enabled");
        yield return pointer.Click(actions[0]);
        Check(shop.Player.Get<IPlayerWallet>().Balance==balance-quote.Price && !VisitTradeStock.Contains(shop.CurrentVisit, offer.Item) &&
            shop.Player.OwnerId.Equals(offer.Item.OwnerId),"one checkout click pays the quote, releases visit stock and transfers ownership");
        yield return new WaitForEndOfFrame();
        VerifyJacksonControls(shop,area);
        Scene.Windows.Close(ShopWindows.Trade);
        yield return Screenshot("jackson-after-checkout");
        yield return JacksonReturn(shop, area, offer.Item);
        Check(shop.CurrentVisit == null && !shop.Get<ShopTravel>().HasMerchantCounters && shop.Player.OwnerId.Equals(offer.Item.OwnerId),
            "return releases the merchant visit and counters and retains the purchased item's title");
    }
}
