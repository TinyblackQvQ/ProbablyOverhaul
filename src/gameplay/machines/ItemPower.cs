using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Machines;

/// <summary>Checks or draws whole units of power from a source, including partial draws up to <see cref="Available"/>.</summary>
public interface IItemPower : IItemComponent
{
    int Available { get; }
    bool CanSupply(int amount);
    bool TrySupply(int amount);
    int TrySupplyUpTo(int maxAmount);
}

/// <summary>Power source backed by a finite readable capacity and current charge.</summary>
public interface IStoredItemPower : IItemPower
{
    int Capacity { get; }
    int Charge { get; }
}

public static class PowerSupply
{
    /// <summary>Draw once from each distinct source, committing only when the full request is covered.
    /// Reservable sources can split a draw. A source offering only TrySupply can cover the whole draw in one operation.</summary>
    public static bool TrySupplyAcross(IReadOnlyList<IItemPower> sources, int amount)
    {
        if (sources == null) throw new ArgumentNullException(nameof(sources));
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (amount == 0) return true;
        var reservations = new List<PowerReservation>();
        var contributing = new List<IReservableItemPower>();
        var seen = new HashSet<IItemPower>(PowerIdentity.Instance);
        int remaining = amount;
        try
        {
            for (int i = 0; i < sources.Count; i++)
            {
                var source = sources[i];
                if (source == null || !seen.Add(source)) continue;
                if (source is IReservableItemPower reservable && Reserve(reservable))
                {
                    if (remaining == 0) break;
                    contributing.Add(reservable);
                    continue;
                }

                // An external exact draw can notify synchronously. It must run with no other source held or debited.
                Release();
                if (source.CanSupply(amount) && source.TrySupply(amount)) return true;
                foreach (var previous in contributing)
                {
                    Reserve(previous);
                    if (remaining == 0) break;
                }
                if (remaining == 0) break;
            }
            if (remaining > 0) return false;
            var notifications = new List<Action>(reservations.Count);
            foreach (var hold in reservations)
                if (hold.Resolve(true) is { } notify) notifications.Add(notify);
            List<Exception> errors = null;
            foreach (var notify in notifications)
                try { notify(); } catch (Exception e) { (errors ??= new()).Add(e); }
            if (errors != null) throw new AggregateException("Power was supplied, but notifications failed.", errors);
            return true;
        }
        finally { Release(); }

        bool Reserve(IReservableItemPower source)
        {
            var hold = source.ReserveUpTo(remaining);
            if (hold == null) return false;
            reservations.Add(hold);
            if (hold.Amount > remaining) throw new InvalidOperationException("A power source reserved more than requested.");
            remaining -= hold.Amount;
            return true;
        }

        void Release()
        {
            for (int i = reservations.Count - 1; i >= 0; i--) reservations[i].Dispose();
            reservations.Clear();
            remaining = amount;
        }
    }

    private sealed class PowerIdentity : IEqualityComparer<IItemPower>
    {
        internal static readonly PowerIdentity Instance = new();
        public bool Equals(IItemPower x, IItemPower y) => ReferenceEquals(x, y);
        public int GetHashCode(IItemPower source) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(source);
    }
}

/// <summary>Current energy required for one operation with the machine's installed configuration.
/// Reading the draw does not consume power or require an available job.</summary>
public interface IMachinePowerDraw : IItemComponent
{
    int PowerDraw { get; }
}

/// <summary>Stores and supplies a finite charge. Register IRechargeablePower only for cells that accept external charging.</summary>
public class StoredItemPower : ItemComponent, IStoredItemPower, IReservableItemPower, IItemStateComponent
{
    private bool released;
    private int reserved;

    public int Capacity { get; }
    public int Charge { get; private set; }
    public string StateKey => "probablystolen::component/item_power";
    public int SchemaVersion => 1;

    public StoredItemPower(int capacity, int initialCharge)
    {
        if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        Capacity = capacity;
        ValidateCharge(initialCharge);
        Charge = initialCharge;
    }

    public virtual int Available => released ? 0 : Charge - reserved;

    public virtual PowerReservation ReserveUpTo(int maximum)
    {
        Owner?.Runtime?.RequireMainThread();
        ValidateAmount(maximum);
        int amount = Math.Min(maximum, Math.Min(Available, Charge - reserved));
        if (released || amount <= 0) return null;
        reserved += amount;
        return new PowerReservation(amount, commit =>
        {
            reserved -= amount;
            if (commit) Charge -= amount;
        }, MarkDataChanged);
    }

    public bool CanSupply(int amount)
    {
        ValidateAmount(amount);
        return !released && Charge - reserved >= amount && Available >= amount;
    }

    public bool TrySupply(int amount)
    {
        Owner?.Runtime?.RequireMainThread();
        if (!CanSupply(amount)) return false;
        SetCharge(Charge - amount);
        return true;
    }

    public int TrySupplyUpTo(int maxAmount)
    {
        Owner?.Runtime?.RequireMainThread();
        ValidateAmount(maxAmount);
        if (released || maxAmount == 0) return 0;
        int supplied = Math.Min(maxAmount, Math.Min(Available, Charge - reserved));
        if (supplied <= 0) return 0;
        SetCharge(Charge - supplied);
        return supplied;
    }

    protected int AddCharge(int amount)
    {
        RequireAvailable();
        ValidateAmount(amount);
        int added = Math.Min(amount, Capacity - Charge);
        SetCharge(Charge + added);
        return added;
    }

    public JObject SaveData() => new JObject { ["charge"] = Charge };

    public void ReadData(JObject data, int schemaVersion)
    {
        RequireAvailable();
        if (schemaVersion != SchemaVersion || data?["charge"]?.Type != JTokenType.Integer)
            throw new ArgumentException("Expected a battery snapshot with an integer charge.", nameof(data));
        int charge = data.Value<int>("charge");
        ValidateCharge(charge);
        if (charge < reserved) throw new InvalidOperationException("The saved charge cannot cover outstanding power reservations.");
        SetCharge(charge);
    }

    private void SetCharge(int charge)
    {
        if (charge == Charge) return;
        Charge = charge;
        MarkDataChanged();
    }

    protected override void OnDestroyed() => released = true;

    private void RequireAvailable()
    {
        if (released) throw new ObjectDisposedException(GetType().Name);
        Owner?.Runtime?.RequireMainThread();
    }

    private static void ValidateAmount(int amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
    }

    private void ValidateCharge(int charge)
    {
        if (charge < 0 || charge > Capacity) throw new ArgumentOutOfRangeException(nameof(charge));
    }
}

public sealed class ItemPower : StoredItemPower, IRechargeablePower
{
    public ItemPower(int capacity, int initialCharge) : base(capacity, initialCharge) { }
    public int Recharge(int amount) => AddCharge(amount);
    public bool IsFull => Charge == Capacity;
}

public interface IRechargeablePower : IItemPower
{
    bool IsFull { get; }
    int Recharge(int amount);
}

public interface IRechargeableMachine : IItemComponent
{
    void Recharge(int amount);
}

internal static class PowerCharging
{
    internal static void ChargeBattery(IGameItem item, int amount)
    {
        if (item != null && item.TryGet<IRechargeablePower>(out var battery))
            battery.Recharge(amount);
    }
    internal static void ChargeAdjacent(IGameItem source, int amount)
    {
        var storage = source.Slots();
        if (storage?.GridOf(source) is not SlotGrid grid || !storage.TryGetPlacement(source, out var placement)) return;
        var seen = new List<IGameItem>();
        var shape = source.Shape;
        int start = placement.OriginIndex - grid.Start;
        for (int y = 0; y < shape.Grid.GetHeight(shape.Rotation); y++)
            for (int x = 0; x < shape.Grid.GetWidth(shape.Rotation); x++)
                if (shape.Grid.Contains(x, y, shape.Rotation))
                {
                    int gx = start % grid.Width + x, gy = start / grid.Width + y;
                    CollectAt(gx - 1, gy); CollectAt(gx + 1, gy); CollectAt(gx, gy - 1); CollectAt(gx, gy + 1);
                }
        foreach (var other in seen)
        {
            if (!storage.TryGetPlacement(source, out var current) || current.OriginIndex != placement.OriginIndex) break;
            if (!storage.ContainsItem(other)) continue;
            if (other.TryGet<IRechargeablePower>(out var battery)) battery.Recharge(amount);
            else if (other.TryGet<IRechargeableMachine>(out var machine)) machine.Recharge(amount);
        }
        void CollectAt(int x, int y)
        {
            if ((uint)x >= grid.Width || (uint)y >= grid.Height) return;
            var cell = storage.GetSlot(grid.Index(x, y));
            var other = cell is ModuleOccupy occupied ? occupied.MainSlot.Item : cell?.Item;
            if (other == null || ReferenceEquals(other, source) || seen.Contains(other)) return;
            seen.Add(other);
        }
    }
}
