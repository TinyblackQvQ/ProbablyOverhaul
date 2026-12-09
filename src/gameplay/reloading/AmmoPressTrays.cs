using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace ProbablyOverhaul.Reloading;

public static class AmmoPressSlots
{
    public const int Battery = 0;
    public static readonly SlotGrid Projectile = new(1, 4, 4);
    public static readonly SlotGrid Powder = new(17, 4, 4);
    public static readonly SlotGrid Casing = new(33, 6, 4);
    public static readonly SlotGrid Primer = new(57, 6, 4);
    public static readonly SlotGrid Output = new(81, 6, 4);
    public static readonly SlotGrid CleanInput = new(105, 4, 4);
    public static readonly SlotGrid CleanOutput = new(121, 8, 3);
    public const int TotalSlots = 145;
}

/// <summary>Eight-region workstation tray backing an Ammo Reloading Press.</summary>
public class AmmoPressTrays : Workstation
{
    private static readonly SlotGrid[] Grids =
    {
        AmmoPressSlots.Projectile,
        AmmoPressSlots.Powder,
        AmmoPressSlots.Casing,
        AmmoPressSlots.Primer,
        AmmoPressSlots.Output,
        AmmoPressSlots.CleanInput,
        AmmoPressSlots.CleanOutput
    };

    public AmmoPressTrays(MachineDefinition definition, IItemFactory factory)
        : base(definition, factory, AmmoPressSlots.TotalSlots, Accepts, null, Grids, true)
    {
        PreferredOutput = AmmoPressSlots.Output;
    }

    protected override bool IsBatterySocket(int index) => index == AmmoPressSlots.Battery;

    protected override int InputPriority(IGameItem item, int slot) =>
        AmmoPressSlots.Output.ContainsIndex(slot) || AmmoPressSlots.CleanOutput.ContainsIndex(slot) ? 0 : 1;

    protected override bool AcceptsStoredItem(IGameItem item, int index) =>
        AmmoPressSlots.Output.ContainsIndex(index) || AmmoPressSlots.CleanOutput.ContainsIndex(index) || base.AcceptsStoredItem(item, index);

    private static bool Accepts(IGameItem item, int index)
    {
        if (index == AmmoPressSlots.Battery) return item.TryGet<IItemPower>(out _);
        if (AmmoPressSlots.Output.ContainsIndex(index) || AmmoPressSlots.CleanOutput.ContainsIndex(index)) return false;
        if (!item.TryGet<IReloadComponent>(out var component)) return false;
        if (AmmoPressSlots.Projectile.ContainsIndex(index)) return component.Kind == ReloadComponentKind.Projectile;
        if (AmmoPressSlots.Powder.ContainsIndex(index)) return component.Kind == ReloadComponentKind.Powder;
        if (AmmoPressSlots.Casing.ContainsIndex(index)) return component.Kind == ReloadComponentKind.Casing;
        if (AmmoPressSlots.Primer.ContainsIndex(index)) return component.Kind == ReloadComponentKind.Primer;
        if (AmmoPressSlots.CleanInput.ContainsIndex(index)) return component.Kind == ReloadComponentKind.UsedCasing;
        return false;
    }
}
