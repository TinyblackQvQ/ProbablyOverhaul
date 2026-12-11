using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace ProbablyOverhaul.Recycling;

internal sealed class MaterialDraw : IDisposable
{
    private readonly List<ItemResourceReservation> holds = new();
    private readonly List<(IMaterialUnitSource Source, int Count)> units = new();

    internal void Add(IMaterialUnitSource source, int count)
    {
        for (int i = 0; i < units.Count; i++)
            if (ReferenceEquals(units[i].Source, source))
            {
                units[i] = (source, checked(units[i].Count + count));
                return;
            }
        units.Add((source, count));
    }

    internal bool Pay(IItemPower power, int cost)
    {
        if (cost > 0 && power == null) return false;
        (IMaterialUnitSource Source, int Count) legacy = default;
        for (int i = 0; i < units.Count; i++)
        {
            var entry = units[i];
            if (entry.Source is IReservableMaterialUnits reservable)
            {
                if (!Hold(reservable.ReserveUnits(entry.Count, out _), entry.Count)) return false;
            }
            else
            {
                if (legacy.Source != null) return false;
                legacy = entry;
            }
        }
        if (cost > 0 && power is IReservableItemPower cell)
        {
            if (!Hold(cell.ReserveUpTo(cost), cost)) return false;
        }
        else if (cost > 0 && (legacy.Source != null || !power.TrySupply(cost))) return false;
        if (legacy.Source != null && !legacy.Source.TryConsumeUnits(legacy.Count)) return false;
        notifications = new List<Action>(holds.Count);
        foreach (var hold in holds)
        {
            var notify = hold.Resolve(true);
            if (notify != null) notifications.Add(notify);
        }
        return true;
    }

    private bool Hold(ItemResourceReservation hold, int expected)
    {
        if (hold == null) return false;
        holds.Add(hold);
        return hold.Amount == expected;
    }

    private List<Action> notifications;

    public void Dispose()
    {
        foreach (var hold in holds) hold.Dispose();
        if (notifications == null) return;
        List<Exception> failures = null;
        foreach (var notify in notifications)
        {
            try { notify(); }
            catch (Exception e) { (failures ??= new()).Add(e); }
        }
        notifications = null;
        if (failures != null) throw new AggregateException(failures);
    }
}
