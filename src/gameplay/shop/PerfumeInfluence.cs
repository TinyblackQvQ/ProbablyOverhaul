using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

public sealed class PerfumeInfluence : IComponent
{
    public int Strength { get; }
    public int Percent => Strength == 1 ? 15 : 25;
    public PerfumeInfluence(int strength) => Strength = strength is 1 or 2 ? strength : throw new ArgumentOutOfRangeException(nameof(strength));

    internal static void Configure(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.Customers, writer =>
    {
        writer.OnVisitSnapshot(static (visit, snapshot, _) =>
        {
            if (visit.TryGet<PerfumeInfluence>(out var perfume)) snapshot["perfume"] = perfume.Strength;
        }, static (visit, snapshot) =>
        {
            int strength = snapshot.Value<int>("perfume");
            if (strength != 0) visit.Set(new PerfumeInfluence(strength));
        });
        writer.Edit(writer.Shop.SupplierPlayerAdjustment).RegAfter(static (ref FunctionCall<SupplierQuote, int> call) =>
        {
            if (call.Arguments.Shop.CurrentVisit.TryGet<PerfumeInfluence>(out var perfume))
            {
                call.Result -= perfume.Percent;
                TradeQuoteText.Percent(call.Arguments.Explain, TradePriceReasons.Perfume[perfume.Strength], -perfume.Percent);
            }
        }, 50);
    });
}
