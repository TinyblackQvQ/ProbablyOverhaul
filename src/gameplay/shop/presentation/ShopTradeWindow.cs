using System;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public interface IShopTradeWindow : IWindow
{
    void Refresh();
}

public class ShopTradeWindow : IShopTradeWindow, IWindowFocus, IPositionedWindow, I18n.ILanguageRoot, ProbablyOverhaul.Runtime.IUpdatable
{
    public ShopSession Shop => shop;
    public Items.IGameItem ExpandedItem => expanded;
    public event Action<ShopTradeWindow> Mounted;
    public event Action<ShopTradeWindow> Refreshed;
    public event Action<ShopTradeWindow> Unmounting;
    public RectTransform Surface => frame?.Root;
    private readonly ShopSession shop;
    private readonly Func<RectTransform, TradeTabletWidgets> create;
    private readonly RectTransform layer;
    private readonly Action<Func<bool>> perform;
    private WindowHost host;
    private IDisposable language;
    void I18n.ILanguageRoot.OnLanguageChanged(I18n.LanguageChange change) => languageDirty = true;
    private TradeTabletWidgets frame;
    private Items.IGameItem expanded;
    private PaperWindowLayout paper;
    private int zoom;
    private const double MinQuoteRefreshInterval = 0.1;
    private readonly System.Collections.Generic.List<Items.ItemComponents> observed = new();
    private bool quoteDirty, languageDirty;
    private double quoteCooldown;
    private ShopTabletQuote confirming;
    private void InvalidateQuote() => quoteDirty = true;
    private int drawnPage, drawnPageCount, drawnBarterVersion;
    public void OnUpdate(double elapsedSeconds)
    {
        if (quoteCooldown > 0 && elapsedSeconds > 0) quoteCooldown = Math.Max(0, quoteCooldown - elapsedSeconds);
        int barterVersion = shop.CurrentVisit?.TryGet<ICounterBarter>(out var barter) == true ? barter.Version : -1;
        bool immediate = languageDirty || drawnPage != shop.MerchantStockPage ||
            drawnPageCount != shop.MerchantStockPageCount || drawnBarterVersion != barterVersion;
        if (immediate || (quoteDirty && quoteCooldown <= 0)) Refresh();
    }
    private void ReleaseQuote()
    {
        foreach (var item in observed) item.InformationChanged -= InvalidateQuote;
        observed.Clear();
        quoteDirty = false;
    }
    internal ShopTradeWindow(ShopSession shop, RectTransform layer, Func<RectTransform, TradeTabletWidgets> create, Action<Func<bool>> perform)
    { this.shop = shop; this.layer = layer; this.create = create; this.perform = perform; }
    public void Mount(WindowHost host)
    {
        this.host = host;
        frame = create(layer);
        language = shop.Texts.MountRoot(this);
        frame.Root.anchorMin = frame.Root.anchorMax = frame.Root.pivot = new Vector2(.5f, .5f);
        paper = frame.Root.gameObject.AddComponent<PaperWindowLayout>();
        paper.Bind(frame.Root,layer,1920);
        WindowInput.Bind(frame.Root, this);
        frame.BindDrag(() => host.Focus(this));
        WindowControls.Bind(frame.closeButton, () => host.Close(this));
        WindowControls.Bind(frame.resizeButton, () => { zoom = (zoom + 1) % 3; paper.SetZoom(zoom == 0 ? 1 : zoom == 1 ? .5f : .75f); Play(ShopSounds.PanelButton); });
        foreach (var b in new[] { frame.closeButton, frame.resizeButton, frame.bargainButton }) b.navigation = new Navigation { mode = Navigation.Mode.None };
        WindowControls.Bind(frame.bargainButton, ShowBargaining);
        frame.BindStockPages(delta => Commit(() => shop.TryShowMerchantStockPage(shop.MerchantStockPage + delta)));
        frame.Root.gameObject.SetActive(true);
        Draw(false);
        Play(ShopSounds.PanelOpen);
        Mounted?.Invoke(this);
    }
    private void Play(Resources.ResourceId cue) => ((UnityShopScene)host.Scene).Audio.Channel<Audio.EffectsChannel>().Play(cue);
    public void BringToFront() => frame.Root.SetAsLastSibling();
    public void Unmount()
    {
        Unmounting?.Invoke(this);
        language?.Dispose(); language = null;
        ReleaseQuote();
        host?.Close(ShopWindows.Bargaining);
        if (frame != null) Play(ShopSounds.PanelClose);
        host = null;
        if (frame != null) { frame.Root.gameObject.SetActive(false); UnityEngine.Object.Destroy(frame.Root.gameObject); frame = null; }
        expanded = null;
    }
    public void Refresh() => Draw(true);
    private void Commit(Func<bool> action) { perform(action); if (host != null) Refresh(); }
    private void Draw(bool previouslyOpen)
    {
        ReleaseQuote();
        languageDirty = false;
        quoteCooldown = previouslyOpen ? MinQuoteRefreshInterval : 0;
        float scroll = previouslyOpen ? frame.scroll.verticalNormalizedPosition : 1;
        var previousConfirmation = confirming;
        void DismissConfirmation()
        {
            confirming = null;
            frame.confirmRoot.SetActive(false);
            frame.buttonHost.gameObject.SetActive(true);
        }
        if (expanded != null && !shop.Counter.Contains(expanded)) expanded = null;
        foreach (var area in new[] { frame.content, frame.buttonHost, frame.infoHost, frame.footer }) TradeTabletWidgets.Clear(area);
        frame.bargainButton.gameObject.SetActive(host.IsRegistered(ShopWindows.Bargaining) && shop.CurrentVisit?.TryGet<Trading.IBargaining>(out var bargain) == true &&
            Array.Exists(BargainTypes, bargain.CanOffer));
        drawnPage = shop.MerchantStockPage;
        drawnPageCount = shop.MerchantStockPageCount;
        ICounterBarter activeBarter = null;
        bool hasBarter = shop.CurrentVisit != null && shop.CurrentVisit.TryGet(out activeBarter) &&
            activeBarter.Pending && !shop.CurrentVisit.TryGet<IDonationOffer>(out _);
        drawnBarterVersion = activeBarter?.Version ?? -1;
        frame.ShowStockPages(drawnPage, drawnPageCount, shop.CanDiscussTrade && !hasBarter);
        frame.clientName.text = shop.CurrentCustomerName?.ResolveIn(shop.Texts, shop.Text) ?? "";
        if (!shop.CanDiscussTrade)
        {
            DismissConfirmation();
            frame.sectionHeader.text = "";
            frame.Layout(true);
            return;
        }
        if (hasBarter)
        {
            DismissConfirmation();
            frame.sectionHeader.text = T("ui_nego_title_barter");
            float infoHeight = string.IsNullOrEmpty(activeBarter.Prompt) ? 0f : frame.InfoLine(0f, "", activeBarter.Prompt);
            foreach (var item in shop.CustomerStock)
            {
                if (item.Lifecycle != Items.ItemLifecycle.Alive || ReferenceEquals(item, shop.CommissionWorkpiece) || shop.IsPricedStock(item))
                    continue;
                observed.Add(item.Components);
                item.Components.InformationChanged += InvalidateQuote;
                frame.TextRow(item.DisplayName);
            }
            if (!activeBarter.IsFreeReward)
            {
                foreach (var placement in shop.Counter.Placed)
                {
                    if (shop.IsCustomerStock(placement.Item)) continue;
                    observed.Add(placement.Item.Components);
                    placement.Item.Components.InformationChanged += InvalidateQuote;
                }
            }
            if (activeBarter.Pending && activeBarter.OfferCount > 1)
            {
                frame.OfferSelector(
                    T("ui_nego_choose_offer", activeBarter.OfferIndex + 1, activeBarter.OfferCount),
                    () => Commit(() => { bool moved = activeBarter.TryCycleOffer(-1); if (moved) Play(ShopSounds.PanelButton); return moved; }),
                    () => Commit(() => { bool moved = activeBarter.TryCycleOffer(1); if (moved) Play(ShopSounds.PanelButton); return moved; }));
            }
            frame.ActionButton(frame.buttonHost, 153, T("ui_nego_accept_offer"),
                () => Commit(activeBarter.TryAccept), activeBarter.Pending && activeBarter.CanAccept);
            frame.Layout(true, infoHeight);
            Canvas.ForceUpdateCanvases();
            frame.scroll.verticalNormalizedPosition = float.IsNaN(scroll) ? 1 : scroll;
            Refreshed?.Invoke(this);
            return;
        }
        if (shop.CurrentVisit.TryGet<ICounterCommission>(out var commission) && commission.Pending)
        {
            DismissConfirmation();
            var order = commission as IEquipmentOrder;
            var item = commission.Candidate;
            var payment = commission.Quote(item);
            if (item != null)
            {
                observed.Add(item.Components);
                item.Components.InformationChanged += InvalidateQuote;
                frame.Header(item.DisplayName);
            }
            frame.sectionHeader.text = commission.SubmitLabel;
            commission.Describe(item, frame.Detail, frame.Credits);
            string footerLabel = order?.IsItemReward == true
                ? UiOrDefault("ui_nego_gun_item_reward_total", "Reward in goods")
                : commission.PaymentLabel;
            long shownFooter = order?.IsItemReward == true
                ? (payment.HasValue ? order.GetItemRewardAllowance(item) : commission.BasePayment)
                : (payment ?? commission.BasePayment);
            frame.Footer(17.5f, footerLabel, frame.Credits(shownFooter));
            if (order?.IsFactionOrder == true)
            {
                string toggleLabel = order.IsFactionDealAccepted
                    ? UiOrDefault("ui_nego_gun_faction_toggle_off", "Charge Full Price")
                    : UiOrDefault("ui_nego_gun_faction_toggle_on", "Give {0}% Discount", ProbablyOverhaul.Shop.GunOrderItemReward.FactionDiscountPercent);
                frame.ActionButton(frame.buttonHost, 19, commission.SubmitLabel,
                    () => Commit(() => payment.HasValue && commission.TrySubmit(item, payment.Value)), payment.HasValue);
                frame.ActionButton(frame.buttonHost, 287, toggleLabel, () =>
                {
                    order.SetFactionDeal(!order.IsFactionDealAccepted);
                    Play(ShopSounds.PanelButton);
                    Refresh();
                });
            }
            else
            {
                frame.ActionButton(frame.buttonHost, 153, commission.SubmitLabel,
                    () => Commit(() => payment.HasValue && commission.TrySubmit(item, payment.Value)), payment.HasValue);
            }
            frame.Layout(true);
            return;
        }
        if (shop.CurrentVisit.TryGet<IEquipmentOrder>(out var rewardOrder) && rewardOrder.IsRewardPickOpen)
        {
            DismissConfirmation();
            var selected = new System.Collections.Generic.List<ProbablyOverhaul.Items.IGameItem>();
            long selectedTotal = 0;
            foreach (var placed in shop.Counter.Placed)
            {
                if (!shop.IsCustomerStock(placed.Item) || shop.IsPricedCustomerStock(placed.Item) || ReferenceEquals(placed.Item, shop.CommissionWorkpiece)) continue;
                observed.Add(placed.Item.Components);
                placed.Item.Components.InformationChanged += InvalidateQuote;
                selected.Add(placed.Item);
                long val = ProbablyOverhaul.Shop.GunOrderItemReward.GetGoodsValue(placed.Item);
                selectedTotal += val;
                frame.AddRow(placed.Item.DisplayName, frame.Credits(val), false, null);
            }
            frame.sectionHeader.text = UiOrDefault("ui_nego_gun_reward_pick_header", "Choose your reward");
            frame.Header(UiOrDefault("ui_nego_gun_reward_pick_hint", "Dismiss the customer when you are done."));
            frame.Footer(0, UiOrDefault("ui_nego_gun_reward_left", "Reward left"), frame.Credits(rewardOrder.RewardAllowance));
            frame.Footer(35, UiOrDefault("ui_nego_gun_reward_selected", "Selected"), frame.Credits(selectedTotal), selectedTotal > rewardOrder.RewardAllowance ? frame.Red : (Color?)null);
            bool canTake = selected.Count > 0 && selectedTotal <= rewardOrder.RewardAllowance;
            frame.ActionButton(frame.buttonHost, 153, UiOrDefault("ui_nego_gun_reward_take", "Take Items ({0})", selected.Count),
                () => Commit(() => rewardOrder.TryTakeRewardItems(selected)), canTake);
            frame.Layout(true);
            return;
        }
        string UiOrDefault(string key, string fallback, params object[] args)
        {
            string raw = shop.Text("UI", key);
            string template = string.IsNullOrEmpty(raw) || string.Equals(raw, key, StringComparison.Ordinal) ? fallback : raw;
            return args.Length == 0 ? template : string.Format(template, args);
        }
        var quote = new ShopTabletQuote(shop, shop.ShowingCustomerOffer(),expanded);
        frame.sectionHeader.text = T(quote.Merchant ? "ui_nego_title_selling" : "ui_nego_title_buying");
        if (quote.Lot != null)
            frame.Header(quote.Lot.DiscountPercent < 0 ? shop.Texts.Bind(ShopWindows.Trade,"wholesale_markup").Format(-(long)quote.Lot.DiscountPercent) :
                T("ui_nego_wholesale_offer",quote.Lot.DiscountPercent));
        foreach (var line in quote.Rows)
        {
            observed.Add(line.Item.Components);
            line.Item.Components.InformationChanged += InvalidateQuote;
            string refusedLabel = !quote.Merchant && InventoryOrganization.IsPinned(line.Item) ? T("ui_nego_row_pinned") : T("ui_nego_row_not_interested");
            var row = frame.AddRow(line.Item.DisplayName, line.Price.HasValue ? frame.Credits(line.Price.Value) : refusedLabel,
                !line.Price.HasValue, () => { expanded = expanded == line.Item ? null : line.Item; Play(ShopSounds.PanelButton); Refresh(); });
            if (expanded == line.Item)
            {
                row.Select(true);
                foreach (var detail in quote.Details)
                    frame.Detail(detail.Label.ResolveIn(shop.Texts, shop.Text), detail.Percentage
                        ? detail.Amount.ToString("+0.##;-0.##;0") + "%" : detail.Amount.ToString("0.##") + frame.Currency);
            }
        }
        if (quote.Merchant || quote.Budget.HasValue)
            frame.Footer( 0, T(quote.Merchant ? "ui_nego_your_funds" : "ui_nego_client_budget"),
                frame.Credits(quote.Merchant ? quote.Funds : quote.Budget.Value));
        string total = frame.Credits((long)Math.Min(long.MaxValue, quote.Total));
        if (quote.Lot != null) total += " / " + frame.Credits(quote.Lot.Price) + " <color=#" + ColorUtility.ToHtmlStringRGB(quote.Lot.DiscountPercent < 0 ? frame.Red : frame.Green) + ">(" + (-(long)quote.Lot.DiscountPercent).ToString("+0;-0;0") + "%)</color>";
        frame.Footer( quote.Merchant || quote.Budget.HasValue ? 35 : 17.5f,
            T(quote.Lot == null ? "ui_nego_total" : "ui_nego_total_wholesale"), total, quote.RequiresBudgetConfirmation ? frame.Red : (Color?)null);
        int count = quote.Merchant ? quote.Weighed?.Count ?? 0 : quote.Sales.Count;
        void ConfirmBudget()
        {
            confirming = quote;
            frame.confirmText.text = T("ui_nego_budget_warning", quote.Budget, quote.Total - quote.Budget.Value);
            TradeTabletWidgets.Clear(frame.confirmButtonHost);
            frame.ActionButton(frame.confirmButtonHost, 57, shop.Text("MainMenu", "yes"), () => { confirming = null; Commit(() => quote.Exchange(true)); }, width: 200);
            frame.ActionButton(frame.confirmButtonHost, 273, shop.Text("MainMenu", "no"), () =>
            {
                confirming = null;
                frame.confirmRoot.SetActive(false);
                frame.buttonHost.gameObject.SetActive(true);
            }, width: 200);
            frame.buttonHost.gameObject.SetActive(false);
            frame.confirmRoot.SetActive(true);
            frame.confirmRoot.transform.SetAsLastSibling();
        }
        frame.ActionButton(frame.buttonHost, quote.Lot == null ? 153 : 19,
            quote.Donation ? shop.Texts.Bind(ShopWindows.Trade, "donate").Format(frame.Credits((long)Math.Min(quote.DonationCredit,long.MaxValue))) :
                T(quote.Merchant ? "ui_nego_buy_items" : "ui_nego_sell_items", count), () =>
            {
                if (!quote.RequiresBudgetConfirmation) { Commit(() => quote.Exchange(false)); return; }
                ConfirmBudget();
            }, count != 0 && (!quote.Merchant || quote.Weighed.Price <= quote.Funds));
        if (quote.Lot != null) frame.ActionButton(frame.buttonHost, 287, T("ui_nego_accept_wholesale"), () => Commit(quote.BuyLot), quote.Lot.Price <= quote.Funds);
        frame.Layout(!quote.Merchant, DrawInterests(!quote.Merchant));
        if (previousConfirmation != null && quote.RequiresBudgetConfirmation && previousConfirmation.Customer == quote.Customer &&
            previousConfirmation.Budget == quote.Budget && previousConfirmation.Total == quote.Total &&
            System.Linq.Enumerable.SequenceEqual(previousConfirmation.Sales,quote.Sales))
        {
            confirming = previousConfirmation;
        }
        else DismissConfirmation();
        Canvas.ForceUpdateCanvases();
        frame.scroll.verticalNormalizedPosition = float.IsNaN(scroll) ? 1 : scroll;
        Refreshed?.Invoke(this);
    }
    private float DrawInterests(bool buying)
    {
        var visit = shop.CurrentVisit;
        var tags = new System.Collections.Generic.List<(string, Color, Color)>();
        visit.TryGet<ICustomerInterests>(out var interests);
        Color alertInk = new Color32(219,168,115,255);
        if (visit.RequireVariety) tags.Add((T("ui_nego_tag_variety"),new Color32(170,119,196,255),new Color32(221,237,247,255)));
        if (buying ? visit.RefusesContraband : shop.WithholdsContraband()) tags.Add((shop.Texts.Bind(StockItem.Category("contraband"), "refusal").Value, frame.Red, alertInk));
        if (visit.TryGet<ICustomerIdentity>(out var identity) && identity.IsSecurityOfficer)
            tags.Add((T("ui_nego_tag_security"), frame.Red, alertInk));
        if (buying && interests != null)
            foreach (var kind in interests.ExcludedCategories) tags.Add((kind.DisplayName,frame.Red,alertInk));
        float height = tags.Count == 0 ? 0 : frame.InfoRow(0, T("ui_nego_restrictions"), tags);
        tags.Clear();
        if (buying && interests != null)
        {
            void Interest(string value) => tags.Add((value,new Color32(64,64,64,255),new Color32(156,219,115,255)));
            foreach (var kind in interests.WantedCategories) Interest(kind.DisplayName);
            foreach (var item in interests.WantedItems)
                Interest(shop.Texts.ForSource(item.Id.Source).Bind(item.Id, "name", item.DefaultName ?? item.Id.Id).Value);
        }
        if (tags.Count > 0)
        {
            if (height > 0) height += 8;
            height += frame.InfoRow(height, T("ui_nego_interests"), tags);
        }
        return height;
    }
    private static readonly Trading.BargainOffer[] BargainTypes = (Trading.BargainOffer[])Enum.GetValues(typeof(Trading.BargainOffer));
    private void ShowBargaining()
    {
        if (!host.Close(ShopWindows.Bargaining) && host.IsRegistered(ShopWindows.Bargaining)) host.Open(ShopWindows.Bargaining);
    }
    private string T(string key, params object[] args) => string.Format(shop.Text("UI", key), args);
}
