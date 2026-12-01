using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaNetworkArtwork
{
    internal static NetworkArtwork Read(WildNetworkFrame native)
    {
        var frame = (RectTransform)native.transform;
        var window = native.GetComponent<CustomUIWindowFrame>();
        var layout = VanillaPanelArtwork.Read(frame,native.gridContent,("tabs",native.tabBar),("scroll",native.scroll),
            ("viewport",native.scroll.viewport),("grid",native.gridContent),("windowTitle",window.titleText),
            ("title",native.infoTitle),("subtitle",native.infoSubtitle),
            ("description",native.infoDescription),("cooldown",native.infoCooldown),("message",native.infoMessage),
            ("fundsLabel",native.fundsLabel),("funds",native.fundsValue),("favorLabel",native.favorLabel),("favor",native.favorValue),
            ("use",native.useButton),("useLabel",native.useLabel),("price",native.usePrice),("close",window.closeButton),
            ("bar",native.scroll.verticalScrollbar),("handle",native.scroll.verticalScrollbar?.handleRect));
        var art = new NetworkArtwork { Panel=layout,Tab=native.tabNormal,ActiveTab=native.tabActive,Card=native.cardPlate,
            Header=native.cardHeaderPlate,Slot=native.slotFrame,Border=native.slotBorderNormal,Owned=native.slotBorderPurchased,
            Cost=native.priceTagNormal,Unavailable=native.priceTagUnavailable,Connector=native.connector,
            CostInk=WildNetworkStyle.PRICE_TAG_NORMAL_TEXT,UnavailableInk=WildNetworkStyle.PRICE_TAG_UNAVAILABLE_TEXT };
        art.Build = registered =>
        {
            var result = new List<NetworkArtwork.CardGroup>();
            var all = NetworkUpgrade.GetDefinitionsInOrder();
            art.Hidden.Clear();
            foreach (var definition in all)
                if (definition.hidden) art.Hidden.Add(new ResourceId("ps","network_upgrade",definition.id.ToLowerInvariant()));
            var definitions = all.FindAll(d => !d.hidden &&
                registered.Contains(new ResourceId("ps","network_upgrade",d.id.ToLowerInvariant())));
            foreach (var tab in NetworkUpgradeLayout.Build(definitions))
                foreach (var group in tab.cards)
                {
                    var card = new NetworkArtwork.CardGroup { Tab=NetworkUpgrade.GetTabLabel(tab.tab),Title=group.recommended ?
                        LocHelper.GetLocalizedUI("option_graphic_recommended") : NetworkUpgrade.GetLocalizedSubtitle(group.subtitle),
                        Wide=group.recommended, Rows=group.rows };
                    foreach (var cell in group.cells)
                    {
                        var def = NetworkUpgrade.GetDefinition(cell.id);
                        card.Cells.Add(new NetworkArtwork.Cell { Id=new ResourceId("ps","network_upgrade",cell.id.ToLowerInvariant()),
                            X=cell.column,Y=cell.row,Link=cell.connectorToNext,Icon=native.FindIcon(cell.id),
                            Description=def.GetLocalizedDescription });
                    }
                    result.Add(card);
                }
            return result;
        };
        return art;
    }
}
