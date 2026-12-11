using System;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Items;

/// <summary>Physical copies represented by this item. Reserve one copy before crediting its use.
/// Resolving consumes it and the deferred notification releases the final item. Return null to refuse.</summary>
public interface IItemUnitCount : IItemComponent
{
    int UnitCount { get; }
    ItemResourceReservation TryReserveOne();
}

public sealed class ItemUnitCount : ItemComponent, IItemUnitCount, IItemStateComponent
{
    private bool reserved;
    public int UnitCount { get; private set; }
    public string StateKey => "probablystolen::component/item_unit_count";
    public int SchemaVersion => 1;

    public ItemUnitCount(int count = 1) => SetCount(count);

    public void SetCount(int count)
    {
        if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
        if (reserved) throw new InvalidOperationException("An item serving is reserved.");
        if (UnitCount == count) return;
        Owner?.Runtime?.RequireMainThread();
        UnitCount = count;
        MarkDataChanged();
    }

    public ItemResourceReservation TryReserveOne()
    {
        if (reserved || Owner?.Lifecycle != ItemLifecycle.Alive || UnitCount <= 0) return null;
        Owner.Runtime?.RequireMainThread();
        reserved = true;
        return new ItemResourceReservation(1, commit =>
        {
            if (commit) UnitCount--;
            reserved = false;
        }, () =>
        {
            if (UnitCount == 0) Owner?.Destroy();
            else MarkDataChanged();
        });
    }

    public JObject SaveData() => new() { ["count"] = UnitCount };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["count"]?.Type != JTokenType.Integer ||
            !int.TryParse(data["count"].ToString(), out int count) || count <= 0)
            throw new ArgumentException("Invalid item unit count.");
        SetCount(count);
    }
}
