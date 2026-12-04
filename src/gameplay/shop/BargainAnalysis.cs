using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

public sealed class BargainAnalysis : IHostStateComponent
{
    /// <summary>Per-visit analysis result. A zero bonus still consumes this visitor's analysis.</summary>
    public int? Bonus { get; private set; }
    internal static readonly ResourceId StateId = new("ps", "component", "bargain_analysis");
    ResourceId IHostStateComponent.StateId => StateId;
    JObject IHostStateComponent.SaveState(IItemFactory factory) => Bonus.HasValue ? new JObject { ["bonus"] = Bonus.Value } : null;
    void IHostStateComponent.RestoreState(JObject state, IItemFactory factory)
    {
        if (state["bonus"]?.Type != JTokenType.Integer || (int)state["bonus"] < 0) throw new ArgumentException("Invalid bargain analysis bonus.");
        Bonus = (int)state["bonus"];
    }
    private bool applyingAnalysis;
    /// <summary>Optionally charge the source once the visit is reserved. A failed charge leaves analysis available.</summary>
    public bool TryApply(int bonus, Func<bool> consume = null)
    {
        if (bonus < 0) throw new ArgumentOutOfRangeException(nameof(bonus));
        if (Bonus.HasValue || applyingAnalysis) return false;
        applyingAnalysis = true;
        try
        {
            if (consume?.Invoke() == false) return false;
            Bonus = bonus;
            return true;
        }
        finally { applyingAnalysis = false; }
    }
}

public static class BargainAnalysisRules
{
    public static int? GetBargainBonus(this ShopVisit visit) =>
        visit.TryGet<BargainAnalysis>(out var state) ? state.Bonus : null;

    public static bool TryApplyBargainAnalysis(this ShopVisit visit, int bonus, Func<bool> consume = null)
    {
        if (!visit.TryGet<BargainAnalysis>(out var state)) visit.Set(state = new BargainAnalysis());
        return state.TryApply(bonus, consume);
    }

    internal static void Configure(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.Customers, writer =>
        writer.RegisterVisitState(BargainAnalysis.StateId, static _ => new BargainAnalysis()));
}
