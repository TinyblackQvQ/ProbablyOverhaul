using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Unity;

public static class ShopWindows
{
    public static readonly ResourceId ShutterConfirmation = new("ps", "window", "shutter_confirmation");
    public static readonly ResourceId RunSummary = new("ps", "window", "run_summary");
    public static readonly ResourceId Pause = new("ps", "window", "pause");
    internal static readonly ResourceId PauseSound = new("ps", "sound", "pause");
    public static readonly ResourceId Phone = new("ps", "window", "phone");
    public static readonly ResourceId Network = new("ps","window","wild_network");
    public static readonly ResourceId Calendar = new("ps", "window", "calendar");
    public static readonly ResourceId Reputation = new("ps", "window", "reputation");
    public static readonly ResourceId Outing = new("ps","window","outing_activity");
    public static readonly ResourceId Commissary = new("ps","window","commissary");
    public static readonly ResourceId Scavenging = new("ps","window","scavenging");
    public static readonly ResourceId TravelPacking = new("ps", "window", "travel_packing");
    public static readonly ResourceId AppraisalTypes = new("ps","window","appraisal_types");
    public static readonly ResourceId Orders = new("ps","window","shop_orders");
    public static readonly ResourceId Transit = new("ps", "window", "transit");
    public static readonly ResourceId NightServices = new("ps", "window", "night_services");
    public static readonly ResourceId Bargaining = new("ps", "window", "bargaining");
    public static readonly ResourceId ItemMenu = new("ps", "window", "item_context");
    public static readonly ResourceId Trade = new("ps", "window", "trade");
    internal static readonly ResourceId CalendarOpen = new("ps", "sound", "calendar/open");
    internal static readonly ResourceId CashRegister = new("ps", "sound", "cash_register");
    public static readonly ResourceId Recorder = new("ps", "window", "shop_recorder");
    public static readonly ResourceId Clientele = new("ps", "window", "shop_clientele");
    public static readonly ResourceId ModSettings = new("ps", "window", "mod_settings");
    public static event System.Action<UnityShopScene> DefaultsRegistered;
    public static void RegisterDefaults(UnityShopScene scene, Items.CategoryRegistry categories)
    {
        var visuals = scene.ViewResources;
        var windows = scene.Windows;
        if (visuals.OrderSheet != null) windows.Register(Orders, () => new ShopOrderWindow(scene));
        if (visuals.Transit?.Scavenging != null) windows.Register(Scavenging, () => new ScavengingWindow(scene, visuals.Transit.Scavenging));
        windows.Register(Commissary, () => new CommissaryWindow(scene));
        windows.Register(Outing, () => new OutingWindow(scene));
        if (visuals.Recorder != null) windows.Register(Recorder, () => new ShopRecorderWindow(scene));
        if (visuals.Clientele != null) windows.Register(Clientele, () => new ShopClienteleWindow(scene, categories));
        if (visuals.Bargaining != null) windows.Register(Bargaining, () => new ShopBargainingWindow(scene));
        windows.Register(ItemMenu, () => new ShopItemMenu(scene));
        if (visuals.ConfirmShutter != null) windows.Register(ShutterConfirmation,
            () => new ShopShutterConfirmation(visuals.ConfirmShutter, scene.WindowRoot, () => scene.ApplyShutter(false)));
        windows.Register(RunSummary, () => new ShopRunSummary(visuals, scene.Session, scene.LeaveShop, scene.Save,
            scene.Session.CanResumeAfterPurchase() ? () => scene.Session.ResumeAfterPurchase() : null));
        windows.Register(Pause, () => new ShopPauseWindow(visuals.Pause, scene, scene.LeaveShop));
        if (visuals.Reputation != null) windows.Register(Reputation, () => new ShopReputationWindow(visuals.Reputation, scene.WindowRoot, scene.Session));
        if (visuals.Transit != null) windows.Register(TravelPacking, scene.CreatePackingWindow);
        if (visuals.Transit != null) windows.Register(Transit, scene.CreateTransitWindow);
        if (visuals.Calendar != null) windows.Register(Calendar, () => new ShopCalendarWindow(scene.Session, visuals.Calendar, scene.WindowRoot, scene.SetControlHint));
        if (visuals.TradeTablet != null) windows.Register(NightServices, () => new NightServiceWindow(scene, scene.EndDay));
        if (visuals.TradeTablet != null) windows.Register(Trade, () => new ShopTradeWindow(scene.Session, scene.WindowRoot, visuals.TradeTablet.Build, scene.CommitTabletTrade));
        if (visuals.Phone != null) windows.Register(Phone, () => new ShopPhoneWindow(visuals.Phone, scene.WindowRoot, scene.Session, scene.Audio.Channel<Audio.EffectsChannel>()));
        if (visuals.PaperForm != null) windows.Register(AppraisalTypes, () => new AppraisalCertificateWindow());
        if (visuals.Network != null) windows.Register(Network, () => new NetworkWindow(scene,visuals.Network));
        var settingsRegistry = scene.Session.Catalog.Results.Get(Content.BuiltInFlows.Settings);
        if (settingsRegistry != null)
            windows.Register(ModSettings, () => new Presentation.ModSettingsWindow(
                settingsRegistry, scene.WindowRoot, () => visuals.Font,
                scene.SaveModSettings,
                null, visuals.Translate));
        DefaultsRegistered?.Invoke(scene);
    }
}

public partial class UnityShopScene
{
    public ShopViewResources ViewResources => visuals;
    internal void ShowScratchPayout(long credits) =>
        statusPanel.ShowMessage(shop.Texts.Bind(Shop.WeeklyLotteryContent.Ticket, "payout").Format(credits));
    internal void ShowOrderShortage() => statusPanel.ShowMessage(visuals.Ui("order_shortage"));
    public void LeaveShop() => leave();
    internal void SaveModSettings() => inventorySettings?.SaveSettings();
    internal void CommitTabletTrade(System.Func<bool> action) { PerformVisitAction(action); RememberQuote(); }

    private void ToggleWindow(ResourceId id)
    {
        if (!Windows.Close(id) && Windows.IsRegistered(id)) Windows.Open(id);
    }
}

internal static class ShopSounds
{
    internal static readonly ResourceId DrawSidearm = new("ps", "sound", "shotgun_pump");
    internal static readonly ResourceId Holster = new("ps", "sound", "shotgun_cock");
    internal static readonly ResourceId CounterShot = new("ps", "sound", "shotgun_fire");
    internal static readonly ResourceId PanelButton = new("ps", "sound", "shop/panel_button");
    internal static readonly ResourceId PanelBack = new("ps", "sound", "shop/panel_back");
    internal static readonly ResourceId PanelOpen = new("ps", "sound", "shop/panel_open");
    internal static readonly ResourceId PanelClose = new("ps", "sound", "shop/panel_close");
    internal static readonly ResourceId Bedroll = new("ps", "sound", "shop/bedroll");
    internal static readonly ResourceId SecurityButton = new("ps", "sound", "shop/security_button");
    internal static readonly ResourceId LampClick = new("ps", "sound", "shop/lamp_click");
    internal static readonly ResourceId TapeInsert = new("ps", "sound", "cassette_insert");
    internal static readonly ResourceId TapeRemove = new("ps", "sound", "cassette_remove");
    internal static readonly ResourceId Door = new("ps", "sound", "close_door");
    internal static readonly ResourceId Bell = new("ps", "sound", "shop/bell"), Dismiss = new("ps", "sound", "shop/dismiss"),
        Transfer = new("ps", "sound", "shop/transfer");
}
