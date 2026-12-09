using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

/// <summary>Reusable component backing vanilla UseCountHelper semantics with safe bounds and persistence.</summary>
public class UseCountComponent : ItemComponent, IUseCountItem, IItemTargetTool, IItemUnitValue, IItemStateComponent, IItemInfoProvider, IEarlyItemProcessor, Unity.Visuals.IRenderState
{
    private event Action renderChanged;
    event Action Unity.Visuals.IRenderState.Changed
    {
        add => renderChanged += value;
        remove => renderChanged -= value;
    }
    private readonly bool useAutoValue;
    private readonly long baseValue;
    private readonly long valuePerUse;
    private readonly Func<int, int, long> valueCalculator;

    public int Uses { get; private set; }
    public int MaxUses { get; private set; }
    public bool Transferable { get; }
    public bool DestroyOnEmpty { get; }
    public int RefillDays { get; private set; }
    public int RefillProgress { get; private set; }

    public long UnitValue
    {
        get
        {
            if (valueCalculator != null) return Math.Max(0L, valueCalculator(Uses, MaxUses));
            if (!useAutoValue) return Owner?.Definition.DefaultUnitValue ?? baseValue;
            decimal total = baseValue + (decimal)Uses * valuePerUse;
            return (long)Math.Clamp(total, 0m, long.MaxValue);
        }
    }

    public event Action<IUseCountItem> Changed;

    public UseCountComponent(int maxUses, int initialUses = -1, bool transferable = true, bool destroyOnEmpty = true,
        bool useAutoValue = false, long baseValue = 0, long valuePerUse = 0, int refillDays = 0,
        Func<int, int, long> valueCalculator = null)
    {
        if (maxUses < 0) throw new ArgumentOutOfRangeException(nameof(maxUses));
        if (refillDays < 0) throw new ArgumentOutOfRangeException(nameof(refillDays));
        MaxUses = maxUses;
        Uses = initialUses < 0 ? maxUses : Math.Clamp(initialUses, 0, maxUses);
        Transferable = transferable;
        DestroyOnEmpty = destroyOnEmpty;
        this.useAutoValue = useAutoValue;
        this.baseValue = baseValue;
        this.valuePerUse = valuePerUse;
        this.valueCalculator = valueCalculator;
        RefillDays = refillDays;
    }

    /// <summary>Computes vanilla proportional reload-component value (minimum 1 while uses remain).</summary>
    public static long ProportionalValue(long fullValue, int uses, int maxUses)
    {
        if (uses <= 0 || fullValue <= 0) return 0;
        int denom = Math.Max(1, maxUses);
        double ratio = Math.Clamp((double)uses / denom, 0.0, 1.0);
        return Math.Max(1L, (long)Math.Round(fullValue * ratio, MidpointRounding.ToEven));
    }

    /// <summary>Registers this component under all active capability interfaces for its configuration.</summary>
    public static UseCountComponent Attach(ItemBuilder builder, int maxUses, int initialUses = -1,
        bool transferable = true, bool destroyOnEmpty = true, bool useAutoValue = false,
        long baseValue = 0, long valuePerUse = 0, int refillDays = 0,
        Func<int, int, long> valueCalculator = null)
    {
        if (builder == null) throw new ArgumentNullException(nameof(builder));
        var component = new UseCountComponent(maxUses, initialUses, transferable, destroyOnEmpty,
            useAutoValue, baseValue, valuePerUse, refillDays, valueCalculator);
        builder.Add<IUseCountItem>(component);
        if (transferable) builder.Add<IItemTargetTool>(component);
        if (useAutoValue || valueCalculator != null) builder.Add<IItemUnitValue>(component);
        if (refillDays > 0) builder.Add<IEarlyItemProcessor>(component);
        return component;
    }

    public bool CanUse(int count = 1) => count >= 0 && Uses >= count;

    public bool TryUse(int count = 1)
    {
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (count == 0) return true;
        if (Uses < count) return false;
        Owner?.Runtime?.RequireMainThread();
        Uses -= count;
        NotifyChanged();
        if (DestroyOnEmpty && Uses == 0 && Owner?.Lifecycle == ItemLifecycle.Alive)
            Owner.Destroy();
        return true;
    }

    public void Replenish(int count)
    {
        if (count <= 0) return;
        SetUses((int)Math.Clamp((long)Uses + count, 0, MaxUses));
    }

    public void SetUses(int count)
    {
        Owner?.Runtime?.RequireMainThread();
        int clamped = Math.Clamp(count, 0, MaxUses);
        if (clamped == Uses) return;
        Uses = clamped;
        NotifyChanged();
    }

    public void SetMaxUses(int maxUses)
    {
        if (maxUses < 0) throw new ArgumentOutOfRangeException(nameof(maxUses));
        Owner?.Runtime?.RequireMainThread();
        int clampedUses = Math.Min(Uses, maxUses);
        if (maxUses == MaxUses && clampedUses == Uses) return;
        MaxUses = maxUses;
        Uses = clampedUses;
        NotifyChanged();
    }

    public bool CanPourInto(IGameItem target)
    {
        if (!Transferable || Uses <= 0 || target == null || Owner == null || ReferenceEquals(Owner, target))
            return false;
        if (Owner.Lifecycle != ItemLifecycle.Alive || target.Lifecycle != ItemLifecycle.Alive)
            return false;
        if (!Owner.Definition.Id.Equals(target.Definition.Id))
            return false;
        return target.TryGet<IUseCountItem>(out var destination) && destination.Uses < destination.MaxUses;
    }

    public int TryPourInto(IGameItem target)
    {
        if (!CanPourInto(target)) return 0;
        Owner?.Runtime?.RequireMainThread();
        var destination = target.Get<IUseCountItem>();
        int room = Math.Max(0, destination.MaxUses - destination.Uses);
        int moved = Math.Min(Uses, room);
        if (moved <= 0) return 0;
        destination.SetUses(destination.Uses + moved);
        Uses -= moved;
        NotifyChanged();
        if (DestroyOnEmpty && Uses == 0 && Owner.Lifecycle == ItemLifecycle.Alive)
            Owner.Destroy();
        return moved;
    }

    public bool CanUseOn(IGameItem target) =>
        CanPourInto(target) && Owner?.Components.Possession is { } holder && holder.Contains(target);

    public bool TryUseOn(IGameItem target) =>
        CanUseOn(target) && TryPourInto(target) > 0;

    public void ProcessEarly(ItemProcessTrigger trigger)
    {
        if (trigger != ItemProcessTrigger.Overnight || RefillDays <= 0) return;
        if (Uses >= MaxUses)
        {
            if (RefillProgress != 0)
            {
                RefillProgress = 0;
                NotifyChanged();
            }
            return;
        }
        int next = RefillProgress + 1;
        if (next >= RefillDays)
        {
            Uses = Math.Min(MaxUses, Uses + 1);
            RefillProgress = 0;
        }
        else
        {
            RefillProgress = next;
        }
        NotifyChanged();
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        int maximum = MaxUses == 0 ? 1 : MaxUses;
        var shop = context.Host as ShopSession;
        string title = TextOrDefault(shop, "mech_use_count_use_left", "Uses");
        output.Add(new ItemInfoEntry($"{Uses}/{maximum}", Uses, maximum, title));
        if (RefillDays <= 0) return;
        int period = Math.Max(1, RefillDays);
        string rate = FormatOrDefault(shop, "mech_use_count_refill", "Refills 1 use every {0} day(s).", period);
        output.Add(new ItemInfoEntry(rate));
        if (Uses >= MaxUses) return;
        int remaining = Math.Max(1, period - RefillProgress);
        string nextLine = remaining == 1
            ? TextOrDefault(shop, "mech_use_count_refill_tomorrow", "Next refill tomorrow.")
            : FormatOrDefault(shop, "mech_use_count_refill_next", "Next refill in {0} days.", remaining);
        output.Add(new ItemInfoEntry(nextLine));
    }

    private static string TextOrDefault(ShopSession shop, string key, string fallback)
    {
        string value = shop?.Text("Mechanic", key);
        return string.IsNullOrEmpty(value) || string.Equals(value, key, StringComparison.Ordinal) ? fallback : value;
    }

    private static string FormatOrDefault(ShopSession shop, string key, string fallback, int arg)
    {
        string value = shop?.Text("Mechanic", key);
        if (string.IsNullOrEmpty(value) || string.Equals(value, key, StringComparison.Ordinal))
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, fallback, arg);
        return string.Format(System.Globalization.CultureInfo.CurrentCulture, value, arg);
    }

    private void NotifyChanged()
    {
        MarkDataChanged();
        Changed?.Invoke(this);
        renderChanged?.Invoke();
    }

    public string StateKey => "ps::component/use_count";
    public int SchemaVersion => 1;

    public JObject SaveData()
    {
        var data = new JObject
        {
            ["uses"] = Uses,
            ["max"] = MaxUses
        };
        if (RefillDays > 0)
        {
            data["refillDays"] = RefillDays;
            data["refillProgress"] = RefillProgress;
        }
        return data;
    }

    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["uses"]?.Type != JTokenType.Integer || data["max"]?.Type != JTokenType.Integer)
            throw new ArgumentException("Invalid use count state.");
        int max = (int)data["max"];
        int uses = (int)data["uses"];
        if (max < 0 || uses < 0)
            throw new ArgumentException("Negative use count state.");
        MaxUses = max;
        Uses = Math.Min(uses, max);
        if (data["refillDays"]?.Type == JTokenType.Integer)
            RefillDays = Math.Max(0, (int)data["refillDays"]);
        if (data["refillProgress"]?.Type == JTokenType.Integer)
            RefillProgress = Math.Max(0, (int)data["refillProgress"]);
        NotifyChanged();
    }
}
