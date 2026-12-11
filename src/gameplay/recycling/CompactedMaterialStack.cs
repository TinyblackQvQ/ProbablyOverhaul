using System;
using System.Globalization;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Recycling;

/// <summary>A 3x3 stack holding up to <see cref="MaxUnits"/> packed copies of one material with cumulative unit value.</summary>
public class CompactedMaterialStack : ItemComponent, IWritableMaterialStack, IItemUnitValue, IItemDropTarget,
    IMaterialUpgradeTarget, IPlayerItemUse, IItemTargetTool, IItemStateComponent, IItemInfoProvider
{
    public const string ComponentStateKey = "ps::component/compacted_material";

    private readonly MaterialCompactorKindDefinition kind;
    private readonly IItemFactory factory;
    private readonly TextRef materialName;
    private int count;
    private bool reserved;
    private long totalUnitValue;
    private bool probingTarget;
    private IGameItem cachedProbe;

    public MaterialCompactorKindDefinition Kind => kind;
    public ResourceId MaterialId => kind.MaterialId;
    public int UnitCount => count;
    public int MaxUnits => kind.MaxStack;
    public long UnitValue => Math.Max(0, totalUnitValue);
    public long SingleUnitValue => count > 0 ? Math.Max(0, totalUnitValue) / count : 0;
    public ItemDropHandlers OnDropItem { get; }
    public DialogueText ActionName => new("Mechanic", "mech_compacted_tooltip_take_out");

    public event Action<int> CountChanged;

    public CompactedMaterialStack(MaterialCompactorKindDefinition kind, IItemFactory factory, TextRef materialName)
    {
        this.kind = kind ?? throw new ArgumentNullException(nameof(kind));
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        this.materialName = materialName ?? throw new ArgumentNullException(nameof(materialName));
        count = 1;
        totalUnitValue = kind.MaterialBaseValue;
        OnDropItem = new ItemDropHandlers(this, TryAddLooseMaterial, CanAddLooseMaterial);
    }

    public void Initialize(int initialCount, long initialUnitValue)
    {
        if (reserved) throw new InvalidOperationException("The stack has an outstanding reservation.");
        if (initialCount < 1 || initialCount > MaxUnits)
            throw new ArgumentOutOfRangeException(nameof(initialCount));
        if (initialUnitValue < 0)
            throw new ArgumentOutOfRangeException(nameof(initialUnitValue));
        count = initialCount;
        totalUnitValue = initialUnitValue;
        MarkDataChanged();
        CountChanged?.Invoke(count);
    }

    public void AddUnits(int added, long addedValue)
    {
        if (reserved) throw new InvalidOperationException("The stack has an outstanding reservation.");
        if (added <= 0) throw new ArgumentOutOfRangeException(nameof(added));
        if (addedValue < 0) throw new ArgumentOutOfRangeException(nameof(addedValue));
        if (added > MaxUnits - count) throw new InvalidOperationException("Compacted material stack capacity exceeded.");
        count += added;
        totalUnitValue = totalUnitValue > long.MaxValue - addedValue ? long.MaxValue : totalUnitValue + addedValue;
        MarkDataChanged();
        CountChanged?.Invoke(count);
    }

    public bool TryTransferFrom(CompactedMaterialStack source)
    {
        return source?.Owner?.Lifecycle == ItemLifecycle.Alive && source.Kind.CompactedId.Equals(kind.CompactedId) &&
               MaterialCompactorCatalog.TryTransferUnits(source, this);
    }

    public ItemResourceReservation ReserveUnits(int amount, out long value)
    {
        value = 0;
        if (reserved || amount <= 0 || amount > count || Owner?.Lifecycle != ItemLifecycle.Alive) return null;
        value = amount == count ? totalUnitValue : (totalUnitValue / count) * amount;
        return ReserveChange(-amount, -value);
    }

    public ItemResourceReservation ReserveSpace(int amount, long value)
    {
        if (reserved || amount <= 0 || amount > MaxUnits - count || value < 0 || Owner?.Lifecycle != ItemLifecycle.Alive)
            return null;
        return ReserveChange(amount, value);
    }

    private ItemResourceReservation ReserveChange(int delta, long valueDelta)
    {
        reserved = true;
        return new ItemResourceReservation(Math.Abs(delta), commit =>
        {
            reserved = false;
            if (!commit) return;
            count += delta;
            totalUnitValue = valueDelta > 0 && totalUnitValue > long.MaxValue - valueDelta
                ? long.MaxValue : totalUnitValue + valueDelta;
        }, PublishChange);
    }

    private void PublishChange()
    {
        if (count == 0)
        {
            try { CountChanged?.Invoke(0); }
            finally { Owner?.Destroy(); }
        }
        else
        {
            MarkDataChanged();
            CountChanged?.Invoke(count);
        }
    }

    public bool TryConsumeUnits(int amount)
    {
        if (reserved || amount <= 0 || amount > count || Owner?.Lifecycle != ItemLifecycle.Alive) return false;
        long value = totalUnitValue / count * amount + Math.Max(0L, amount - (count - totalUnitValue % count));
        using var hold = ReserveChange(-amount, -value);
        hold.Commit();
        return true;
    }

    private void RemoveUnitsWithValue(int removedCount, long removedValue)
    {
        count = Math.Max(0, count - removedCount);
        totalUnitValue = Math.Max(0, totalUnitValue - removedValue);
        PublishChange();
    }

    public bool CanAddLooseMaterial(IGameItem loose)
    {
        if (reserved || !kind.CanAddByHand || count >= MaxUnits) return false;
        if (Owner?.Lifecycle != ItemLifecycle.Alive || loose == null || ReferenceEquals(loose, Owner)) return false;
        if (Owner.Components.Possession?.Owner is not Player owner) return false;
        if (!ReferenceEquals(loose.Components.Possession?.Owner, owner)) return false;
        return MaterialCompactorCatalog.IsPackable(kind, loose);
    }

    public bool TryAddLooseMaterial(IGameItem loose)
    {
        if (!CanAddLooseMaterial(loose)) return false;
        long value = MaterialCompactorCatalog.UnitValueOf(loose);
        using var credit = ReserveSpace(1, value);
        if (credit == null) return false;
        var notify = credit.Resolve(true);
        try { loose.Destroy(); }
        finally { notify?.Invoke(); }
        ItemSound.Play(Owner, GameAudio.Ratchet);
        return true;
    }

    public ItemDropResult UseMaterial(IGameItem material, ItemDropPhase phase) =>
        phase == ItemDropPhase.Preview
            ? (CanAddLooseMaterial(material) ? ItemDropResult.Accept : ItemDropResult.Pass)
            : (TryAddLooseMaterial(material) ? ItemDropResult.Accept : ItemDropResult.Pass);

    public bool CanUse(Player player) =>
        !reserved && player != null && Owner?.Lifecycle == ItemLifecycle.Alive && count > 0 &&
        ReferenceEquals(Owner.Components.Possession?.Owner, player);

    public bool TryUse(Player player)
    {
        if (!CanUse(player)) return false;
        long share = SingleUnitValue;
        using var transfer = ItemPossession.BeginTransfer();
        var loose = SpawnTransientUnit(share, Owner.Components.Possession);
        bool placed = TryPlaceUncompacted(loose, player);
        if (!placed)
        {
            loose.Destroy();
            return false;
        }
        ItemSound.Play(Owner, GameAudio.Ratchet);
        RemoveUnitsWithValue(1, share);
        return true;
    }

    private bool TryPlaceUncompacted(IGameItem loose, Player player)
    {
        if (Owner.ImmediateHolder() is IMaterialCompactor compactor)
        {
            var grid = compactor.InteriorGrid;
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                    if (compactor.InteriorStorage.TryPutGrid(loose, grid, x, y, 0))
                        return true;
        }
        var shopGrid = Owner.ImmediateHolder() as ShopGrid ?? SalvageContent.ShopHolder(Owner);
        if (MaterialCompactorCatalog.TryDeliverToShop(shopGrid, player.Inventory?.Session, loose))
            return true;
        var overflow = Owner.FindHolder<IItemOverflowDestination>();
        return overflow?.TryPlaceOverflow(loose) == true;
    }

    public bool CanUseOn(IGameItem target)
    {
        if (reserved || !kind.UsableOnTargets || probingTarget || count <= 0) return false;
        if (Owner?.Lifecycle != ItemLifecycle.Alive || target == null || target.Lifecycle != ItemLifecycle.Alive) return false;
        if (ReferenceEquals(target, Owner) || target.Definition.Id.Equals(kind.CompactedId)) return false;
        if (Owner.Components.Possession?.Owner is not Player owner) return false;
        if (!ReferenceEquals(target.Components.Possession?.Owner, owner)) return false;
        probingTarget = true;
        var probe = GetOrCreateProbe(SingleUnitValue, Owner.Components.Possession);
        try
        {
            if (probe.TryGet<IItemTargetTool>(out var tool) && tool.CanUseOn(target)) return true;
            if (target.TryGet<IItemDropTarget>(out var drop) && drop.OnDropItem.Invoke(probe, ItemDropPhase.Preview) == ItemDropResult.Accept)
                return true;
            return false;
        }
        finally
        {
            probingTarget = false;
            if (probe.Lifecycle != ItemLifecycle.Alive || probe.IsHeld())
            {
                if (ReferenceEquals(cachedProbe, probe)) cachedProbe = null;
            }
            else if (probe.Components.Possession != null)
            {
                using var clearTransfer = ItemPossession.BeginTransfer();
                ItemPossession.Transfer(probe, null);
            }
        }
    }

    private IGameItem GetOrCreateProbe(long unitValue, ItemPossession possession)
    {
        using var transfer = ItemPossession.BeginTransfer();
        if (cachedProbe == null || cachedProbe.Lifecycle != ItemLifecycle.Alive || cachedProbe.IsHeld())
            cachedProbe = factory.Create(kind.MaterialId);
        if (cachedProbe is IItemValueOverride overridable) overridable.CustomUnitValue = unitValue;
        ItemPossession.Transfer(cachedProbe, possession);
        return cachedProbe;
    }

    protected override void OnDestroyed()
    {
        if (cachedProbe != null)
        {
            var probe = cachedProbe;
            cachedProbe = null;
            if (probe.Lifecycle == ItemLifecycle.Alive && !probe.IsHeld()) probe.Destroy();
        }
    }

    public bool TryUseOn(IGameItem target)
    {
        if (!CanUseOn(target)) return false;
        long share = SingleUnitValue;
        probingTarget = true;
        IGameItem temp = null;
        try
        {
            using var transfer = ItemPossession.BeginTransfer();
            temp = SpawnTransientUnit(share, Owner.Components.Possession);
            bool acted = temp.TryGet<IItemTargetTool>(out var tool) && tool.TryUseOn(target);
            if (!acted && target.TryGet<IItemDropTarget>(out var drop))
                acted = drop.OnDropItem.Invoke(temp, ItemDropPhase.Use) == ItemDropResult.Accept;
            bool consumed = temp.Lifecycle != ItemLifecycle.Alive || temp.IsHeld();
            if (!acted && !consumed) return false;
            if (consumed) RemoveUnitsWithValue(1, share);
            return true;
        }
        finally
        {
            probingTarget = false;
            if (temp != null && temp.Lifecycle == ItemLifecycle.Alive && !temp.IsHeld()) temp.Destroy();
        }
    }

    private IGameItem SpawnTransientUnit(long unitValue, ItemPossession possession)
    {
        var temp = factory.Create(kind.MaterialId);
        if (temp is IItemValueOverride overridable) overridable.CustomUnitValue = unitValue;
        if (possession != null) ItemPossession.Transfer(temp, possession);
        return temp;
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        var shop = context.Host as ShopSession;
        string mat = materialName.Value;
        output.Add(new ItemInfoEntry(
            Format(shop, "mech_compacted_tooltip_count", "{0}: {1}/{2}", mat, count, MaxUnits),
            null, ItemHintStyle.Label));
        if (kind.UsableOnTargets)
        {
            output.Add(new ItemInfoEntry(
                Format(shop, "mech_compacted_tooltip_use", "Works in place of {0}, in machines and when used on items, one at a time.", mat),
                null, ItemHintStyle.Label));
        }
        else
        {
            output.Add(new ItemInfoEntry(
                Format(shop, "mech_compacted_tooltip_machines", "Works in place of {0} in machines, one at a time.", mat),
                null, ItemHintStyle.Label));
        }
        if (kind.CanAddByHand)
        {
            output.Add(new ItemInfoEntry(
                Format(shop, "mech_compacted_tooltip_add", "Use {0} on it to add one.", mat),
                null, ItemHintStyle.Muted));
        }
        output.Add(new ItemInfoEntry(
            Format(shop, "mech_compacted_tooltip_take_out", "Activate to take one out."),
            null, ItemHintStyle.Muted));
    }

    private static string Format(ShopSession shop, string key, string fallback, params object[] args)
    {
        string raw = shop?.Text("Mechanic", key);
        string template = string.IsNullOrEmpty(raw) || string.Equals(raw, key, StringComparison.Ordinal) ? fallback : raw;
        return args.Length == 0 ? template : string.Format(CultureInfo.CurrentCulture, template, args);
    }

    public string StateKey => ComponentStateKey;
    public int SchemaVersion => 1;

    public JObject SaveData() => new()
    {
        ["count"] = count,
        ["unitValue"] = totalUnitValue
    };

    public void ReadData(JObject data, int version)
    {
        if (reserved) throw new InvalidOperationException("The stack has an outstanding reservation.");
        if (version != 1 || data == null)
            throw new ArgumentException("Invalid compacted material snapshot.");
        var countToken = data["count"];
        var valueToken = data["unitValue"];
        if (countToken?.Type != JTokenType.Integer || valueToken?.Type != JTokenType.Integer)
            throw new ArgumentException("Invalid compacted material fields.");
        long nextCount = countToken.Value<long>();
        long nextValue = valueToken.Value<long>();
        if (nextCount < 1 || nextCount > MaxUnits || nextValue < 0)
            throw new ArgumentException("Compacted material snapshot values out of range.");
        count = (int)nextCount;
        totalUnitValue = nextValue;
        MarkDataChanged();
        CountChanged?.Invoke(count);
    }
}
