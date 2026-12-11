using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity.Visuals;

namespace ProbablyOverhaul.Salvage;

/// <summary>Base runtime component for built-in fixed parts installed on a Ruined Machine grid.</summary>
public class RuinedMachinePart : ItemComponent, IPuzzleGridComponent, IItemSpriteVariant, IRenderState, IItemInfoProvider, ISalvageTarget, IItemStateComponent
{
    public const string DefaultStateKey = "ps::component/ruined_part";

    protected readonly IItemFactory Factory;
    private readonly ShopSpriteReference activeSprite;
    private readonly ShopSpriteReference removedSprite;
    private bool removed;
    private int wireLinks;

    public RuinedPartKind Kind { get; }
    public bool IsRemoved => removed;
    public int WireLinks => wireLinks;
    public event Action Changed;

    public virtual string StateKey => DefaultStateKey;
    public virtual int SchemaVersion => 1;

    public RuinedMachinePart(RuinedPartKind kind, IItemFactory factory, string activeSpriteName, string removedSpriteName = null)
    {
        Kind = kind;
        Factory = factory ?? throw new ArgumentNullException(nameof(factory));
        activeSprite = new ShopSpriteReference(RuinedMachineLocks.ComponentAtlas, activeSpriteName);
        removedSprite = string.IsNullOrEmpty(removedSpriteName)
            ? activeSprite
            : new ShopSpriteReference(RuinedMachineLocks.ComponentAtlas, removedSpriteName);
    }

    public virtual ShopSpriteReference Art
    {
        get
        {
            if (Kind == RuinedPartKind.Wire)
                return new ShopSpriteReference(RuinedMachineLocks.ComponentAtlas, RuinedMachineCircuit.SelectWireSprite(wireLinks));
            return removed ? removedSprite : activeSprite;
        }
    }

    public void LatchWireLinks(int mask)
    {
        int updated = wireLinks | mask;
        if (updated == wireLinks) return;
        wireLinks = updated;
        NotifyVisualAndDataChanged();
    }

    public void MarkRemoved()
    {
        if (removed) return;
        removed = true;
        NotifyVisualAndDataChanged();
    }

    protected void NotifyVisualAndDataChanged()
    {
        MarkDataChanged();
        Changed?.Invoke();
    }

    public virtual bool CanSalvage(ResourceId tool, IGameItem source)
    {
        if (removed || Owner == null || Owner.Lifecycle != ItemLifecycle.Alive) return false;
        if (!RuinedMachineCircuit.SharesOwnership(Owner, source)) return false;
        if (!RuinedMachineCircuit.TryFindHost(Owner, out _, out _, out _)) return false;
        return Kind switch
        {
            RuinedPartKind.Screw => tool.Equals(SalvageContent.Screwdriver),
            RuinedPartKind.Wire => tool.Equals(SalvageContent.Cutter),
            RuinedPartKind.StructuralPanel => tool.Equals(SalvageContent.Welder),
            _ => false
        };
    }

    public virtual bool TrySalvage(ResourceId tool, IGameItem source)
    {
        if (!CanSalvage(tool, source)) return false;
        return Kind switch
        {
            RuinedPartKind.Screw => TryUnscrew(source),
            RuinedPartKind.Wire => TryCutWire(source),
            RuinedPartKind.StructuralPanel => TryCutPlating(source),
            _ => false
        };
    }

    /// <summary>Removes an installed screw (shared entry point for screwdriver and parts organizer).</summary>
    public bool TryUnscrew(IGameItem sourceTool)
    {
        if (Kind != RuinedPartKind.Screw || removed || !RuinedMachineCircuit.TryFindHost(Owner, out var machine, out var grid, out _))
            return false;
        if (sourceTool != null && !RuinedMachineCircuit.SharesOwnership(Owner, sourceTool))
            return false;
        machine.MarkTampered();
        if (RuinedMachineCircuit.TryTamper(machine, machine.Trays.Slots, grid, Owner))
        {
            RuinedMachineCircuit.RefreshHazards(machine.Trays.Slots, grid);
            return true;
        }
        MarkRemoved();
        RuinedMachineCircuit.RefreshHazards(machine.Trays.Slots, grid);
        if (GameplayRandom.Current.Next(100) < RuinedMachineLayoutParams.ScrewMetalScrewChance)
            DeliverYield(machine, sourceTool, Factory, StockItem.Item("nuts_metal"));
        return true;
    }

    /// <summary>Cuts a single wire segment; isolating cuts disarm the hazard before detonation is re-checked.</summary>
    public bool TryCutWire(IGameItem sourceTool)
    {
        if (Kind != RuinedPartKind.Wire || removed || !RuinedMachineCircuit.TryFindHost(Owner, out var machine, out var grid, out _))
            return false;
        if (sourceTool != null && !RuinedMachineCircuit.SharesOwnership(Owner, sourceTool))
            return false;
        var storage = machine.Trays.Slots;
        machine.MarkTampered();
        var triggered = RuinedMachineCircuit.GetTriggeredAntiTampers(storage, grid, Owner);
        Owner.Destroy();
        bool fired = RuinedMachineCircuit.FireAntiTampers(machine, storage, grid, triggered);
        RuinedMachineCircuit.RefreshHazards(storage, grid);
        for (int i = 0; !fired && i < triggered.Count; i++)
            if (triggered[i].Lifecycle != ItemLifecycle.Alive || !storage.ContainsItem(triggered[i]))
                fired = true;
        if (!fired && GameplayRandom.Current.Next(100) < RuinedMachineLayoutParams.WireSalvageChance)
            DeliverYield(machine, sourceTool, Factory, StockItem.Item("wire"));
        return true;
    }

    /// <summary>Cuts welded structural plating and awards one scrap metal (shared entry point for welder and scrap compactor).</summary>
    public bool TryCutPlating(IGameItem sourceTool)
    {
        if (Kind != RuinedPartKind.StructuralPanel || removed || !RuinedMachineCircuit.TryFindHost(Owner, out var machine, out var grid, out _))
            return false;
        if (sourceTool != null && !RuinedMachineCircuit.SharesOwnership(Owner, sourceTool))
            return false;
        var storage = machine.Trays.Slots;
        machine.MarkTampered();
        if (RuinedMachineCircuit.TryTamper(machine, storage, grid, Owner))
        {
            RuinedMachineCircuit.RefreshHazards(storage, grid);
            return true;
        }
        Owner.Destroy();
        RuinedMachineCircuit.RefreshHazards(storage, grid);
        DeliverYield(machine, sourceTool, Factory, StockItem.Item("scrap_metal"));
        return true;
    }

    public static void DeliverYield(RuinedMachineState machine, IGameItem sourceTool, IItemFactory factory, ResourceId itemId)
    {
        var yielded = factory.Create(itemId);
        if (machine?.Owner != null) ItemPossession.Transfer(yielded, machine.Owner.Components.Possession);
        if (sourceTool != null && sourceTool.TryGet<ISalvageYieldAbsorber>(out var absorber) && absorber.TryAbsorbYield(yielded))
            return;
        var grid = SalvageContent.ShopHolder(machine?.Owner) ?? SalvageContent.ShopHolder(sourceTool);
        if (grid != null)
        {
            if (grid.Session != null) grid.Session.RestoreItems(new[] { yielded });
            else grid.RestoreDetached(yielded);
            return;
        }
        var overflow = machine?.Owner?.FindHolder<IItemOverflowDestination>() ?? sourceTool?.FindHolder<IItemOverflowDestination>();
        if (overflow?.TryPlaceOverflow(yielded) == true)
            return;
        yielded.Destroy();
    }

    public static string FormatMechanic(ShopSession shop, string key, string fallback, params object[] args)
    {
        string value = shop?.Text("Mechanic", key);
        string template = string.IsNullOrEmpty(value) || string.Equals(value, key, StringComparison.Ordinal) ? fallback : value;
        return args.Length == 0 ? template : string.Format(System.Globalization.CultureInfo.CurrentCulture, template, args);
    }

    public virtual void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (removed) return;
        var shop = context.Host as ShopSession;
        var (key, fallback) = Kind switch
        {
            RuinedPartKind.Screw => ("mech_rm_screw_info", "Pins every touching item in place: nothing next to it can be moved or activated."),
            RuinedPartKind.Wire => ("mech_rm_wire_info", "Carries power along its run to everything it touches."),
            RuinedPartKind.StructuralPanel => ("mech_rm_plating_info", "Welded plating."),
            RuinedPartKind.ReinforcedPanel => ("mech_rm_filler_info", "Reinforced filler. Cannot be removed."),
            RuinedPartKind.Clamp => ("mech_rm_clamp_electromagnetic", "Electromagnetic: grips while it receives power. Cut its power to release it."),
            RuinedPartKind.ReverseClamp => ("mech_rm_clamp_spring", "Spring loaded: grips until power forces it open. Feed it power to release it."),
            _ => (null, null)
        };
        if (key != null)
            output.Add(new ItemInfoEntry(FormatMechanic(shop, key, fallback)));
        if (Kind is RuinedPartKind.Clamp or RuinedPartKind.ReverseClamp &&
            RuinedMachineCircuit.TryFindHost(Owner, out var machine, out var grid, out _))
        {
            bool engaged = RuinedMachineCircuit.IsClampEngaged(machine.Trays.Slots, grid, Owner);
            output.Add(new ItemInfoEntry(FormatMechanic(shop,
                engaged ? "mech_rm_clamp_engaged" : "mech_rm_clamp_released",
                engaged ? "ENGAGED. Items touching it cannot be moved." : "RELEASED. Items touching it can move freely.")));
        }
    }

    public virtual JObject SaveData()
    {
        var data = new JObject();
        if (removed) data["removed"] = true;
        if (wireLinks != 0) data["links"] = wireLinks;
        return data;
    }

    public virtual void ReadData(JObject data, int version)
    {
        if (version != 1) throw new ArgumentException("Unsupported ruined part schema version.");
        removed = data?.Value<bool>("removed") == true;
        wireLinks = data?.Value<int>("links") ?? 0;
        NotifyVisualAndDataChanged();
    }
}
