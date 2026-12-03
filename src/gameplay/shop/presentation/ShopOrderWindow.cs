using System.Collections.Generic;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class ShopOrderWindow : ShopInformationSheet
{
    private readonly List<RectTransform> cards = new();
    private RectTransform grid;
    private readonly I18n.TextRef from, oneDay, manyDays, credits, reputation;
    internal ShopOrderWindow(UnityShopScene scene) : base(scene,scene.ViewResources.OrderSheet)
    {
        var id = new Resources.ResourceId("ps", "ui", "order_board");
        var texts = scene.Session.Texts;
        from = texts.Bind(id, "from");
        oneDay = texts.Bind(id, "duration_1");
        manyDays = texts.Bind(id, "duration_n");
        credits = texts.Bind(id, "reward_credits");
        reputation = texts.Bind(id, "reward_rep");
    }

    protected override void Populate()
    {
        grid = Slot("grid");
        Scene.ViewResources.ApplyOrderGrid(grid.gameObject.AddComponent<GridLayoutGroup>());
        if (Skin.Slots.ContainsKey("scroll") && Skin.Slots.ContainsKey("content") && Skin.Slots.ContainsKey("viewport"))
        {
            Skin.BindScroll(Parts,Slot("content"));
            if (grid == Slot("content"))
                grid.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }
        Draw();
        Scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.PanelOpen);
    }

    public override void Unmount()
    {
        if (Surface != null) Scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.PanelClose);
        base.Unmount();
    }

    private void Draw()
    {
        foreach (var old in cards) { old.gameObject.SetActive(false); UnityEngine.Object.Destroy(old.gameObject); }
        cards.Clear();
        var shop = Scene.Session;
        var template = Scene.ViewResources.OrderCard;
        foreach (var order in shop.Get<ShopOrderBoard>().Orders)
        {
            if (order.Delivered) continue;
            var entry = template.Build(grid);
            cards.Add(entry[0]);
            var definition = order.Definition;
            void Set(string key,string value) => template.Slot(entry,key).GetComponent<TMP_Text>().text = value;
            Set("title",definition.Title.Value);
            Set("description",definition.Description?.Value ?? "");
            Set("requester",order.Requester == null ? "" : from.Format(order.Requester.Value));
            Set("goods",definition.Quantity + " " + (definition.RequestedGoods?.Value ?? ""));
            long remaining = order.LastDay-shop.Day+1;
            Set("duration",(remaining == 1 ? oneDay : manyDays).Format(remaining));
            string factionName = definition.Faction.Id;
            foreach (var faction in shop.Catalog.Factions)
                if (faction.Id.Equals(definition.Faction))
                {
                    factionName = faction.Name.Resolve(shop.Text);
                    if (ColorUtility.TryParseHtmlString("#"+faction.TitleColor,out var tint))
                        template.Slot(entry,"color").GetComponent<Image>().color = tint;
                    break;
                }
            Set("faction",factionName);
            Set("reward",(order.Credits == 0 ? "" : credits.Format(order.Credits)) +
                (definition.Reputation == 0 ? "" : reputation.Format(definition.Reputation,factionName)));
            var face = template.Slot(entry,"deliver").GetComponent<Image>();
            WindowUI.Button(face,() => { if (!shop.Get<ShopOrderBoard>().TryDeliverOrder(order)) Scene.ShowOrderShortage(); Draw(); })
                .interactable = shop.Get<ShopOrderBoard>().CanDeliverOrder(order);
        }
    }
}
