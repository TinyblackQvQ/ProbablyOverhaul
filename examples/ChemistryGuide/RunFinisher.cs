using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;

namespace ChemistryGuide;

public static class RunFinisher
{
    public static bool Execute(IGameItem finisherItem)
    {
        if (!finisherItem.TryGet<IChemicalFinisher>(out var finisher)) return false;
        return finisher.Select(ChemIds.HerbalCapsuleRecipe)
            && finisher.Preview.Count > 0
            && finisher.TryFinish();
    }
}
