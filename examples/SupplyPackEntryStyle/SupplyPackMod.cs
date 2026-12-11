using ProbablyOverhaul.Content;
using ProbablyOverhaul.Generated;

namespace SupplyPackEntryStyle;

public sealed class SupplyPackMod : ContentMod
{
    public SupplyPackMod() : base("supplypack") { }

    public override void ConfigureRegistration(RegistrationPlan plan)
        => ContentEntries.AddTo(plan);
}
