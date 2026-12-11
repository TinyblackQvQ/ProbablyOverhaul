using ProbablyOverhaul.Content;

namespace SupplyPack;

public sealed class SupplyPackContent : ContentMod
{
    public SupplyPackContent() : base(SupplyIds.Source) { }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        SupplyAssets.Register(plan);
        SupplyAudio.Register(plan);
        SupplyCategories.Register(plan);
        SupplyItems.Register(plan, Source);
        SupplyItemWindow.Register(plan, Source);
        PatchVanillaItems.Register(plan);
        RegisterShopHost.Register(plan);
    }
}
