using ProbablyOverhaul.Content;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ManufacturingGuide;

public static class RegisterKeycardProgram
{
    public static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.KeycardPrograms, programs =>
        {
            programs.Register(new KeycardProgramDefinition(
                id: new ResourceId("mfgguide", "keycard_program", "vault"),
                code: "vault",
                access: CrateLockType.Security,
                cardSprite: "sec_keycard",
                cardPrice: 110,
                chipPrice: 320,
                work: 130,
                chipRestriction: 3,
                cardRestriction: 2));
        });
    }
}
