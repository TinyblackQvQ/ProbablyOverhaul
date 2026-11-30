using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace ProbablyOverhaul.Audio;

/// <summary>Reusable clip and authored mix settings. Playback state belongs to the channel.</summary>
public sealed class AudioCue
{
    internal LocalAudio Stream { get; private set; }
    internal string StreamName { get; private set; }
    internal static AudioCue FromStream(string name, LocalAudio audio) => new AudioCue(null) { Stream = audio, StreamName = name };
    internal DeferredSound Deferred { get; private set; }
    public static AudioCue FromDeferred(DeferredSound sound) => new AudioCue(null) { Deferred = sound ?? throw new ArgumentNullException(nameof(sound)) };
    public AudioClip Clip { get; }
    private readonly float volume;
    private readonly Func<float> readVolume;
    public float Volume => readVolume?.Invoke() ?? volume;
    public float Pitch { get; }
    public bool Loop { get; }
    public AudioMixerGroup Mixer { get; }
    public AudioCue(AudioClip clip, float volume = 1, float pitch = 1, bool loop = false, AudioMixerGroup mixer = null)
        : this(clip, volume, pitch, loop, mixer, null) { }
    internal AudioCue(AudioClip clip, float volume, float pitch, bool loop, AudioMixerGroup mixer, Func<float> readVolume)
    { Clip = clip; this.volume = volume; this.readVolume = readVolume; Pitch = pitch; Loop = loop; Mixer = mixer; }
}

/// <summary>The ordinary mod mounts this driver on its persistent root before opening any scenes.</summary>
internal sealed class UnityAudioHost : MonoBehaviour
{
    internal AudioSystem System { get; private set; }
    internal void Initialize(AudioCatalog catalog) => System = new AudioSystem(catalog, new UnityAudioOutput(gameObject), Debug.LogException);
    private void Update() => System?.Update();
    internal void Shutdown() { try { System?.Dispose(); } finally { System = null; } }
    private void OnDestroy() => Shutdown();
}

internal sealed class UnityAudioOutput : IAudioOutput
{
    private readonly GameObject root;
    private readonly Stack<AudioSource> idle = new();
    private const int MaxIdleSources = 16;
    public double Time => AudioSettings.dspTime;
    internal UnityAudioOutput(GameObject root) => this.root = root;
    public IAudioVoice Open(AudioCue cue)
    {
        if (cue.Stream == null && cue.Clip == null) return null;
        var source = idle.Count > 0 ? idle.Pop() : root.AddComponent<AudioSource>();
        StreamedPcm feeder = null;
        AudioClip ownedClip = null;
        try
        {
            source.playOnAwake = false;
            if (cue.Stream is { } stream)
            {
                feeder = new StreamedPcm(stream);
                ownedClip = AudioClip.Create(cue.StreamName, stream.Frames, stream.Channels, stream.SampleRate, true, feeder.Read, feeder.Seek);
                if (!ownedClip) throw new InvalidOperationException("Cannot create streaming clip: " + cue.StreamName);
            }
            source.clip = ownedClip != null ? ownedClip : cue.Clip;
            source.pitch = cue.Pitch; source.loop = cue.Loop;
            source.outputAudioMixerGroup = cue.Mixer;
            return feeder == null ? new Voice(this, source) : new StreamingVoice(this, source, ownedClip, feeder);
        }
        catch
        {
            Return(source);
            if (ownedClip != null) UnityEngine.Object.Destroy(ownedClip);
            feeder?.Dispose();
            throw;
        }
    }
    private void Return(AudioSource source)
    {
        if (source == null) return;
        source.Stop(); source.clip = null; source.outputAudioMixerGroup = null;
        if (idle.Count < MaxIdleSources) idle.Push(source);
        else UnityEngine.Object.Destroy(source);
    }
    public void Dispose()
    {
        while (idle.Count != 0) UnityEngine.Object.Destroy(idle.Pop());
    }
    private class Voice : IAudioVoice
    {
        private readonly UnityAudioOutput owner;
        private readonly AudioSource source;
        internal Voice(UnityAudioOutput owner, AudioSource source)
        { this.owner = owner; this.source = source; }
        public bool Playing => AudioListener.pause || source.isPlaying;
        public float Volume { set => source.volume = value; }
        public void Play(double? dspStart)
        {
            if (dspStart.HasValue) source.PlayScheduled(dspStart.Value);
            else source.Play();
        }
        public void Pause() => source.Pause();
        public void Resume() => source.UnPause();
        public virtual void Dispose() => owner.Return(source);
    }
    private sealed class StreamingVoice : Voice, IStreamingVoice
    {
        private readonly AudioClip clip;
        private readonly StreamedPcm feeder;
        internal StreamingVoice(UnityAudioOutput owner, AudioSource source, AudioClip clip, StreamedPcm feeder) : base(owner, source)
        { this.clip = clip; this.feeder = feeder; }
        public bool Pump() => feeder.Pump();
        public override void Dispose()
        {
            try { base.Dispose(); }
            finally { UnityEngine.Object.Destroy(clip); feeder.Dispose(); }
        }
    }
}
