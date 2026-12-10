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
    internal static bool WithholdsContraband(this ShopSession shop) => shop.CurrentVisit?.TryGet<ICustomerFaction>(out var faction) == true &&
        (faction.Faction.Equals(FactionRanks.Lower) && shop.Player.Properties.GetOrDefault(ShopReputationProperties.LowerContrabandRefused) ||
         faction.Faction.Equals(FactionRanks.Market) && shop.Player.Properties.GetOrDefault(ShopReputationProperties.MarketContrabandRefused));

    internal static void Register(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.Customers, writer =>
    {
        writer.Edit(writer.Shop.AllowsNewOffer).RegBefore(static (ref FunctionCall<(ShopSession Shop, IGameItem Item), bool> call) =>
        {
            var (shop, item) = call.Arguments;
            if (shop.WithholdsContraband() && item.LevelFor(shop.Player) != 0) call.Return(false);
        });
        writer.Edit(writer.Shop.SupplierMarketAdjustment).RegAfter(static (ref FunctionCall<SupplierQuote, decimal> call) =>
        {
            var quote = call.Arguments;
            call.Result += MarketPercent(quote.Item, quote.Shop.Player, true, quote.Explain, quote.Shop.Difficulty?.ContrabandMarkupMultiplier ?? 1m);
        }, 200);
    });

    /// <summary>Evaluate the item's restriction for the party to the transaction, including after title has passed.</summary>
    public static int LevelFor(this IGameItem item, Players.Player player)
    {
        if (!item.TryGet<IContraband>(out var restriction)) return 0;
        int level = restriction.Level;
        return level > 0 && player != null && player.TryGet<ITradePermits>(out var permits) && permits.Covers(item, level) ? 0 : level;
    }
    public static int HeldRestriction(this IGameItem item) => item.LevelFor(item.Components.Possession?.Owner as Players.Player);

    /// <summary>Evaluate the highest restriction level on the item or any physical child inside it.</summary>
    public static int MaxLevelFor(this IGameItem item, Players.Player player)
    {
        if (item == null) return 0;
        int highest = item.LevelFor(player);
        if (item.Components.Contents?.PhysicalChildren is { } children)
            foreach (var child in children)
                highest = Math.Max(highest, MaxLevelFor(child, player));
        return highest;
    }

    private static int MaxPermittedLevel(IGameItem item)
    {
        if (item == null) return 0;
        int highest = item.TryGet<IContraband>(out var licensed) ? licensed.Level : 0;
        if (item.Components.Contents?.PhysicalChildren is { } children)
            foreach (var child in children)
                highest = Math.Max(highest, MaxPermittedLevel(child));
        return highest;
    }

    private static int MaxStolenBand(IGameItem item)
    {
        if (item == null) return 0;
        int highest = StolenBand(item);
        if (item.Components.Contents?.PhysicalChildren is { } children)
            foreach (var child in children)
                highest = Math.Max(highest, MaxStolenBand(child));
        return highest;
    }

    internal static int MarketPercent(IGameItem item, Players.Player player, bool buying, Action<TradePriceLine> explain = null, decimal contrabandMultiplier = 1m)
    {
        var illegal = item.MaxLevelFor(player);
        int markup = ContrabandMarkup(illegal, contrabandMultiplier);
        if (illegal > 0)
            TradeQuoteText.Percent(explain, TradePriceReasons.Illegal[Math.Min(illegal, 4)], buying ? -markup / 2 : markup);
        if (!buying)
        {
            if (illegal != 0) return markup;
            int licensedLevel = MaxPermittedLevel(item);
            if (licensedLevel <= 0) return markup;
            int permitted = licensedLevel is >= 1 and <= 3 ? ContrabandMarkup(licensedLevel, contrabandMultiplier) / 2 : 0;
            if (permitted != 0) TradeQuoteText.Percent(explain, TradePriceReasons.Permit[licensedLevel], permitted);
            return permitted;
        }
        int heat = MaxStolenBand(item);
        int stolen = heat == 0 ? 0 : -(5 + 5 * heat);
        if (heat != 0) TradeQuoteText.Percent(explain, TradePriceReasons.Stolen[heat], stolen);
        return -markup / 2 + stolen;
    }
    public static int ContrabandMarkup(int level, decimal multiplier = 1m)
    {
        int baseMarkup = level switch { 1 => 35, 2 => 70, 3 => 100, >= 4 => 150, _ => 0 };
        if (baseMarkup == 0 || multiplier == 1m) return baseMarkup;
        return Math.Max(0, (int)decimal.Round(baseMarkup * multiplier, MidpointRounding.ToEven));
    }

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
