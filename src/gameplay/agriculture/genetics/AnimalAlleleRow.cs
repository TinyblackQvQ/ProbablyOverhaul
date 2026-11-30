using System;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Agriculture;

/// <summary>An animal stat row whose two inherited values can be revealed by a player's gene scanner.</summary>
public sealed class AnimalAlleleRow : IItemInfoPresentation
{
    private readonly float a, b, baseline;
    private readonly bool higherIsBetter;

    public AnimalAlleleRow(AnimalTrait trait, bool higherIsBetter)
    {
        if (trait == null) throw new ArgumentNullException(nameof(trait));
        a = trait.A;
        b = trait.B;
        baseline = trait.BaseValue;
        this.higherIsBetter = higherIsBetter;
    }

    internal bool Matches(AnimalTrait trait) => a == trait.A && b == trait.B && baseline == trait.BaseValue;

    public ItemInfoEntry Display(ItemInfoEntry row, bool scan)
    {
        if (!scan) return new ItemInfoEntry(row.Text, row.Title);
        string Allele(float value)
        {
            string color = value > baseline * 1.05f ? (higherIsBetter ? "#7DD87D" : "#E87070") :
                value < baseline * .95f ? (higherIsBetter ? "#E87070" : "#7DD87D") : "#9EE8E8";
            return $"<color={color}>{Math.Round(value, 2):0.##}</color>";
        }
        return new ItemInfoEntry($"{row.Text} ({Allele(a)} / {Allele(b)})", row.Title);
    }
}
