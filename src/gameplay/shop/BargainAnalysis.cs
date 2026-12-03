using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;

namespace ProbablyOverhaul.Shop;

public sealed class BargainAnalysis : IComponent
{
    /// <summary>Per-visit analysis result. A zero bonus still consumes this visitor's analysis.</summary>
    public int? Bonus { get; private set; }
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
        writer.OnVisitSnapshot(static (visit, snapshot, _) =>
        {
            if (visit.GetBargainBonus() is int bonus) snapshot["bargain_analysis"] = bonus;
        }, static (visit, snapshot) =>
        {
            if (snapshot["bargain_analysis"] is not { } value) return;
            if (value.Type != JTokenType.Integer) throw new ArgumentException("Invalid bargain analysis bonus.");
            visit.TryApplyBargainAnalysis((int)value);
        }));
}
