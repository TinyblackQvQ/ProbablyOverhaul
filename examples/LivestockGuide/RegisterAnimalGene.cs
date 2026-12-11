using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace LivestockGuide;

public static class RegisterAnimalGene
{
    public static void Register(RegistrationPlan plan)
    {
        var id = new ResourceId("stockguide", "animal_gene", "wool_yield");
        plan.OnRegister(AgricultureFlows.AnimalGenes, genes => genes.Register(new AnimalGene(id, baseValue: 1.0f)));
    }
}
