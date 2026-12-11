using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;

namespace ChemistryGuide;

public static class QuickCartridge
{
    public static void Register(ItemWriter items)
    {
        WaterFilterContent.Cartridge(
            items,
            ChemIds.FineCarbonFilter,
            height: 2,
            durability: 300,
            rechargeable: true,
            minimumParticleSize: 15,
            recoveryPerNight: 40,
            wearPricing: FilterWearPricing.HalfAtZero);
    }
}
