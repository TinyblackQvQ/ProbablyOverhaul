using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

public interface ITradePriceEffects : IComponent
{
    int PenaltyPercent { get; }
    decimal SaleMultiplier { get; }
    void ExplainPenalty(int sign, Action<TradePriceLine> explain);
}

internal sealed class PlayerTradeTerms : ITradePriceEffects
{
    private readonly PlayerProperties properties;
    private readonly IModifiableProperty<int> penalty;
    private readonly IModifiableProperty<decimal> multiplier;
    public int PenaltyPercent => penalty.Value;
    public decimal SaleMultiplier => multiplier.Value;

    private PlayerTradeTerms(PlayerProperties properties)
    {
        this.properties = properties;
        penalty = properties.GetProperty(ShopPlayerProperties.TradePenaltyPercent);
        multiplier = properties.GetProperty(ShopPlayerProperties.SaleMultiplier);
    }

    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.PlayerProperties, writer =>
        {
            writer.Define(ShopPlayerProperties.TradePenaltyPercent, 0, (left, right) => checked(left + right));
            writer.Define(ShopPlayerProperties.SaleMultiplier, 1m, (left, right) => checked(left * right),
                new Settings.SettingCodec<decimal>(Settings.SettingCodecs.Decimal.Write, Settings.SettingCodecs.Decimal.TryRead, value => value >= 0));
            writer.OnPlayerCreated(player => player.Set<ITradePriceEffects>(new PlayerTradeTerms(player.Get<PlayerProperties>())));
        });
        plan.OnRegister(BuiltInFlows.Customers, writer =>
            writer.Edit(writer.Shop.SupplierPlayerAdjustment).RegAfter(static (ref FunctionCall<SupplierQuote, int> call) =>
            {
                if (!call.Arguments.Shop.Player.TryGet<ITradePriceEffects>(out var terms)) return;
                call.Result += terms.PenaltyPercent;
                if (call.Arguments.Explain != null) terms.ExplainPenalty(1, call.Arguments.Explain);
            }));
    }

    public void ExplainPenalty(int sign, Action<TradePriceLine> explain)
    {
        if (explain == null) throw new ArgumentNullException(nameof(explain));
        var totals = new Dictionary<DialogueText, long>();
        properties.VisitContributions(ShopPlayerProperties.TradePenaltyPercent, (source, amount) => {
            if (amount == 0) return;
            var label = source switch {
                TradePenaltyReason reason => reason.Label,
                DialogueText text => text,
                Resources.IContentDefinition definition => new DialogueText(definition.Id, "name", null),
                _ => Trading.TradeQuoteText.Player
            };
            totals.TryGetValue(label, out var previous);
            totals[label] = previous + amount;
        });
        foreach (var pair in totals) Trading.TradeQuoteText.Percent(explain, pair.Key, sign * pair.Value);
    }
}

/// <summary>Pass a separate source to SetModifier for each independent trade penalty.
/// Sources sharing the same label instance are grouped into one line on the quote.</summary>
public sealed class TradePenaltyReason
{
    public DialogueText Label { get; }
    public TradePenaltyReason(DialogueText label) => Label = label ?? throw new System.ArgumentNullException(nameof(label));
}
