using System;
using ProbablyOverhaul.Trading;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>The restriction in effect for this instance. Removing its contraband category clears the level.</summary>
public interface IContraband : IItemComponent { int Level { get; } }

public static class TradeRestrictions
{
    /// <summary>Evaluate the item's restriction for the party to the transaction, including after title has passed.</summary>
    public static int LevelFor(this IGameItem item, Players.Player player)
    {
        if (!item.TryGet<IContraband>(out var restriction)) return 0;
        int level = restriction.Level;
        return level > 0 && player != null && player.TryGet<ITradePermits>(out var permits) && permits.Covers(item, level) ? 0 : level;
    }
    public static int HeldRestriction(this IGameItem item) => item.LevelFor(item.Components.Possession?.Owner as Players.Player);

    internal static int MarketPercent(IGameItem item, Players.Player player, bool buying, Action<TradePriceLine> explain = null)
    {
        var illegal = item.LevelFor(player);
        int markup = ContrabandMarkup(illegal);
        if (illegal > 0)
            TradePriceReasons.Percent(explain, TradePriceReasons.Illegal[Math.Min(illegal, 4)], buying ? -markup / 2 : markup);
        if (!buying)
        {
            if (illegal != 0 || !item.TryGet<IContraband>(out var licensed)) return markup;
            int permitted = licensed.Level switch { 1 => 17, 2 => 35, 3 => 50, _ => 0 };
            if (permitted != 0) TradePriceReasons.Percent(explain, TradePriceReasons.Permit[licensed.Level], permitted);
            return permitted;
        }
        int heat = StolenBand(item);
        int stolen = heat == 0 ? 0 : -(5 + 5 * heat);
        if (heat != 0) TradePriceReasons.Percent(explain, TradePriceReasons.Stolen[heat], stolen);
        return -markup / 2 + stolen;
    }
    internal static int ContrabandMarkup(int level) => level switch { 1 => 35, 2 => 70, 3 => 100, >= 4 => 150, _ => 0 };

    internal static int StolenBand(IGameItem item) => item.TryGet<IStolenGoods>(out var goods) && goods.IsStolen
        ? goods.Heat switch { <= 25 => 1, <= 50 => 2, <= 75 => 3, _ => 4 } : 0;
}

internal sealed class Contraband : ItemComponent, IContraband
{
    private readonly ItemCategoryDefinition category;
    private readonly int level;
    public int Level => Owner.Categories.Contains(category) ? level : 0;
    internal Contraband(ItemCategoryDefinition category, int level) { this.category = category; this.level = level; }
    internal static void Mark(ItemDefinition definition, ItemCategoryDefinition category, int level)
    {
        definition.AddCategory(category);
        definition.Extend(b => b.Add<IContraband>(new Contraband(category, level)));
    }
}
