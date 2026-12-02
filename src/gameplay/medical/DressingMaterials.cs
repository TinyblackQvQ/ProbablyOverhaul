using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Medical;

/// <summary>Medical material declared on an item definition. Providers may supply their own eligibility rule.</summary>
public interface IDressingMaterial : IItemComponent
{
    int Healing { get; }
    bool IsUsable(IGameItem item);
}

public sealed class DressingMaterial : IDressingMaterial, ISharableComponent
{
    public int Healing { get; }
    private readonly Func<IGameItem, bool> eligible;
    public DressingMaterial(int healing, Func<IGameItem, bool> eligible = null)
    {
        if (healing < 0) throw new ArgumentOutOfRangeException(nameof(healing));
        Healing = healing;
        this.eligible = eligible;
    }
    public bool IsUsable(IGameItem item) => eligible?.Invoke(item) ?? true;
}

internal static class DressingMaterials
{
    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Categories, w => w.RegisterCategory("wound_dressing").ShowInTooltip = false);
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            Define("bandage_item", "Bandage", "bandage_small", 8, 0);
            Define("hemostatic_bandage_item", "Hemostatic Bandage", "hemostatic_bandage_small", 16, 1);
            Define("topical_bandage_item", "Topical Bandage", "topical_bandage_small", 16, 1);
            void Define(string id, string name, string sprite, int price, int healing)
            {
                var item = StockItem.Define(w, id, name, price, "Items/items_medical", sprite, 1, 2, null, "medical", "wound_dressing");
                w.SetSharedComponent<IDressingMaterial>(item, new DressingMaterial(healing));
            }
        });
    }
}
