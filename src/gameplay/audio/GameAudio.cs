using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Gameplay;

/// <summary>Authored entry sounds and built-in audio channels.</summary>
public static class GameAudio
{
    internal static readonly ResourceId Blender = new("ps", "sound", "blender");
    internal static readonly ResourceId MechanicalClick = new("ps", "sound", "click_vintage");
    internal static readonly ResourceId ModuleInsert = new("ps", "sound", "module_insert");
    internal static readonly ResourceId ModuleRemove = new("ps", "sound", "module_remove");
    internal static readonly ResourceId Scan = new("ps", "sound", "scanner_activate");
    internal static readonly ResourceId Ratchet = new("ps","sound","ratchet");
    public static readonly ResourceId Menu = new("ps", "sound", "menu/theme");
    public static readonly ResourceId Shop = new("ps", "sound", "shop/ambient");
    public static readonly ResourceId Click = new("ps", "sound", "menu/click");

    internal static void Configure(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.Audio, writer =>
    {
        writer.RegisterDecoder(".wav", LocalAudio.Wave);
        writer.RegisterDecoder(".ogg", LocalAudio.Vorbis);
        writer.RegisterDecoder(".mp3", LocalAudio.Mpeg);
        writer.RegisterChannel(BackgroundChannel.Id, system => new BackgroundChannel(system));
        writer.RegisterChannel(EffectsChannel.Id, system => new EffectsChannel(system));
        writer.RegisterChannel(CassetteChannel.Id, system => new CassetteChannel(system));
    });
}

public class CassetteChannel : AudioChannel
{
    public static readonly ResourceId Id = new("ps", "audio_channel", "cassette");
    public CassetteChannel(AudioSystem system) : base(system, Transition.Immediate, Transition.Immediate) { }
}
