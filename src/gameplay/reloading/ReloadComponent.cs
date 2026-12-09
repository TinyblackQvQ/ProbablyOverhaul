using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Reloading;

/// <summary>Sharable reload-component descriptor and shared helpers for discrete reloading stock.</summary>
public class ReloadComponent : IReloadComponent, IItemInfoProvider, ISharableComponent
{
    public ReloadComponentKind Kind { get; }
    public int Caliber { get; }
    public long FullValue { get; }
    public bool IsSingle { get; }

    public ReloadComponent(ReloadComponentKind kind, int caliber, long fullValue, bool isSingle = false)
    {
        Kind = kind;
        Caliber = caliber;
        FullValue = Math.Max(0, fullValue);
        IsSingle = isSingle;
    }

    public virtual void WriteInfo(in ItemInfoContext context, IItemInfoWriter output) { }

    public static int GetUsesLeft(IGameItem item)
    {
        if (item == null || item.Lifecycle != ItemLifecycle.Alive) return 0;
        if (item.TryGet<IReloadComponent>(out var comp) && comp.IsSingle) return 1;
        return item.TryGet<IUseCountItem>(out var counter) ? Math.Max(0, counter.Uses) : 0;
    }

    public static bool ConsumeOne(IGameItem item) => ConsumeUses(item, 1);

    public static bool ConsumeUses(IGameItem item, int count)
    {
        if (count <= 0) return true;
        if (item == null || item.Lifecycle != ItemLifecycle.Alive) return false;
        if (item.TryGet<IReloadComponent>(out var comp) && comp.IsSingle)
        {
            if (count > 1) return false;
            item.Destroy();
            return true;
        }
        return item.TryGet<IUseCountItem>(out var counter) && counter.TryUse(count);
    }

    /// <summary>Collects live items stored inside a sub-grid sorted in row-major (Y, then X) order.</summary>
    public static List<IGameItem> ItemsInGridOrder(SlotStorage slots, SlotGrid grid)
    {
        var entries = new List<(int Offset, IGameItem Item)>();
        foreach (var placement in slots.Contents)
        {
            if (!grid.ContainsIndex(placement.OriginIndex)) continue;
            if (placement.Item.Lifecycle != ItemLifecycle.Alive) continue;
            entries.Add((placement.OriginIndex - grid.Start, placement.Item));
        }
        entries.Sort(static (a, b) => a.Offset.CompareTo(b.Offset));
        var result = new List<IGameItem>(entries.Count);
        for (int i = 0; i < entries.Count; i++) result.Add(entries[i].Item);
        return result;
    }

    /// <summary>Adds discrete uses into a machine sub-grid by topping up partial matching containers before spawning new boxes.</summary>
    public static int AddUsesToGrid(IGameItem owner, SlotStorage slots, SlotGrid grid, IItemFactory factory,
        IItemRegistry registry, ResourceId componentId, int uses, ICollection<IGameItem> unplaced = null)
    {
        if (uses <= 0) return 0;
        int remaining = uses;
        foreach (var existing in ItemsInGridOrder(slots, grid))
        {
            if (remaining <= 0) break;
            if (!existing.Definition.Id.Equals(componentId)) continue;
            if (!existing.TryGet<IUseCountItem>(out var counter) || !counter.Transferable) continue;
            int room = counter.MaxUses - counter.Uses;
            if (room <= 0) continue;
            int added = Math.Min(room, remaining);
            counter.SetUses(counter.Uses + added);
            remaining -= added;
        }
        if (remaining <= 0 || !registry.TryGet(componentId, out _)) return remaining;
        var overflow = owner?.FindHolder<IItemOverflowDestination>();
        using var handoff = ItemPossession.BeginTransfer();
        for (int i = 0; i < 100 && remaining > 0; i++)
        {
            var created = factory.Create(componentId);
            if (owner != null) ItemPossession.Transfer(created, owner.Components.Possession);
            int chunk = 1;
            if (created.TryGet<IUseCountItem>(out var counter) && counter.MaxUses > 0)
            {
                chunk = Math.Min(counter.MaxUses, remaining);
                counter.SetUses(chunk);
            }
            remaining -= chunk;
            if (!TryPlaceOrOverflow(owner, slots, grid, created, overflow))
            {
                if (unplaced != null) unplaced.Add(created);
                else created.Destroy();
            }
        }
        return remaining;
    }

    public static bool TryPlaceOrOverflow(IGameItem owner, SlotStorage slots, SlotGrid grid, IGameItem item,
        IItemOverflowDestination overflow = null)
    {
        for (int y = 0; y < grid.Height; y++)
            for (int x = 0; x < grid.Width; x++)
                if (slots.TryPutGrid(item, grid, x, y, item.Shape.Rotation))
                    return true;
        if (owner != null && HopperRoutes.TryOverflow(owner, slots, grid, item))
            return true;
        overflow ??= owner?.FindHolder<IItemOverflowDestination>();
        return overflow?.TryPlaceOverflow(item) == true;
    }

    internal static string ItemLabel(ShopSession shop, ResourceId itemId)
    {
        if (shop != null)
        {
            string localized = shop.Texts.ForSource(itemId.Source).Bind(itemId, "name").Value;
            if (!string.IsNullOrEmpty(localized)) return localized;
            if (shop.Catalog.Results.Get(BuiltInFlows.Items).TryGet(itemId, out var def) && !string.IsNullOrEmpty(def.DefaultName))
                return def.DefaultName;
        }
        return itemId.Id;
    }

    internal static string FormatMechanic(ShopSession shop, string key, string fallback, params object[] args)
    {
        string value = shop?.Text("Mechanic", key);
        string template = string.IsNullOrEmpty(value) || string.Equals(value, key, StringComparison.Ordinal) ? fallback : value;
        return args.Length == 0 ? template : string.Format(System.Globalization.CultureInfo.CurrentCulture, template, args);
    }
}
