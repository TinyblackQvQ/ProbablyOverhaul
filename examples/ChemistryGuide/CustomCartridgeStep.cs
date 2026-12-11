using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;

namespace ChemistryGuide;

public static class CustomCartridgeStep
{
    public static void Override(DefinitionWriter<WaterTreatmentRule> rules, WaterTreatmentRule rule)
    {
        rules.ReplaceMain(rule.CartridgeStepHandler, ctx =>
        {
            int target = Math.Min(ctx.AvailableMicroliters, ctx.RemainingDurability * 500);
            return new WaterCartridgeStepResult(target, stepMicroliters: 1000, costPerStep: 2);
        });
    }
}
