using ProbablyOverhaul.Content;
using ProbablyOverhaul.Settings;

namespace ProbablyOverhaul.SettingsPrototype;

internal sealed class MenuSettingsContent : ContentMod
{
    internal Setting<float> MasterVolume { get; private set; }

    internal MenuSettingsContent() : base("ps") { }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Settings, RegisterSettings);
    }

    private void RegisterSettings(SettingsWriter context)
    {
        var audio = context.RegisterSettingGroup("audio");
        MasterVolume = context.RegisterSetting("master_volume", 0.5f, group: audio,
            validate: value => value >= 0f && value <= 1f);
    }
}
