using ProbablyOverhaul.Content;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;

namespace ManufacturingGuide;

public static class RegisterPrintProgram
{
    public static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.PrintPrograms, programs =>
        {
            var plastic = new ResourceId("ps", "item", "printer_plastic");
            programs.Register(new PrintProgramDefinition(
                id: new ResourceId("mfgguide", "print_program", "compact_suppressor"),
                target: new ResourceId("mfgguide", "item", "compact_suppressor"),
                chipItemId: new ResourceId("mfgguide", "item", "printer_chip_compact_suppressor"),
                chipName: "Compact Suppressor Chip",
                count: 2,
                price: 280,
                work: 28,
                sprite: "printer_chip_silencer",
                kind: PrintKind.Standard,
                requiresMetal: false,
                new PrintMaterialSpec(plastic, 2)));
        });
    }
}
