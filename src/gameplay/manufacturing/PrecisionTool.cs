using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Firearm precision tool providing a modifiable passive refurbish bonus and lossless firearm disassembly on use.</summary>
public class PrecisionTool : ItemComponent, IFirearmRefurbishBonus, IItemDropSource
{
    public IModifiableProperty<int> BonusPercent { get; }
    public virtual int RefurbishBonusPercent => Math.Max(0, BonusPercent.Value);

    public PrecisionTool(int baseBonusPercent)
    {
        if (baseBonusPercent < 0) throw new ArgumentOutOfRangeException(nameof(baseBonusPercent));
        BonusPercent = new ModifiableProperty<int>(baseBonusPercent, static (a, b) => checked(a + b));
    }

    public bool CanUseOn(IGameItem target) =>
        Owner != null && Owner.Lifecycle == ItemLifecycle.Alive &&
        target != null && target.TryGet<IDisassemblableFirearm>(out var firearm) &&
        firearm.CanDisassemble(Owner, lossless: true);

    public bool TryUseOn(IGameItem target) =>
        Owner != null && Owner.Lifecycle == ItemLifecycle.Alive &&
        target != null && target.TryGet<IDisassemblableFirearm>(out var firearm) &&
        firearm.TryDisassemble(Owner, lossless: true);

    public bool UseOnDrop(IGameItem target, ItemDropPhase phase) =>
        phase == ItemDropPhase.Preview ? CanUseOn(target) : TryUseOn(target);
}
