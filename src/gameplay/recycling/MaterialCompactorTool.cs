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

    public bool TryPackUnit(MaterialCompactorKindDefinition kind, long unitValue)
    {
        if (kind == null || !kind.ToolId.Equals(toolId)) return false;
        if (!MaterialCompactorCatalog.TryPackUnitInto(Storage, Interior, factory, kind, unitValue, Owner?.Components.Possession))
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
        if (!TryPackUnit(kind, MaterialCompactorCatalog.UnitValueOf(item))) return false;
        item.Destroy();
        return true;
    }

    public bool TryMergeStack(IGameItem compactedStack)
    {
        if (!CanMergeStack(compactedStack)) return false;
        var kind = FindByCompacted(compactedStack.Definition.Id);
        var source = compactedStack.Get<CompactedMaterialStack>();
        int movedTotal = 0;
        bool ownedOnly = Owner?.Components.Possession?.Owner is Player;
        while (source.Owner?.Lifecycle == ItemLifecycle.Alive && source.UnitCount > 0 &&
               MaterialCompactorCatalog.TryFindPartialStack(Storage, Interior, kind, out var target, compactedStack, ownedOnly))
        {
            int before = source.UnitCount;
            if (!target.TryTransferFrom(source)) break;
            movedTotal += before - source.UnitCount;
        }
        bool movedContainer = false;
        if (source.Owner?.Lifecycle == ItemLifecycle.Alive && source.UnitCount > 0 && !Storage.ContainsItem(compactedStack) &&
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
        if (!target.TryGet<CompactedMaterialStack>(out var source) || source.UnitCount <= 0) return false;
        if (Storage.ContainsItem(target))
            return MaterialCompactorCatalog.TryFindPartialStack(Storage, Interior, kind, out _, target, requireOwned: true);
        return MaterialCompactorCatalog.HasRoom(Storage, Interior, kind, requireOwned: true);
    }

    private bool SharesPlayerOwner(IGameItem target) =>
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
                if (!TryPackUnit(kind, value))
                {
                    if (wasInside)
                    {
                        int ox = (priorPos.OriginIndex - Interior.Start) % Interior.Width;
                        int oy = (priorPos.OriginIndex - Interior.Start) / Interior.Width;
                        if (!Storage.TryPutGrid(target, Interior, ox, oy, priorRotation))
                            RestoreDetachedToShop(target, null);
                    }
                    return false;
                }
            }
            ItemSound.Play(Owner, GameAudio.Ratchet);
            target.Destroy();
            return true;
        }
        if (CanMergeStack(target)) return TryMergeStack(target);
        return TryUseOnRuinedTarget(target);
    }

    private bool CanUseOnRuinedTarget(IGameItem target)
    {
        if (toolId.Equals(RecyclingContent.ScrapCompactorId))
        {
            if (target.TryGet<IRuinedMachine>(out var machine))
                return machine.CanDismantleWith(toolId) && RuinedMachineCircuit.SharesOwnership(target, Owner) && !RuinedMachineCircuit.IsInside(Owner, target);
            if (!target.TryGet<ISalvageTarget>(out var salvage)) return false;
            if (salvage is RuinedAccessPanel panel)
                return panel.CanPryWith(Owner);
            if (salvage is RuinedMachinePart { Kind: RuinedPartKind.StructuralPanel } part)
                return part.CanSalvage(SalvageContent.Welder, Owner);
        }
        else if (toolId.Equals(RecyclingContent.PartsOrganizerId))
        {
            if (!target.TryGet<ISalvageTarget>(out var salvage)) return false;
            if (salvage is RuinedAntiTamper tamper)
                return tamper.CanSalvage(SalvageContent.Screwdriver, Owner);
            if (salvage is RuinedMachinePart { Kind: RuinedPartKind.Screw } part)
                return part.CanSalvage(SalvageContent.Screwdriver, Owner);
            return SharesPlayerOwner(target) && salvage.CanSalvage(SalvageContent.Screwdriver, Owner);
        }
        else if (toolId.Equals(RecyclingContent.WireSpoolerId))
        {
            if (target.TryGet<ISalvageTarget>(out var salvage) && salvage is RuinedMachinePart { Kind: RuinedPartKind.Wire } part)
                return part.CanSalvage(SalvageContent.Cutter, Owner);
        }
        return false;
    }

    private bool TryUseOnRuinedTarget(IGameItem target)
    {
        if (toolId.Equals(RecyclingContent.ScrapCompactorId))
        {
            if (target.TryGet<IRuinedMachine>(out var machine))
            {
                if (!machine.TryDismantle(Owner, out var unplaced)) return false;
                for (int i = 0; i < unplaced.Count; i++)
                    if (unplaced[i].Lifecycle == ItemLifecycle.Alive && !unplaced[i].IsHeld())
                        unplaced[i].Destroy();
                ItemSound.Play(Owner, WelderSound);
                return true;
            }
            if (!target.TryGet<ISalvageTarget>(out var salvage)) return false;
            if (salvage is RuinedAccessPanel panel)
            {
                if (!panel.TryPry(Owner)) return false;
                ItemSound.Play(Owner, GameAudio.Ratchet);
                return true;
            }
            if (salvage is RuinedMachinePart { Kind: RuinedPartKind.StructuralPanel } part)
            {
                if (!part.TryCutPlating(Owner)) return false;
                ItemSound.Play(Owner, WelderSound);
                return true;
            }
        }
        else if (toolId.Equals(RecyclingContent.PartsOrganizerId))
        {
            if (!target.TryGet<ISalvageTarget>(out var salvage)) return false;
            if (salvage is RuinedAntiTamper tamper)
            {
                if (!tamper.TryExtract(Owner)) return false;
                ItemSound.Play(Owner, GameAudio.Ratchet);
                return true;
            }
            if (salvage is RuinedMachinePart { Kind: RuinedPartKind.Screw } part)
            {
                if (!part.TryUnscrew(Owner)) return false;
                ItemSound.Play(Owner, GameAudio.Ratchet);
                return true;
            }
            if (SharesPlayerOwner(target) && salvage.CanSalvage(SalvageContent.Screwdriver, Owner))
                return salvage.TrySalvage(SalvageContent.Screwdriver, Owner);
        }
        else if (toolId.Equals(RecyclingContent.WireSpoolerId))
        {
            if (target.TryGet<ISalvageTarget>(out var salvage) && salvage is RuinedMachinePart { Kind: RuinedPartKind.Wire } part)
            {
                bool cut = singleWireMode
                    ? part.TryCutWire(Owner)
                    : RuinedMachineCircuit.TryFindHost(target, out var host, out _, out _) && host.OnWireSpoolerUsed(target, Owner);
                if (cut) ItemSound.Play(Owner, GameAudio.Ratchet);
                return cut;
            }
        }
        return false;
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        var shop = context.Host as ShopSession;
        output.Add(new ItemInfoEntry(
            Format(shop, "mech_packing_tool_tooltip_scavenge", "While carrying this, scavenging in the Dumping Grounds yields {0}% more {1}.", 10, scavengeMaterialName.Value),
            null, ItemHintStyle.Label));
        if (toolId.Equals(RecyclingContent.ScrapCompactorId))
        {
            output.Add(new ItemInfoEntry(
                Format(shop, "mech_rm_scrap_compactor_tooltip", "Also cuts the structural panels of a Ruined Machine, like a Plasma Cutter, and pries its access panels open."),
                null, ItemHintStyle.Label));
        }
        else if (toolId.Equals(RecyclingContent.PartsOrganizerId))
        {
            output.Add(new ItemInfoEntry(
                Format(shop, "mech_parts_organizer_screwdriver_tooltip", "Also works as a Screwdriver."),
                null, ItemHintStyle.Label));
        }
        else if (toolId.Equals(RecyclingContent.WireSpoolerId))
        {
            if (!singleWireMode)
            {
                output.Add(new ItemInfoEntry(
                    Format(shop, "mech_rm_wire_spooler_tooltip_all", "Also cuts the wires of a Ruined Machine: the wire it is used on and every wire connected to it, in one cut."),
                    null, ItemHintStyle.Label));
                output.Add(new ItemInfoEntry(
                    Format(shop, "mech_rm_wire_spooler_tooltip_all_hint", "Toggle to cut one wire at a time."),
                    null, ItemHintStyle.Muted));
            }
            else
            {
                output.Add(new ItemInfoEntry(
                    Format(shop, "mech_rm_wire_spooler_tooltip_single", "Also cuts the wires of a Ruined Machine, one wire at a time, like a Wire Cutter."),
                    null, ItemHintStyle.Label));
                output.Add(new ItemInfoEntry(
                    Format(shop, "mech_rm_wire_spooler_tooltip_single_hint", "Toggle to cut every connected wire in one cut."),
                    null, ItemHintStyle.Muted));
            }
        }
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

    private static string Format(ShopSession shop, string key, string fallback, params object[] args)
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
