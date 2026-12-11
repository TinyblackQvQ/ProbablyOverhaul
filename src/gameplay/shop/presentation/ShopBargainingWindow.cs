using System;
using System.Collections.Generic;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class ShopBargainingWindow : IShopTradeWindow
{
    private readonly UnityShopScene scene;
    private readonly List<(BargainOffer Offer, int Rate, Button Button)> buttons = new();
    private static readonly string[] keys = { "offer_discount", "add_markup", "offer_markup", "demand_discount", "blackmail", "threathen" };
    private static readonly int[] rates = {10,25,50,75}, pressure = {20};
    private ShopSession Shop => scene.Session;
    private ShopVisit visitor;
    private WindowHost host;
    private RectTransform root;
    private TMP_Text reputation;
    private IBargaining terms;
    private bool seller, buyer;
    private RectTransform groups;
    private readonly List<(BargainOffer Offer,RectTransform Row)> rows = new();
    private BargainOffer? hovered;
    private int hoveredRate;
    private static readonly Resources.ResourceId words = new("ps","interface","bargaining");
    internal ShopBargainingWindow(UnityShopScene scene) { this.scene = scene; }
    public void Mount(WindowHost host)
    {
        this.host = host;
        visitor = Shop.CurrentVisit;
        if (!host.TryGetOpen(ShopWindows.Trade,out var tablet) || tablet is not IPositionedWindow positioned ||
            visitor == null || !visitor.TryGet(out terms))
            throw new InvalidOperationException("Bargaining requires the trading parties and their open tablet.");
        var skin = scene.ViewResources.Bargaining;
        var parts = skin.Build(positioned.Surface);
        RectTransform Slot(string key) => skin.Slot(parts,key);
        root = parts[0];
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(.5f,.5f);
        root.anchoredPosition = new Vector2(476,0);
        root.localScale = Vector3.one;
        root.SetAsFirstSibling();
        WindowUI.ReceivePointer(root);
        Slot("heading").GetComponent<TMP_Text>().text = T("bargain_ui_title");
        var repTitle = Slot("repTitle").GetComponent<TMP_Text>();
        repTitle.text = T("bargain_ui_rep_mult");
        groups = Slot("groups");
        var scroll = skin.BindScroll(parts,groups);
        foreach (BargainOffer kind in Enum.GetValues(typeof(BargainOffer)))
            BuildGroup(groups,kind);
        scroll.verticalNormalizedPosition = 1;
        reputation = WindowUI.Label(WindowUI.Stretch(Slot("rep"),"Reputation"),repTitle.font,18,TextAlignmentOptions.Center);
        reputation.enableAutoSizing = true; reputation.fontSizeMin = 11; reputation.fontSizeMax = 18;
        Refresh();
    }
    private string T(string key) => Shop.Text("UI",key);
    private void BuildGroup(RectTransform groups, BargainOffer kind)
    {
        var skin = scene.ViewResources.TradeTablet;
        var group = WindowUI.Box(groups,kind.ToString(),12,0,290,74);
        rows.Add((kind,group));
        WindowUI.Image(group,skin.Outline,skin.Ink);
        var header = WindowUI.Box(group,"Heading",2,2,286,28);
        WindowUI.Image(header,null,skin.Ink);
        string key = "bargain_ui_" + keys[(int)kind];
        var caption = WindowUI.Label(WindowUI.Stretch(header,"Text"),skin.Regular(),18,TextAlignmentOptions.Center);
        caption.text = T(key); caption.color = skin.Paper;
        var choices = kind is BargainOffer.Blackmail or BargainOffer.Threaten ? pressure : rates;
        float width = (286-12-8*(choices.Length-1))/(float)choices.Length;
        for (int i = 0; i < choices.Length; i++)
        {
            int percent = choices[i];
            var rect = WindowUI.Box(group,"Offer",8+i*(width+8),36,width,32);
            var face = WindowUI.Image(rect,null,skin.Ink); face.raycastTarget = true;
            var label = WindowUI.Label(WindowUI.Stretch(rect,"Rate"),skin.Regular(),18,TextAlignmentOptions.Center);
            string sign = choices == pressure ? "" : kind is BargainOffer.Discount or BargainOffer.BuyingDiscount ? "−" : "+";
            label.text = sign + percent + "%"; label.color = skin.Paper;
            var button = WindowUI.Button(face,() =>
            {
                if (Shop.CurrentVisit == visitor && Shop.Get<ShopCounterTrade>().CanDiscussTrade &&
                    Shop.ActiveTrade?.TryBargain(visitor,kind,percent) == true) scene.RefreshTablet();
            });
            var hover = rect.gameObject.AddComponent<ShopControlHover>();
            hover.Enter = () => Hover(kind,percent);
            hover.Exit = () => Hover(null,0);
            buttons.Add((kind,percent,button));
        }
    }
    public void Refresh()
    {
        if (visitor != Shop.CurrentVisit || !visitor.TryGet(out terms)) { host.Close(this); return; }
        buyer = Shop.CurrentCustomer?.Trade?.BuysItems == true;
        seller = (VisitTradeStock.Find(Shop.CurrentVisit)?.HasPricedGoods == true);
        int index = 0;
        foreach (var (offer,row) in rows)
        {
            bool visible = offer switch {
                BargainOffer.Discount or BargainOffer.Markup => buyer,
                BargainOffer.BuyingDiscount or BargainOffer.BuyingMarkup => seller,
                _ => (buyer || seller) && (terms.CanOffer(offer) || (terms as IBargainForecast)?.Offered(offer) == true)
            };
            row.gameObject.SetActive(visible);
            if (visible) row.anchoredPosition = new Vector2(12,-82 * index++);
        }
        groups.sizeDelta = new Vector2(groups.sizeDelta.x,Mathf.Max(399,index*82-8));
        foreach (var entry in buttons) entry.Button.interactable = Shop.Get<ShopCounterTrade>().CanDiscussTrade && terms.CanOffer(entry.Offer);
        Hover(hovered,hoveredRate);
    }
    private void Hover(BargainOffer? offer,int percent)
    {
        bool hadHover = hovered.HasValue;
        if (!visitor.TryGet(out terms)) { hovered = null; scene.SetControlHint(null); return; }
        hovered = offer.HasValue && terms.CanOffer(offer.Value) ? offer : null;
        hoveredRate = percent;
        ShowReputation(hovered,percent);
        if (hovered is not { } kind || terms is not IBargainForecast forecast) { if (hadHover) scene.SetControlHint(null); return; }
        string Format(string key, params object[] args) => Shop.Texts.Bind(words,key).Format(args);
        var (success, leave) = forecast.Odds(kind,percent);
        if (success == 100 && kind is (BargainOffer.Discount or BargainOffer.BuyingMarkup)) { scene.SetControlHint(Format("always_accepted")); return; }
        string hint = Format("accepts",success) + "\n" + Format("refuses",100 - success - leave);
        if (leave > 0 || kind is BargainOffer.Markup or BargainOffer.BuyingDiscount) hint += "\n" + Format("walks_out",leave);
        if (visitor.GetBargainBonus() is > 0 && Shop.CurrentCustomer.Trade?.AlwaysRejectBadBargain != true)
            hint += "\n\n" + Format("deal_maker_bonus",visitor.GetBargainBonus().Value);
        scene.SetControlHint(hint);
    }
    private void ShowReputation(BargainOffer? offer,int rate)
    {
        if (reputation == null) return;
        if (!visitor.TryGet<ITradeStandingForecast>(out var standing)) { reputation.text = ""; return; }
        string Line(TradeDirection direction,string key)
        {
            var estimate = standing.Estimate(Shop.Player,terms,direction,offer,rate);
            var ink = estimate.PerThousand < 0 ? scene.ViewResources.TradeTablet.Red :
                estimate.PerThousand > 0 ? scene.ViewResources.TradeTablet.Green : scene.ViewResources.TradeTablet.Ink;
            return $"<color=#{ColorUtility.ToHtmlStringRGB(ink)}>{T(key)}: x{estimate.Multiplier:F2} [{estimate.PerThousand:F2}]</color>";
        }
        reputation.text = (buyer ? Line(TradeDirection.PlayerSells,"ui_nego_title_selling") : "") +
            (buyer && seller ? "\n" : "") + (seller ? Line(TradeDirection.PlayerBuys,"ui_nego_title_buying") : "");
        reputation.color = Color.white;
    }
    public void Unmount() { scene.SetControlHint(null); if (root != null) { root.gameObject.SetActive(false); UnityEngine.Object.Destroy(root.gameObject); } buttons.Clear(); rows.Clear(); }
}

internal sealed class ShopControlHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    internal Action Enter, Exit;
    public void OnPointerEnter(PointerEventData e) => Enter();
    public void OnPointerExit(PointerEventData e) => Exit();
}
