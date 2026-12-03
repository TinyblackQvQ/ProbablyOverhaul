using System;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Trading;

public readonly struct TradePriceLine
{
    public DialogueText Label { get; }
    public decimal Amount { get; }
    public bool Percentage { get; }
    public TradePriceLine(DialogueText label, decimal amount, bool percentage)
    { Label = label ?? throw new ArgumentNullException(nameof(label)); Amount = amount; Percentage = percentage; }
}

internal static class TradeQuoteText
{
    private static DialogueText Shop(string id) => new(new ResourceId("ps","interface","shop"),id,null);
    internal static readonly DialogueText Basis = Shop("quote_basis"), Intrinsic = Shop("quote_intrinsic"), Ask = Shop("quote_ask"), Bid = Shop("quote_offer"),
        Player = Shop("quote_player_pct"), Multiplier = Shop("quote_factor_pct");
    internal static readonly DialogueText Supplier = new(new ResourceId("ps", "trade_modifier", "supplier"), "name", null);
    internal static readonly DialogueText Discount = new(new ResourceId("ps", "trade_modifier", "discount"), "name", null);
    internal static void Percent(Action<TradePriceLine> record, DialogueText label, decimal amount)
    {
        if (amount != 0) record?.Invoke(new TradePriceLine(label,amount,true));
    }
}
