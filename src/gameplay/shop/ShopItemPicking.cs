using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace ProbablyOverhaul.Shop;

public sealed partial class ShopSession
{
    private sealed class Pick : IDisposable
    {
        internal ShopSession Shop;
        internal IGameItem Owner;
        internal Action<IGameItem> Select;
        internal Action Ended;
        public void Dispose()
        {
            if (Shop == null) return;
            Shop.itemPick = null; Shop = null;
            Owner.Destroyed -= Destroyed;
            Ended?.Invoke();
        }
        internal void Destroyed(IGameItem _) => Dispose();
    }
    private Pick itemPick;
    /// <summary>Claim item clicks until the window closes or the player cancels. Dispose the returned handle on close.</summary>
    public IDisposable PickItems(IGameItem source, Action<IGameItem> select, Action ended = null)
    {
        RequireSessionThread();
        if (source == null || select == null || !Player.HeldItems.Contains(source)) throw new ArgumentException("Expected a held source and an item callback.");
        itemPick?.Dispose();
        itemPick = new Pick { Shop=this, Owner=source, Select=select, Ended=ended };
        source.Destroyed += itemPick.Destroyed;
        return itemPick;
    }
    internal bool CancelPicking()
    {
        if (itemPick == null) return false;
        itemPick.Dispose(); return true;
    }
    internal bool PickClicked(ShopWindowTarget target)
    {
        if (itemPick == null) return false;
        if (!Player.HeldItems.Contains(itemPick.Owner)) { CancelPicking(); return false; }
        if (CanInteractWith(target, readOnly: true)) itemPick.Select(target.Item);
        return true;
    }
    internal ShopWindowTarget QuickTool(int index)
    {
        if (index < 0 || index >= 9) return null;
        foreach (var entry in grids)
        {
            if (!CanAccess(entry.Grid.Area)) continue;
            foreach (var p in GetGrid(entry.Grid.Area).Placed)
            {
                if (!Player.HeldItems.Contains(p.Item)) continue;
                var found = Find(new ShopWindowTarget(entry.Grid.Area,p.Item));
                if (found != null) return found;
            }
        }
        return null;
        ShopWindowTarget Find(ShopWindowTarget position)
        {
            var item = position.Item;
            if (item.TryGet<IQuickToolSlots>(out var tools) && index < tools.UnlockedCount && tools.GetSlot(index)?.Item is { } tool)
                return new ShopWindowTarget(position,tools,index,tool);
            if (item.Storage is not { } storage || item.Components.Contents == null || !item.TryGet<IItemInventoryPanel>(out var panel)) return null;
            foreach (var child in item.Components.Contents.ContainedItems)
                if (panel.TryGetPlacement(child,out var p) && Find(new ShopWindowTarget(position,storage,p.MainIndex,child)) is { } result) return result;
            return null;
        }
    }
}
