using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaNetworkArtwork
{
    internal static ResourceId UpgradeId(string nativeId) => new("ps", "network_upgrade", nativeId switch
    {
        "SEC_GRACE" => "security_grace",
        "BUY_REFERAL" => "buyer_referral",
        "SELL_REFERAL" => "seller_referral",
        "CRIMINEL_NETWORK" => "criminal_network",
        _ => nativeId.ToLowerInvariant()
    });

    internal static NetworkArtwork Read(WildNetworkFrame native)
    {
        var frame = (RectTransform)native.transform;
        var window = native.GetComponent<CustomUIWindowFrame>();
        var layout = VanillaPanelArtwork.ReadWithLayout(frame,native.gridContent,("tabs",native.tabBar),("scroll",native.scroll),
            ("viewport",native.scroll.viewport),("grid",native.gridContent),("windowTitle",window.titleText),
            ("title",native.infoTitle),("subtitle",native.infoSubtitle),
            ("description",native.infoDescription),("cooldown",native.infoCooldown),("message",native.infoMessage),
            ("fundsLabel",native.fundsLabel),("funds",native.fundsValue),("favorLabel",native.favorLabel),("favor",native.favorValue),
            ("useBorder",native.useInnerBorder),("use",native.useButton),("useLabel",native.useLabel),("price",native.usePrice),("close",window.closeButton),
            ("bar",native.scroll.verticalScrollbar),("handle",native.scroll.verticalScrollbar?.handleRect));
        var art = new NetworkArtwork { Panel=layout,Tab=native.tabNormal,HoverTab=native.tabHover,ActiveTab=native.tabActive,Card=native.cardPlate,
            Header=native.cardHeaderPlate,Slot=native.slotFrame,Inset=native.slotInset,Border=native.slotBorderNormal,HoverBorder=native.slotBorderHover,Owned=native.slotBorderPurchased,
            DefaultIcon=native.FindIcon("BUY_REFERAL"), IconBackground=WildNetworkStyle.SLOT_ICON_BG, EmptyAlpha=WildNetworkStyle.SLOT_EMPTY_ALPHA.a,
            HeadingInk=WildNetworkStyle.CARD_TITLE,Recommended=WildNetworkStyle.RECOMMENDED_PLATE,RecommendedInk=WildNetworkStyle.RECOMMENDED_TITLE,
            TabInk=WildNetworkStyle.TAB_TEXT,HoverTabInk=WildNetworkStyle.TAB_TEXT_HOVER,
            UseInk=WildNetworkStyle.BUTTON_TEXT,UnavailableUseInk=WildNetworkStyle.BUTTON_TEXT_UNAVAILABLE,
            UseBorder=WildNetworkStyle.BUTTON_INNER,UnavailableUseBorder=WildNetworkStyle.BUTTON_INNER_UNAVAILABLE,
            Cost=native.priceTagNormal,Unavailable=native.priceTagUnavailable,Connector=native.connector,
            CostInk=WildNetworkStyle.PRICE_TAG_NORMAL_TEXT,UnavailableInk=WildNetworkStyle.PRICE_TAG_UNAVAILABLE_TEXT,
            WarningInk=WildNetworkStyle.INFO_WARNING,CooldownInk=WildNetworkStyle.INFO_COOLDOWN };
        art.Build = registered =>
        {
            var result = new List<NetworkArtwork.CardGroup>();
            var all = NetworkUpgrade.GetDefinitionsInOrder();
            art.Hidden.Clear();
            foreach (var definition in all)
                if (definition.hidden) art.Hidden.Add(UpgradeId(definition.id));
            foreach (var tab in Layout(all,registered))
                foreach (var group in tab.cards)
                {
                    var card = new NetworkArtwork.CardGroup { Tab=NetworkUpgrade.GetTabLabel(tab.tab),Title=group.recommended ?
                        LocHelper.GetLocalizedUI("option_graphic_recommended") : NetworkUpgrade.GetLocalizedSubtitle(group.subtitle),
                        Wide=group.recommended, Rows=group.rows, Columns=group.columns };
                    foreach (var cell in group.cells)
                    {
                        var def = NetworkUpgrade.GetDefinition(cell.id);
                        card.Cells.Add(new NetworkArtwork.Cell { Id=UpgradeId(cell.id),
                            X=cell.column,Y=cell.row,Link=cell.connectorToNext,Icon=ResolveIcon(native,def,art.DefaultIcon), Subtitle=def.GetLocalizedSubtitle,
                            Description=def.GetLocalizedDescription, HeldMessage=def.isRepeatable ? def.GetLocalizedAlreadyBought : null });
                    }
                    result.Add(card);
                }
            return result;
        };
        return art;
    }

    internal static List<NetworkUpgradeLayout.Tab> Layout(List<NetworkUpgrade> all, ISet<ResourceId> offered) =>
        NetworkUpgradeLayout.Build(all.FindAll(d => !d.hidden && offered.Contains(UpgradeId(d.id))));

    private static Sprite ResolveIcon(WildNetworkFrame frame, NetworkUpgrade upgrade, Sprite defaultIcon)
    {
        if (!string.IsNullOrEmpty(upgrade.iconKey))
        {
            var icon = CustomUIManager.Instance.GetSprite(upgrade.iconKey, quiet:true) ?? frame.FindIcon(upgrade.iconKey);
            if (icon) return icon;
        }
        return frame.FindIcon(upgrade.id) ?? defaultIcon;
    }
}
