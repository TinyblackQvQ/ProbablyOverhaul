using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

public sealed class PerfumeInfluence : IHostStateComponent
{
    private static readonly ResourceId StateId = new("ps", "component", "perfume_influence");
    public int Strength { get; private set; }
    public int Percent => Strength == 1 ? 15 : 25;
    private PerfumeInfluence() { }
    public PerfumeInfluence(int strength) => SetStrength(strength);
    private void SetStrength(int strength) => Strength = strength is 1 or 2 ? strength : throw new ArgumentOutOfRangeException(nameof(strength));
    ResourceId IHostStateComponent.StateId => StateId;
    JObject IHostStateComponent.SaveState(IItemFactory factory) => new JObject { ["strength"] = Strength };
    void IHostStateComponent.RestoreState(JObject state, IItemFactory factory) => SetStrength((int)state["strength"]);

    internal static void Configure(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.Customers, writer =>
    {
        writer.RegisterVisitState(StateId, static _ => new PerfumeInfluence());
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
