using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;

namespace ChemistryGuide;

public sealed class SapRecoveryModule : ISolventRecovery, ISharableComponent
{
    private readonly Chemical target;
    public SapRecoveryModule(Chemical target) => this.target = target;

    public ModuleStats Contribution => new(performance: 0, efficiency: -15, quality: 40);
    public bool Recovers(Chemical chemical) => ReferenceEquals(chemical, target);
}
