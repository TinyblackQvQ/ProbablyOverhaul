using ProbablyOverhaul.Content;

namespace SupplyPack;

public static class SupplyAudio
{
    public static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Audio, audio =>
        {
            audio.RegisterSound(SupplyIds.OpenSound, "assets/audio/ration_open.ogg");
        });
    }
}
