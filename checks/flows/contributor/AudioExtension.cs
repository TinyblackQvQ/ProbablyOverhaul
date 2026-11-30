using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scenes;

namespace Orchard;

public interface IStems : IAudioChannel
{
    AudioPlayback AddLayer(AudioCue cue, double start);
}

public sealed class StemChannel : AudioChannel, IStems
{
    public StemChannel(AudioSystem system) : base(system, Transition.None, Transition.Immediate) { }
    public AudioPlayback AddLayer(AudioCue cue, double start) => PlayAt(cue, start);
}

// Compiled as an independent mod, including replacement under an existing public contract.
public sealed class AudioExtension : ContentMod
{
    public static readonly ResourceId Loading = new("orchard_audio", "sound", "loading");
    public AudioPlayback Pending { get; private set; }
    private readonly AudioCue loading;
    public AudioExtension(AudioCue loading) : base("orchard_audio", "ps") => this.loading = loading;
    public sealed class CustomBackground : BackgroundChannel
    {
        public CustomBackground(AudioSystem system) : base(system) { }
    }
    public override void PostSetupContent(ContentContext context)
    {
        context.Events.Subscribe<SceneLoadStarting>(entry =>
        {
            if (entry.Destination.Equals(ProbablyOverhaul.Shop.ShopSession.StoreScene))
                Pending = entry.Runtime.Get<AudioSystem>().Channel<BackgroundChannel>().Play(Loading,
                    prevEnd: Transition.Immediate, play: Transition.Wait(3));
        });
    }
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Audio, writer =>
        {
            writer.RegisterChannel<IStems>(new ResourceId(Source, "audio_channel", "stems"), system => new StemChannel(system));
            writer.RegisterChannel<BackgroundChannel>(BackgroundChannel.Id, system => new CustomBackground(system));
            writer.RegisterSound(Loading, loading);
        });
    }
}
