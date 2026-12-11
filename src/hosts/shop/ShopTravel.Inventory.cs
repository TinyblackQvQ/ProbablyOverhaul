using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Content;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;

namespace ProbablyOverhaul.Shop;

public enum OutingPocket { Ground, LeftHand, Backpack, BagContents, RightHand }

public abstract class OutingActivity
{
    public abstract DialogueText ActionName { get; }
    public abstract IEnumerable<DialogueText> Describe(ShopSession shop);
    public abstract bool Available(ShopSession shop);
    public abstract void Perform(ShopSession shop);
}

public sealed partial class ShopTravel
{
    /// <summary>Enumerate accessible equipment, nested contents and ground at this destination on demand.</summary>
    public IEnumerable<IGameItem> OutingItems()
    {
        if (!IsOutside) yield break;
        foreach (var slot in EquippedPockets)
            foreach (var item in ItemTree(shop.Player.Get<PlayerCarryInventory>()[Hand(slot)])) yield return item;
        if (OutingGround != null)
            foreach (var placement in OutingGround.Placed)
                foreach (var item in ItemTree(placement.Item)) yield return item;
    }
    internal static IEnumerable<IGameItem> ItemTree(IGameItem root)
    {
        if (root == null) yield break;
        yield return root;
        if (root.Storage is ILockableStorage { IsLocked: true } || root.Components.Contents == null) yield break;
        foreach (var child in root.Components.Contents.ContainedItems)
            foreach (var item in ItemTree(child)) yield return item;
    }
    public ShopGrid OutingGround => Outing.Ground;
    public bool TryDoOutingActivity()
    {
        shop.RequireServiceAccess();
        var activity = CurrentDestination?.Activity;
        if (activity == null || !activity.Available(shop)) return false;
        shop.InvokeService(activity.Perform);
        return true;
    }
    internal bool MayLeaveOnGround(IGameItem item) => item != null && !VisitTradeStock.Contains(shop.CurrentVisit, item) &&
        (item.Components.Possession is not {} owner || owner == shop.Player.HeldItems) &&
        shop.Catalog.GroundAdmission.Value(shop, item);
    public bool DropOnOutingGround(IGameItem unheldItem)
    {
        var ground = OutingGround;
        return IsOutside && ground != null && ground.PlaceInFirstSpace(unheldItem);
    }
    internal IItemGridStorage OutingBag => shop.Player.Get<PlayerCarryInventory>()[CarrySlot.Backpack] is { } bag && bag.Storage is not ILockableStorage { IsLocked: true } &&
        bag.TryGet<IItemGridStorage>(out var storage) ? storage : null;

    private bool LocateOutingItem(IGameItem item, out OutingPocket pocket, out int index)
    {
        pocket = OutingPocket.Ground;
        index = 0;
        if (item == null) return false;
        if (OutingGround?.Contains(item) == true) { index = OutingGround.Position(item).OriginIndex; return true; }
        foreach (var slot in EquippedPockets)
            if (ReferenceEquals(shop.Player.Get<PlayerCarryInventory>()[Hand(slot)], item)) { pocket = slot; return true; }
        pocket = OutingPocket.BagContents;
        if (OutingBag?.TryGetPlacement(item,out var place) != true) return false;
        index = place.OriginIndex;
        return true;
    }

    internal static readonly OutingPocket[] EquippedPockets = { OutingPocket.LeftHand, OutingPocket.Backpack, OutingPocket.RightHand };
    internal static CarrySlot Hand(OutingPocket pocket) => pocket switch
    {
        OutingPocket.LeftHand => CarrySlot.LeftHand,
        OutingPocket.RightHand => CarrySlot.RightHand,
        OutingPocket.Backpack => CarrySlot.Backpack,
        _ => throw new ArgumentOutOfRangeException(nameof(pocket))
    };

    internal bool TryOutingSurface(OutingPocket pocket, out InventorySurface surface)
    {
        surface = default;
        if (shop.Get<RunOutcome>().Ending != null || !IsOutside) return false;
        if (pocket == OutingPocket.Ground && OutingGround == null || pocket == OutingPocket.BagContents && OutingBag == null) return false;
        surface = pocket switch
        {
            OutingPocket.Ground => new InventorySurface(OutingGround,null),
            OutingPocket.BagContents => new InventorySurface(OutingGround,OutingBag),
            _ => new InventorySurface(shop,Hand(pocket))
        };
        return true;
    }

    public bool CanMoveOutingItem(IGameItem item, OutingPocket to, int x = 0, int y = 0)
    {
        var ground = OutingGround;
        if (!LocateOutingItem(item,out var from,out _) || !TryOutingSurface(from,out var source) ||
            !TryOutingSurface(to,out var target) || !shop.MayTransfer(source,target,item)) return false;
        if (to == OutingPocket.Ground)
            return MayLeaveOnGround(item) && (uint)x < ground.Width && (uint)y < ground.Height &&
                ground.CanReturn(item,y*ground.Width+x, from == to ? item : null);
        if (to != OutingPocket.BagContents)
            return from != to && shop.Player.Get<PlayerCarryInventory>().CanEquip(Hand(to),item);
        var bag = OutingBag;
        if (bag == null || from == OutingPocket.Backpack || !bag.Grid.Contains(x,y)) return false;
        int index = bag.Grid.Index(x,y);
        if (bag is IItemPutReceiver receiver)
            return receiver.PreviewPut(new SlotPutRequest(item,index,allowReplacement:false),from == to ? item : null).Accepted;
        if (bag is IItemSlotAdmission admission) return admission.CanPutItem(item,index);
        var shape = item.Shape;
        if (x + shape.Grid.GetWidth(shape.Rotation) > bag.Grid.Width || y + shape.Grid.GetHeight(shape.Rotation) > bag.Grid.Height) return false;
        for (int dy = 0; dy < shape.Grid.GetHeight(shape.Rotation); dy++)
            for (int dx = 0; dx < shape.Grid.GetWidth(shape.Rotation); dx++)
            {
                if (!shape.Grid.Contains(dx,dy,shape.Rotation)) continue;
                var slot = bag.GetSlot(bag.Grid.Index(x+dx,y+dy));
                var occupant = slot is ModuleOccupy occupied ? occupied.MainSlot.Item : slot.Item;
                if (occupant != null && occupant != item) return false;
            }
        return true;
    }

    public bool TryMoveOutingItem(IGameItem item, OutingPocket to, int x = 0, int y = 0)
    {
        shop.RequireServiceAccess();
        if (!LocateOutingItem(item,out var from,out _) || !TryOutingSurface(from,out var source) ||
            !TryOutingSurface(to,out var target) || !CanMoveOutingItem(item,to,x,y) || !source.Locate(item,out var p)) return false;
        int offset = p.OriginIndex - source.Region.Start;
        return shop.TryPlaceSelection(source,target,new HashSet<IGameItem>(ItemReferenceComparer.Instance) { item },default,
            x - offset % source.Width,y - offset / source.Width);
    }

    public bool TryDropCarriedItem(IGameItem item) =>
        IsOutside && LocateOutingItem(item,out var pocket,out _) && pocket != OutingPocket.Ground &&
        TryOutingSurface(pocket,out var from) && QuickTransferOutside(from,item);

    public bool TryCollectGroundItem(IGameItem item) =>
        TryOutingSurface(OutingPocket.Ground,out var from) && QuickTransferOutside(from,item);

    internal bool QuickTransferOutside(InventorySurface from,IGameItem item)
    {
        if (!IsOutside || item == null || !from.Locate(item,out var origin)) return false;
        bool collecting = !from.Outing || from.Window?.Pocket == OutingPocket.Ground || from.Window == null && from.Storage == null;
        var selected = new HashSet<IGameItem>(ItemReferenceComparer.Instance) { item };
        return collecting ? Move(OutingPocket.BagContents) || Move(OutingPocket.LeftHand) || Move(OutingPocket.RightHand) : Move(OutingPocket.Ground);

        bool Move(OutingPocket pocket)
        {
            if (!TryOutingSurface(pocket,out var to) || !shop.MayTransfer(from,to,item)) return false;
            int cell = to.Storage != null ? to.FindPackInput(item) : to.Root.FindInput(item);
            if (cell < 0) return false;
            int start = origin.OriginIndex - from.Region.Start, end = cell - to.Region.Start;
            return shop.TryPlaceSelection(from,to,selected,default,end%to.Width-start%from.Width,end/to.Width-start/from.Width);
        }
    }

}
