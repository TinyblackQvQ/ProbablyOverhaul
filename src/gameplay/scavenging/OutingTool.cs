using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Scavenging;

/// <summary>Report this tool kind only in the carry slots or on an outing's ground, through unlocked ancestors.</summary>
public sealed class OutingTool : ItemComponent
{
    private readonly ResourceId kind;
    private ScavengingRisk active;
    private readonly List<ItemComponents> ancestors = new();
    private readonly List<ItemComponents> locks = new();
    private readonly DynamicEffect update;
    public OutingTool(ResourceId kind)
    {
        if (kind.Kind != "outing_tool") throw new ArgumentException("Expected an outing tool ID.", nameof(kind));
        this.kind = kind;
        update = new DynamicEffect(Refresh, ItemPossession.AfterTransfer);
    }

    protected override void OnCreated()
    {
        Owner.Components.HolderChanged += update.Invalidate;
        update.Invalidate();
    }

    private void Refresh()
    {
        ClearAncestors();
        var current = Owner;
        ISlotStorageOwner holder;
        while ((holder = current.ImmediateHolder()) is IItemOwnedComponent parent && parent.Owner is {} container)
        {
            current = container;
            current.Components.HolderChanged += update.Invalidate;
            ancestors.Add(current.Components);
            if (current.Storage is ILockableStorage storage)
            {
                current.Components.InformationChanged += update.Invalidate;
                locks.Add(current.Components);
                if (storage.IsLocked) { MoveTo(null); return; }
            }
        }
        var traveller = holder is PlayerCarryInventory ? Owner.Components.Possession?.Owner as Player :
            (holder as ShopGrid)?.OutingTraveller;
        MoveTo(traveller != null && traveller.TryGet<ScavengingRisk>(out var rules) ? rules : null);
    }

    private void MoveTo(ScavengingRisk next)
    {
        if (ReferenceEquals(active, next)) return;
        var previous = active;
        active = next;
        try { previous?.ChangeToolCount(kind, -1); }
        finally { next?.ChangeToolCount(kind, 1); }
    }

    private void ClearAncestors()
    {
        foreach (var ancestor in ancestors) ancestor.HolderChanged -= update.Invalidate;
        foreach (var ancestor in locks) ancestor.InformationChanged -= update.Invalidate;
        ancestors.Clear();
        locks.Clear();
    }

    protected override void OnDestroyed()
    {
        update.Dispose();
        if (Owner != null) Owner.Components.HolderChanged -= update.Invalidate;
        ClearAncestors();
        MoveTo(null);
    }
}
