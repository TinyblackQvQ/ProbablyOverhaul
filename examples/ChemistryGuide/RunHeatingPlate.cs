using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;

namespace ChemistryGuide;

public static class RunHeatingPlate
{
    public static bool HeatTo85Celsius(IGameItem plateItem)
    {
        if (!plateItem.TryGet<IHeatingPlate>(out var plate)) return false;
        plate.SetMode(HeatingMode.High);
        return plate.CanAdjustTarget && plate.SetTarget(85);
    }
}
