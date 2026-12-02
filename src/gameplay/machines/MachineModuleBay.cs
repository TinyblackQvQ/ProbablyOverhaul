using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Machines;

public interface IExpandableModuleBay : IItemComponent
{
    int ExpansionLevel { get; }
    bool TryExpand();
}

internal sealed class ModuleBayKit : ItemComponent, IItemTargetTool
{
    public bool CanUseOn(IGameItem target) => Owner?.Components.Possession != null &&
        ReferenceEquals(Owner.Components.Possession, target?.Components.Possession) &&
        target.TryGet<IExpandableModuleBay>(out var bay) && bay.ExpansionLevel < 2;
    public bool TryUseOn(IGameItem target)
    {
        if (!CanUseOn(target) || !target.Get<IExpandableModuleBay>().TryExpand()) return false;
        UpgradeMaterial.Consume(Owner);
        ItemSound.Play(target,GameAudio.Ratchet);
        return true;
    }
}

internal sealed class AdvancedModuleExtractor : ItemComponent, IItemTargetTool
{
    public bool CanUseOn(IGameItem target) => Owner?.Components.Possession is { } player &&
        target?.Components.Possession == player && target.TryGet<IModuleFastening>(out var module) && module.Stuck;
    public bool TryUseOn(IGameItem target)
    {
        if (!CanUseOn(target)) return false;
        target.Get<IModuleFastening>().Stuck = false;
        return true;
    }
}

internal sealed class MachineModuleBay : IExpandableModuleBay
{
    private const string Initial = "10000010001000001110000010001000001";
    private const string Expanded = "10000010000000000000000000001000001";
    private readonly ItemMachine machine;
    private readonly SlotGrid region;
    internal MachineModuleBay(ItemMachine machine, SlotGrid region) { this.machine = machine; this.region = region; }
    public int ExpansionLevel { get; private set; }
    internal bool Contains(int slot) => region.ContainsIndex(slot);
    internal bool Usable(int slot, int level)
    {
        if (!region.ContainsIndex(slot) || level == 2) return true;
        return (level == 0 ? Initial : Expanded)[slot - region.Start] == '0';
    }
    public bool TryExpand()
    {
        if (machine.Owner?.Lifecycle != ItemLifecycle.Alive || ExpansionLevel >= 2) return false;
        machine.Owner.Runtime?.RequireMainThread();
        ExpansionLevel++;
        ((IItemValueOverride)machine.Owner).CustomUnitValue = (long)Math.Min(long.MaxValue, (decimal)machine.Owner.BaseUnitValue + 100);
        machine.RefreshLayout();
        return true;
    }
    internal void Save(JObject state) => state["bayLevel"] = ExpansionLevel;
    internal static int Read(JObject state)
    {
        if (state?["bayLevel"]?.Type != JTokenType.Integer || (int)state["bayLevel"] is < 0 or > 2)
            throw new ArgumentException("Invalid module bay expansion.");
        return (int)state["bayLevel"];
    }
    internal void Restore(int level) => ExpansionLevel = level;
}
