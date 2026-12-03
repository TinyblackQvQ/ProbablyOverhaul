using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Trading;

internal static class TradePriceReasons
{
    private static DialogueText Reason(string id) => new(new ResourceId("ps","trade_modifier",id), "name", null);
    internal static readonly DialogueText Retail = Reason("retail"), Donation = Reason("donation"),
        FirstPurchase = Reason("first_purchase"), Addiction = Reason("addiction"),
        PoorNegotiator = Reason("awful_negotiator"), Variety = Reason("variety"), Tourist = Reason("tourist"), Upper = Reason("upper"),
        BargainDiscount = Reason("bargain_discount"), BargainMarkup = Reason("bargain_markup"), Blackmail = Reason("blackmail"), Threat = Reason("threat");
    internal static readonly DialogueText Shabby = Reason("shabby"), SecondHand = Reason("second_hand");
    internal static readonly DialogueText BuyingMarkup = Reason("buying_markup"), BuyingDiscount = Reason("buying_discount");
    internal static readonly ResourceId InspectionId = new("ps", "trade_modifier", "inspection");
    internal static readonly DialogueText[] Stolen = { null, Reason("stolen_i"), Reason("stolen_ii"), Reason("stolen_iii"), Reason("stolen_iv") };
    internal static readonly DialogueText[] Illegal = { null, Reason("contraband_low"), Reason("contraband_mid"), Reason("contraband_high"), Reason("contraband_critical") };
    internal static readonly DialogueText[] Permit = { null, Reason("permit_low"), Reason("permit_mid"), Reason("permit_high") };
    internal static readonly DialogueText[] Perfume = { null, Reason("neuroactive_perfume"), Reason("pheromone_perfume") };
}
