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

internal static class TradePriceReasons
{
    private static DialogueText Reason(string id) => new(new ResourceId("ps","trade_modifier",id), "name", null);
    private static DialogueText Shop(string id) => new(new ResourceId("ps","interface","shop"),id,null);
    internal static readonly DialogueText Basis = Shop("quote_basis"), Intrinsic = Shop("quote_intrinsic"), Ask = Shop("quote_ask"), Bid = Shop("quote_offer"),
        Player = Shop("quote_player_pct"), Multiplier = Shop("quote_factor_pct");
    internal static readonly DialogueText Retail = Reason("retail"), Donation = Reason("donation"), Supplier = Reason("supplier"),
        Discount = Reason("discount"), FirstPurchase = Reason("first_purchase"), Addiction = Reason("addiction"),
        PoorNegotiator = Reason("awful_negotiator"), Variety = Reason("variety"), Tourist = Reason("tourist"), Upper = Reason("upper"),
        BargainDiscount = Reason("bargain_discount"), BargainMarkup = Reason("bargain_markup"), Blackmail = Reason("blackmail"), Threat = Reason("threat");
    internal static readonly DialogueText Shabby = Reason("shabby"), SecondHand = Reason("second_hand");
    internal static readonly DialogueText BuyingMarkup = Reason("buying_markup"), BuyingDiscount = Reason("buying_discount");
    internal static readonly ResourceId InspectionId = new("ps", "trade_modifier", "inspection");
    internal static readonly DialogueText[] Stolen = { null, Reason("stolen_i"), Reason("stolen_ii"), Reason("stolen_iii"), Reason("stolen_iv") };
    internal static readonly DialogueText[] Illegal = { null, Reason("contraband_low"), Reason("contraband_mid"), Reason("contraband_high"), Reason("contraband_critical") };
    internal static readonly DialogueText[] Permit = { null, Reason("permit_low"), Reason("permit_mid"), Reason("permit_high") };
    internal static readonly DialogueText[] Perfume = { null, Reason("neuroactive_perfume"), Reason("pheromone_perfume") };
    internal static void Percent(Action<TradePriceLine> record, DialogueText label, decimal amount)
    {
        if (amount != 0) record?.Invoke(new TradePriceLine(label,amount,true));
    }
}
