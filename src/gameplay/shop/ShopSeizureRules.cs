using ProbablyOverhaul.Components;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

public enum SeizureDisposition { Protected, SearchContents, Take }

/// <summary>Shop policy for burglary and repossession. A protected branch is never searched.
/// The shop enforces physical access before consulting this policy.</summary>
public interface IShopSeizureRules : IComponent
{
    SeizureDisposition Classify(IGameItem item);
}

/// <summary>Whether burglary and repossession must skip the contents of this container.</summary>
public interface ISeizureProtectedStorage : IItemComponent { bool ProtectsContents { get; } }

internal sealed class StockSeizureRules : IShopSeizureRules
{
    internal static readonly ResourceId Eligible = StockItem.Category("seizable");
    private readonly ItemCategoryDefinition concealed, eligible, important, document, container;

    internal StockSeizureRules(CategoryRegistry categories)
    {
        concealed = categories.Get(StockItem.Category("inspection_concealed"));
        eligible = categories.Get(Eligible);
        important = categories.Get(StockItem.Category("protected_property"));
        document = categories.Get(StockItem.Category("document"));
        container = categories.Get(StockItem.Category("container"));
    }

    public SeizureDisposition Classify(IGameItem item)
    {
        var categories = item.Categories;
        if (categories.Contains(concealed) || item.TryGet<ISeizureProtectedStorage>(out var storage) && storage.ProtectsContents) return SeizureDisposition.Protected;
        if (categories.Contains(eligible)) return SeizureDisposition.Take;
        if (!categories.Contains(important) && !categories.Contains(document) && !categories.Contains(container) &&
            !item.TryGet<IItemMachine>(out _) && TradeValue.Of(item) > 0) return SeizureDisposition.Take;
        return SeizureDisposition.SearchContents;
    }
}
