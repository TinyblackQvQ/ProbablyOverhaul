using System;
using System.Collections.Generic;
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
using ProbablyOverhaul.Salvage;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Recycling;

/// <summary>Unpowered 3x3 material compactor tool with a 6x3 interior grid, merge logic, and ruined-machine tool behavior.</summary>
public class MaterialCompactorTool : Workstation, IMaterialCompactor, ISalvageYieldAbsorber, IItemTargetTool,
    IItemInfoProvider
{
    public const int GridWidth = 6;
    public const int GridHeight = 3;
    public static readonly ResourceId WelderSound = new(ResourceId.VanillaSource, "sound", "welder");
    public static readonly SlotGrid Interior = new(0, GridWidth, GridHeight);

    private readonly IItemFactory factory;
    private readonly ResourceId toolId;
    private readonly IReadOnlyList<MaterialCompactorKindDefinition> kinds;
    private readonly TextRef scavengeMaterialName;
    private bool singleWireMode;

    public ResourceId ToolId => toolId;
    public SlotStorage InteriorStorage => Storage;
    public SlotGrid InteriorGrid => Interior;

    public bool SingleWireMode
    {
        get => singleWireMode;
        set
        {
            if (singleWireMode == value) return;
            singleWireMode = value;
            MarkDataChanged();
        }
    }

    public event Action<IGameItem, int> Packed;

    public MaterialCompactorTool(WorkstationDefinition definition, IItemFactory factory,
        IReadOnlyList<MaterialCompactorKindDefinition> kinds, TextRef scavengeMaterialName)
        : base(definition, factory, GridWidth * GridHeight, (item, _) => AcceptsKindItem(kinds, item, requireOwned: true), null, new[] { Interior }, false)
    {
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
        this.kinds = kinds ?? throw new ArgumentNullException(nameof(kinds));
        this.scavengeMaterialName = scavengeMaterialName ?? throw new ArgumentNullException(nameof(scavengeMaterialName));
        toolId = definition.Id;
    }

    protected override bool AcceptsStoredItem(IGameItem item, int index) =>
        Interior.ContainsIndex(index) && AcceptsKindItem(kinds, item, requireOwned: false);

    private static bool AcceptsKindItem(IReadOnlyList<MaterialCompactorKindDefinition> kinds, IGameItem item, bool requireOwned)
    {
        if (item == null) return false;
        if (requireOwned && item.Components.Possession?.Owner is not Player) return false;
        var id = item.Definition.Id;
        for (int i = 0; i < kinds.Count; i++)
            if (kinds[i].CompactedId.Equals(id) || kinds[i].MaterialId.Equals(id))
                return true;
        return false;
    }

    private MaterialCompactorKindDefinition FindByMaterial(ResourceId id)
    {
        for (int i = 0; i < kinds.Count; i++)
            if (kinds[i].MaterialId.Equals(id)) return kinds[i];
        return null;
    }

    private MaterialCompactorKindDefinition FindByCompacted(ResourceId id)
    {
        for (int i = 0; i < kinds.Count; i++)
            if (kinds[i].CompactedId.Equals(id)) return kinds[i];
        return null;
    }

    public bool TryPackUnit(MaterialCompactorKindDefinition kind, long unitValue) => TryPackUnit(kind, unitValue, null);

    private bool TryPackUnit(MaterialCompactorKindDefinition kind, long unitValue, IGameItem loose)
    {
        if (kind == null || !kind.ToolId.Equals(toolId)) return false;
        if (!MaterialCompactorCatalog.TryPackUnitInto(Storage, Interior, factory, kind, unitValue, Owner?.Components.Possession, null, loose))
            return false;
        MarkDataChanged();
        Packed?.Invoke(Owner, 1);
        return true;
    }

    public bool TryAbsorbYield(IGameItem item)
    {
        if (Owner?.Lifecycle != ItemLifecycle.Alive || item == null || item.Lifecycle != ItemLifecycle.Alive) return false;
        var kind = FindByMaterial(item.Definition.Id);
        if (kind == null || !MaterialCompactorCatalog.IsPackable(kind, item, requireOwned: false)) return false;
        return TryPackUnit(kind, MaterialCompactorCatalog.UnitValueOf(item), item);
    }

    public bool TryMergeStack(IGameItem compactedStack)
    {
        if (!CanMergeStack(compactedStack)) return false;
        var kind = FindByCompacted(compactedStack.Definition.Id);
        var source = compactedStack.Get<IWritableMaterialStack>();
        int movedTotal = 0;
        bool ownedOnly = Owner?.Components.Possession?.Owner is Player;
        while (compactedStack.Lifecycle == ItemLifecycle.Alive && source.UnitCount > 0 &&
               MaterialCompactorCatalog.TryFindWritableStack(Storage, Interior, kind, out var target, compactedStack, ownedOnly))
        {
            int before = source.UnitCount;
            if (!MaterialCompactorCatalog.TryTransferUnits(source, target)) break;
            movedTotal += before - source.UnitCount;
        }
        bool movedContainer = false;
        if (compactedStack.Lifecycle == ItemLifecycle.Alive && source.UnitCount > 0 && !Storage.ContainsItem(compactedStack) &&
            MaterialCompactorCatalog.HasFreeBlock(Storage, Interior, MaterialCompactorKindDefinition.CompactedSide, MaterialCompactorKindDefinition.CompactedSide))
        {
            var prevShop = compactedStack.ImmediateHolder() as ShopGrid;
            var prevStorage = compactedStack.Components.InventoryHolder as SlotStorage;
            SlotPlacement prevPos = default;
            bool hadStoragePos = prevStorage != null && prevStorage.TryGetPlacement(compactedStack, out prevPos);
            int prevRot = compactedStack.Shape.Rotation;
            using var transfer = ItemPossession.BeginTransfer();
            for (int y = 0; y < Interior.Height && !movedContainer; y++)
                for (int x = 0; x < Interior.Width && !movedContainer; x++)
                    if (Storage.CanPutGrid(compactedStack, Interior, x, y, 0) && MaterialCompactorCatalog.TryDetachFromHolder(compactedStack))
                    {
                        movedContainer = Storage.TryPutGrid(compactedStack, Interior, x, y, 0);
                        if (!movedContainer)
                        {
                            RestoreDetachedItem(compactedStack, prevStorage, hadStoragePos, prevPos, prevRot, prevShop);
                            break;
                        }
                    }
        }
        if (movedTotal > 0 || movedContainer)
        {
            ItemSound.Play(Owner, GameAudio.Ratchet);
            MarkDataChanged();
            if (movedTotal > 0) Packed?.Invoke(Owner, movedTotal);
            return true;
        }
        return false;
    }

    private bool CanCompactLoose(IGameItem target)
    {
        var kind = FindByMaterial(target.Definition.Id);
        if (kind == null || !MaterialCompactorCatalog.IsPackable(kind, target)) return false;
        if (!SharesPlayerOwner(target)) return false;
        return MaterialCompactorCatalog.HasRoom(Storage, Interior, kind, Storage.ContainsItem(target) ? target : null, requireOwned: true);
    }

    private bool CanMergeStack(IGameItem target)
    {
        var kind = FindByCompacted(target.Definition.Id);
        if (kind == null || !SharesPlayerOwner(target)) return false;
        if (!target.TryGet<IWritableMaterialStack>(out var source) || source.UnitCount <= 0) return false;
        if (Storage.ContainsItem(target))
            return MaterialCompactorCatalog.TryFindWritableStack(Storage, Interior, kind, out _, target, requireOwned: true);
        return MaterialCompactorCatalog.HasRoom(Storage, Interior, kind, requireOwned: true);
    }

    protected bool SharesPlayerOwner(IGameItem target) =>
        Owner?.Components.Possession?.Owner is Player owner &&
        ReferenceEquals(target?.Components.Possession?.Owner, owner);

    private void RestoreDetachedItem(IGameItem item, SlotStorage prevStorage, bool hadStoragePos, SlotPlacement prevPos, int prevRot, ShopGrid prevShop)
    {
        if (item == null || item.Lifecycle != ItemLifecycle.Alive || item.IsHeld()) return;
        if (prevStorage != null && hadStoragePos)
        {
            if (ReferenceEquals(prevStorage, Storage))
            {
                int ox = (prevPos.OriginIndex - Interior.Start) % Interior.Width;
                int oy = (prevPos.OriginIndex - Interior.Start) / Interior.Width;
                if (Storage.TryPutGrid(item, Interior, ox, oy, prevRot)) return;
            }
            else if (prevStorage.TryPutSingle(item, prevPos.OriginIndex))
            {
                return;
            }
        }
        RestoreDetachedToShop(item, prevShop);
    }

    private void RestoreDetachedToShop(IGameItem item, ShopGrid preferredShop)
    {
        if (item == null || item.Lifecycle != ItemLifecycle.Alive || item.IsHeld()) return;
        var shopGrid = preferredShop ?? Owner?.ImmediateHolder() as ShopGrid ?? SalvageContent.ShopHolder(Owner);
        var session = shopGrid?.Session ?? (Owner?.Components.Possession?.Owner as Player)?.Inventory?.Session;
        if (MaterialCompactorCatalog.TryDeliverToShop(shopGrid, session, item)) return;
        Owner?.FindHolder<IItemOverflowDestination>()?.TryPlaceOverflow(item);
    }

    public bool CanUseOn(IGameItem target)
    {
        if (Owner?.Lifecycle != ItemLifecycle.Alive || target == null || target.Lifecycle != ItemLifecycle.Alive) return false;
        if (ReferenceEquals(target, Owner)) return false;
        if (CanCompactLoose(target) || CanMergeStack(target)) return true;
        return CanUseOnRuinedTarget(target);
    }

    public bool TryUseOn(IGameItem target)
    {
        if (!CanUseOn(target)) return false;
        if (CanCompactLoose(target))
        {
            var kind = FindByMaterial(target.Definition.Id);
            long value = MaterialCompactorCatalog.UnitValueOf(target);
            bool wasInside = Storage.TryGetPlacement(target, out var priorPos);
            int priorRotation = target.Shape.Rotation;
            using (ItemPossession.BeginTransfer())
            {
                if (wasInside && !MaterialCompactorCatalog.TryDetachFromHolder(target)) return false;
                try
                {
                    if (!TryPackUnit(kind, value, target)) return false;
                }
                finally
                {
                    if (wasInside && target.Lifecycle == ItemLifecycle.Alive && !target.IsHeld())
                    {
                        int ox = (priorPos.OriginIndex - Interior.Start) % Interior.Width;
                        int oy = (priorPos.OriginIndex - Interior.Start) / Interior.Width;
                        if (!Storage.TryPutGrid(target, Interior, ox, oy, priorRotation))
                            RestoreDetachedToShop(target, null);
                    }
                }
            }
            ItemSound.Play(Owner, GameAudio.Ratchet);
            return true;
        }
        if (CanMergeStack(target)) return TryMergeStack(target);
        return TryUseOnRuinedTarget(target);
    }

    protected virtual bool CanUseOnRuinedTarget(IGameItem target) => false;
    protected virtual bool TryUseOnRuinedTarget(IGameItem target) => false;
    protected virtual void WriteToolInfo(ShopSession shop, IItemInfoWriter output) { }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        var shop = context.Host as ShopSession;
        output.Add(new ItemInfoEntry(
            Format(shop, "mech_packing_tool_tooltip_scavenge", "While carrying this, scavenging in the Dumping Grounds yields {0}% more {1}.", 10, scavengeMaterialName.Value),
            null, ItemHintStyle.Label));
        WriteToolInfo(shop, output);
    }

    public override JObject SaveData(IItemFactory operation)
    {
        var data = base.SaveData(operation);
        if (singleWireMode) data["singleWire"] = true;
        return data;
    }

    public override void ReadData(JObject data, int version, IItemFactory operation)
    {
        var token = data?["singleWire"];
        if (token != null && token.Type != JTokenType.Boolean)
            throw new ArgumentException("Invalid wire spooler mode flag.");
        bool nextSingle = token != null && token.Value<bool>();
        base.ReadData(data, version, operation);
        singleWireMode = nextSingle;
    }

    protected static string Format(ShopSession shop, string key, string fallback, params object[] args)
    {
        string raw = shop?.Text("Mechanic", key);
        string template = string.IsNullOrEmpty(raw) || string.Equals(raw, key, StringComparison.Ordinal) ? fallback : raw;
        return args.Length == 0 ? template : string.Format(CultureInfo.CurrentCulture, template, args);
    }
}

/// <summary>Attached only to wire_spooler so activating it toggles single-wire vs connected-run cutting.</summary>
public sealed class WireSpoolerModeToggle : ItemComponent, IPlayerItemUse
{
    private readonly MaterialCompactorTool tool;
    public WireSpoolerModeToggle(MaterialCompactorTool tool) => this.tool = tool ?? throw new ArgumentNullException(nameof(tool));

    public DialogueText ActionName => new("Mechanic",
        tool.SingleWireMode ? "mech_rm_wire_spooler_tooltip_single_hint" : "mech_rm_wire_spooler_tooltip_all_hint");

    public bool CanUse(Player player) =>
        player != null && Owner?.Lifecycle == ItemLifecycle.Alive &&
        ReferenceEquals(Owner.Components.Possession?.Owner, player);

    public bool TryUse(Player player)
    {
        if (!CanUse(player)) return false;
        tool.SingleWireMode = !tool.SingleWireMode;
        ItemSound.Play(Owner, GameAudio.Ratchet);
        return true;
    }
}
