using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Unity;

public enum ShopQuickMove { Inventory, Showcase, Counter }

public partial class UnityShopScene
{
    internal bool QuickTransfer(ShopInnerSlot slot) => slot.Item != null && openInventories.TryGetValue(slot.Target.Item,out var box) &&
        QuickTransfer(new InventorySurface(shop,box.Target,box.Layout,box.Storage,slot.Section),slot.Item);

    internal bool QuickTransfer(InventorySurface from, IGameItem item)
    {
        if (visuals.QuickMove?.Invoke() is not { } command) return false;
        lastClickedItem = null;
        var preferred = command switch { ShopQuickMove.Inventory => ShopArea.Storage, ShopQuickMove.Showcase => ShopArea.DisplayCase, _ => ShopArea.Counter };
        if (shop.Get<ShopTravel>().IsOutside && (from.Outing || from.Window != null || command == ShopQuickMove.Inventory && !VisitTradeStock.Contains(shop.CurrentVisit, item)))
        {
            if (shop.Get<ShopTravel>().QuickTransferOutside(from,item)) Moved();
            return true;
        }
        var selection = new HashSet<IGameItem>(ItemReferenceComparer.Instance) {item};
        bool owned = !VisitTradeStock.Contains(shop.CurrentVisit, item);
        if (from.Window == null && from.Area == preferred && owned)
        {
            InventoryWindow active = null;
            foreach (var box in openInventories.Values)
            {
                if (box.Layout == null || !box.Frame.Root.gameObject.activeInHierarchy || box.Target.Includes(item) || !shop.Get<ShopItemActions>().CanOpenWindow(box.Target)) continue;
                if (active != null && box.Frame.Root.GetSiblingIndex() <= active.Frame.Root.GetSiblingIndex()) continue;
                for (int section = 0; section < box.Layout.SectionCount; section++)
                {
                    var to = new InventorySurface(shop,box.Target,box.Layout,box.Storage,section);
                    if (shop.MayTransfer(from,to,item) && to.FindPackInput(item) >= 0) { active = box; break; }
                }
            }
            if (active != null)
                for (int section = 0; section < active.Layout.SectionCount; section++)
                    if (Move(new InventorySurface(shop,active.Target,active.Layout,active.Storage,section))) return true;
        }
        ShopArea dest = preferred;
        if (command == ShopQuickMove.Inventory && from.Window == null)
        {
            if (from.Area == ShopArea.Storage) dest = ShopArea.Counter;
            else if (!owned) dest = from.Area == ShopArea.Counter ? ShopArea.FrontCounter : ShopArea.Counter;
        }
        if (command == ShopQuickMove.Showcase && (!owned || from.Window == null && from.Area == ShopArea.DisplayCase)) return true;
        if (from.Window != null || from.Area != dest) Move(new InventorySurface(shop,dest));
        return true;

        bool Move(InventorySurface to)
        {
            if (shop.PackSelection(from,to,selection) == 0) return false;
            Moved();
            return true;
        }

        void Moved()
        {
            CancelSelection(); RefreshAfterInventoryAction();
            Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.Transfer);
        }
    }
}
