using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Scavenging;

/// <summary>Cached localization bindings for the dumping ground hidden stash.</summary>
public class HiddenStashTexts
{
    public TextRef RepairTooltip { get; }
    public TextRef FoundNotice { get; }
    public TextRef ScrapName { get; }

    public HiddenStashTexts(TextCatalog texts, ResourceId itemId)
    {
        RepairTooltip = texts.Bind(itemId, "tooltip_repair", "Jammed shut. Use {0} on it to repair it: {1}/{2}");
        FoundNotice = texts.Bind(itemId, "notify_found", "You discovered a hidden stash buried in the dumping ground!");
        ScrapName = texts.Bind(StockItem.Item("scrap_metal"), "name", "Scrap Metal");
    }
}

/// <summary>Immovable 6x3 container with an 8x8 smuggler-bay interior unlocked by repairing with Scrap Metal at the dumping ground.</summary>
public class HiddenStashContainer : ItemGridContainer, ILockableStorage, IPersistentOutingStashItem, IUnpoweredStorageScope,
    IShopFixture, IItemDropTarget, IMaterialUpgradeTarget, IItemUnitValue, IItemInfoProvider
{
    public static readonly ResourceId ScrapMetalId = StockItem.Item("scrap_metal");

    private readonly IItemFactory factory;
    private readonly HiddenStashTexts texts;
    private readonly Action<ShopSession, IItemFactory, Action<IGameItem>> populateLoot;
    private readonly IWritableBaseProperty<int> requiredRepairs;
    private ShopSession activeShop;
    private int repairs;
    private bool looted, populating;
    private long addedValue;
    private bool allowSystemRelocate;

    public ItemDropHandlers OnDropItem { get; }
    public IModifiableProperty<int> RequiredRepairs => requiredRepairs;
    public int Repairs => repairs;
    public bool IsRepaired => repairs >= Math.Max(0, requiredRepairs.Value);
    public bool IsLocked => !IsRepaired;
    public bool Looted => looted;
    public bool IgnoreInAbandonCheck => true;
    public bool SuppressesShopPower => true;
    public bool CanRelocate => allowSystemRelocate;
    public long UnitValue => checked((Owner?.Definition.DefaultUnitValue ?? 0L) + addedValue);
    public event Action Repaired;

    public HiddenStashContainer(
        IItemFactory factory,
        int width,
        int height,
        Func<IGameItem, bool> accepts,
        int baseRequiredRepairs,
        HiddenStashTexts texts,
        Action<ShopSession, IItemFactory, Action<IGameItem>> populateLoot)
        : base(factory, width, height, accepts)
    {
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        this.texts = texts ?? throw new ArgumentNullException(nameof(texts));
        this.populateLoot = populateLoot;
        requiredRepairs = new ModifiableProperty<int>(Math.Max(0, baseRequiredRepairs), static (a, b) => checked(a + b));
        OnDropItem = new ItemDropHandlers(this, TryRepairWith, CanRepairWith);
    }

    internal void SetActiveShop(ShopSession shop) => activeShop = shop;
    internal void SetSystemRelocate(bool value) => allowSystemRelocate = value;

    public void Unlock()
    {
        Owner?.Runtime?.RequireMainThread();
        int needed = Math.Max(0, requiredRepairs.Value);
        if (repairs >= needed) return;
        repairs = needed;
        MarkDataChanged();
        Owner?.Components.NotifyInformationChanged();
        Repaired?.Invoke();
    }

    public bool CanRepairWith(IGameItem material)
    {
        if (IsRepaired || Owner?.Lifecycle != ItemLifecycle.Alive || material?.Lifecycle != ItemLifecycle.Alive)
            return false;
        if (ReferenceEquals(material, Owner) || !material.Definition.Id.Equals(ScrapMetalId))
            return false;
        var grid = Owner.ImmediateHolder() as ShopGrid ?? (Owner.Components.InventoryHolder as SlotStorage)?.Holder as ShopGrid;
        if (grid is { OutingTraveller: Player traveller })
        {
            var materialOwner = material.Components.Possession?.Owner;
            return materialOwner == null || ReferenceEquals(materialOwner, traveller);
        }
        return Owner.Components.Possession?.Owner is Player owner &&
               ReferenceEquals(material.Components.Possession?.Owner, owner);
    }

    public bool TryRepairWith(IGameItem material)
    {
        if (!CanRepairWith(material)) return false;
        Owner.Runtime?.RequireMainThread();
        long valueGain = Math.Max(0, Trading.TradeValue.Of(material));
        repairs = checked(repairs + 1);
        addedValue = checked(addedValue + valueGain);
        UpgradeMaterial.Consume(material);
        ItemSound.Play(Owner, GameAudio.Ratchet);
        MarkDataChanged();
        Owner.Components.NotifyInformationChanged();
        if (IsRepaired) Repaired?.Invoke();
        return true;
    }

    ItemDropResult IMaterialUpgradeTarget.UseMaterial(IGameItem material, ItemDropPhase phase)
    {
        if (!CanRepairWith(material)) return ItemDropResult.Pass;
        if (phase == ItemDropPhase.Preview) return ItemDropResult.Accept;
        return TryRepairWith(material) ? ItemDropResult.Accept : ItemDropResult.Reject;
    }

    /// <summary>Populates the stash's initial discovery loot the first time it is opened after repair.</summary>
    public bool EnsureLooted(ShopSession shop = null)
    {
        Owner?.Runtime?.RequireMainThread();
        if (!IsRepaired || looted || populating || Owner?.Lifecycle != ItemLifecycle.Alive) return false;
        if (activeShop != null && shop != null && !ReferenceEquals(activeShop, shop)) return false;
        var resolvedShop = shop ?? activeShop;
        var staged = new List<IGameItem>();
        var unique = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        void Stage(IGameItem item)
        {
            if (item?.Lifecycle != ItemLifecycle.Alive || item.IsHeld() || item.Components.Possession != null ||
                ReferenceEquals(item, Owner) || !unique.Add(item))
                throw new ArgumentException("Stash loot must be a distinct, detached item.");
            staged.Add(item);
        }
        populating = true;
        try
        {
            using var transfer = ItemPossession.BeginTransfer();
            if (resolvedShop != null && HiddenStashPolicyDefinition.Resolve(resolvedShop) is { } policy)
                policy.PopulateFirstOpenLoot.Value(resolvedShop, factory, Stage);
            else
                populateLoot?.Invoke(resolvedShop, factory, Stage);
            foreach (var item in staged)
            {
                if (item.Lifecycle != ItemLifecycle.Alive || item.IsHeld() || item.Components.Possession != null)
                    throw new InvalidOperationException("Staged loot was transferred during creation.");
                StoreOrDestroy(item);
            }
            looted = true;
            MarkDataChanged();
            return true;
        }
        finally
        {
            populating = false;
            if (!looted)
                foreach (var item in staged)
                    if (item.Lifecycle == ItemLifecycle.Alive && (Slots.ContainsItem(item) ||
                        !item.IsHeld() && item.Components.Possession == null)) item.Destroy();
        }
    }

    private void StoreOrDestroy(IGameItem item)
    {
        if (item == null || item.Lifecycle != ItemLifecycle.Alive) return;
        for (int y = 0; y < Grid.Height; y++)
            for (int x = 0; x < Grid.Width; x++)
                if (AcceptsInput(item) && Slots.TryPutGrid(item, Grid, x, y, item.Shape.Rotation))
                    return;
        if (!Slots.ContainsItem(item)) item.Destroy();
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (!IsRepaired)
            output.Add(new ItemInfoEntry(texts.RepairTooltip.Format(texts.ScrapName.Value, repairs, Math.Max(0, requiredRepairs.Value)), null, ItemHintStyle.Caution));
    }

    public override JObject SaveData(IItemFactory operation)
    {
        var data = base.SaveData(operation);
        data["repairs"] = repairs;
        data["looted"] = looted;
        if (addedValue != 0) data["addedValue"] = addedValue;
        return data;
    }

    public override void ReadData(JObject data, int version, IItemFactory operation)
    {
        int nextRepairs = ReadNonNegativeInt(data, "repairs");
        bool nextLooted = ReadOptionalBool(data, "looted");
        long nextAddedValue = ReadNonNegativeLong(data, "addedValue");
        base.ReadData(data, version, operation);
        repairs = nextRepairs;
        looted = nextLooted;
        addedValue = nextAddedValue;
    }

    private static int ReadNonNegativeInt(JObject data, string key)
    {
        var token = data?[key];
        if (token == null || token.Type == JTokenType.Null) return 0;
        if (token.Type != JTokenType.Integer) throw new ArgumentException($"Invalid hidden stash field '{key}'.");
        long raw = (long)token;
        if (raw < 0 || raw > int.MaxValue) throw new ArgumentException($"Hidden stash field '{key}' out of range.");
        return (int)raw;
    }

    private static long ReadNonNegativeLong(JObject data, string key)
    {
        var token = data?[key];
        if (token == null || token.Type == JTokenType.Null) return 0;
        if (token.Type != JTokenType.Integer) throw new ArgumentException($"Invalid hidden stash field '{key}'.");
        long value = (long)token;
        if (value < 0) throw new ArgumentException($"Hidden stash field '{key}' cannot be negative.");
        return value;
    }

    private static bool ReadOptionalBool(JObject data, string key)
    {
        var token = data?[key];
        if (token == null || token.Type == JTokenType.Null) return false;
        if (token.Type != JTokenType.Boolean) throw new ArgumentException($"Invalid hidden stash field '{key}'.");
        return (bool)token;
    }
}
