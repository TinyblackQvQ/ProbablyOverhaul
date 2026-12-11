using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace AgricultureGuide;

public static class RegisterPlantGene
{
    public static void Register(RegistrationPlan plan)
    {
        var id = new ResourceId("agriguide", "plant_gene", "sunburst");
        plan.OnRegister(AgricultureFlows.PlantGenes, genes => genes.Register(new SunburstGene(id)));
    }
}
