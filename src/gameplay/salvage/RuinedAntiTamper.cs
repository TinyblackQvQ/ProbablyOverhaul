using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Salvage;

/// <summary>Externally powered anti-tamper guard that destroys its connected circuit if disturbed while armed.</summary>
public class RuinedAntiTamper : RuinedMachinePart, IPuzzleHazard
{
    public const string HazardStateKey = "ps::component/ruined_anti_tamper";
    private static readonly ShopSpriteReference ArmedArt = new(RuinedMachineLocks.ComponentAtlas, "rm_anti_tamper_armed");
    private static readonly ShopSpriteReference DisarmedArt = new(RuinedMachineLocks.ComponentAtlas, "rm_anti_tamper_disarmed");
    private bool disarmed;
    private bool? lastArmed;

    public bool IsDisarmed => disarmed;
    public override string StateKey => HazardStateKey;

    public RuinedAntiTamper(IItemFactory factory)
        : base(RuinedPartKind.AntiTamper, factory, "rm_anti_tamper_disarmed") { }

    public override ShopSpriteReference Art
    {
        get
        {
            bool armed = IsArmed();
            lastArmed = armed;
            return armed ? ArmedArt : DisarmedArt;
        }
    }

    public void RefreshVisual()
    {
        bool armed = IsArmed();
        if (lastArmed == armed) return;
        lastArmed = armed;
        NotifyVisualAndDataChanged();
    }

    public bool IsArmed()
    {
        if (disarmed || IsRemoved || Owner == null || Owner.Lifecycle != ItemLifecycle.Alive) return false;
        return RuinedMachineCircuit.TryFindHost(Owner, out var machine, out var grid, out _) &&
               RuinedMachineCircuit.IsReceivingPower(machine.Trays.Slots, grid, Owner);
    }

    public void Disarm()
    {
        if (disarmed) return;
        disarmed = true;
        NotifyVisualAndDataChanged();
    }

    public override bool CanSalvage(ResourceId tool, IGameItem source) =>
        !IsRemoved && Owner?.Lifecycle == ItemLifecycle.Alive &&
        tool.Equals(SalvageContent.Screwdriver) &&
        RuinedMachineCircuit.SharesOwnership(Owner, source) &&
        RuinedMachineCircuit.TryFindHost(Owner, out _, out _, out _);

    public override bool TrySalvage(ResourceId tool, IGameItem source) =>
        CanSalvage(tool, source) && TryExtract(source);

    /// <summary>Extracts the device with a screwdriver or parts organizer; detonates if armed or connected to another armed guard.</summary>
    public bool TryExtract(IGameItem sourceTool)
    {
        if (IsRemoved || !RuinedMachineCircuit.TryFindHost(Owner, out var machine, out var grid, out _))
            return false;
        if (sourceTool != null && !RuinedMachineCircuit.SharesOwnership(Owner, sourceTool))
            return false;
        var storage = machine.Trays.Slots;
        machine.MarkTampered();
        var triggered = RuinedMachineCircuit.GetTriggeredAntiTampers(storage, grid, Owner);
        if (RuinedMachineCircuit.IsAntiTamperArmed(storage, grid, Owner) && !triggered.Contains(Owner))
            triggered.Add(Owner);
        if (RuinedMachineCircuit.FireAntiTampers(machine, storage, grid, triggered))
        {
            RuinedMachineCircuit.RefreshHazards(storage, grid);
            return true;
        }
        if (Owner.Lifecycle != ItemLifecycle.Alive) return true;
        Owner.Destroy();
        RuinedMachineCircuit.RefreshHazards(storage, grid);
        DeliverYield(machine, sourceTool, Factory, StockItem.Item("common_electronic"));
        return true;
    }

    public override void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        var shop = context.Host as ShopSession;
        output.Add(new ItemInfoEntry(FormatMechanic(shop, "mech_rm_anti_tamper_external", "Externally powered: runs off a connected battery.")));
        if (disarmed)
        {
            output.Add(new ItemInfoEntry(FormatMechanic(shop, "mech_rm_anti_tamper_disarmed", "DISARMED. Completely safe.")));
            return;
        }
        bool hasHost = RuinedMachineCircuit.TryFindHost(Owner, out var machine, out var grid, out _);
        int sources = hasHost ? RuinedMachineCircuit.CountPowerSources(machine.Trays.Slots, grid, Owner) : 0;
        output.Add(new ItemInfoEntry(FormatMechanic(shop,
            sources > 0 ? "mech_rm_anti_tamper_armed" : "mech_rm_anti_tamper_offline",
            sources > 0 ? "ARMED. Touching anything on its circuit destroys the whole circuit." : "OFFLINE. No connected power, but restoring power rearms it.")));
        if (sources >= 2)
            output.Add(new ItemInfoEntry(FormatMechanic(shop, "mech_rm_anti_tamper_double_feed",
                "Fed by {0} cells: pulling one leaves it live. Only a cut that isolates it is safe.", sources)));
    }

    public override JObject SaveData()
    {
        var data = base.SaveData();
        if (disarmed) data["disarmed"] = true;
        return data;
    }

    public override void ReadData(JObject data, int version)
    {
        base.ReadData(data, version);
        disarmed = data?.Value<bool>("disarmed") == true;
        NotifyVisualAndDataChanged();
    }
}
