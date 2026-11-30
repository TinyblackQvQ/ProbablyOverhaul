using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Audio;

public sealed class AudioCatalog
{
    private readonly Dictionary<ResourceId, (Type Contract, Action<AudioSystem> Mount)> channels = new();
    private readonly Dictionary<Type, ResourceId> contracts = new();
    private readonly Dictionary<ResourceId, AudioCue> sounds = new();

    internal void Register<T>(ResourceId id, Func<AudioSystem, T> factory) where T : class, IAudioChannel
    {
        if (factory == null) throw new ArgumentNullException(nameof(factory));
        if (id.Kind != "audio_channel") throw new ArgumentException("Expected an audio_channel ID.", nameof(id));
        if (channels.TryGetValue(id, out var old) && old.Contract != typeof(T))
            throw new ArgumentException("A replacement must preserve the channel contract: " + id);
        if (contracts.TryGetValue(typeof(T), out var previous) && !previous.Equals(id))
            throw new ArgumentException("Channel contract already registered as " + previous);
        contracts[typeof(T)] = id;
        channels[id] = (typeof(T), system => system.Attach(factory(system) ?? throw new InvalidOperationException("Empty channel factory: " + id)));
    }

    internal void Register(ResourceId id, AudioCue cue)
    {
        if (id.Kind != "sound") throw new ArgumentException("Expected a sound ID.", nameof(id));
        sounds[id] = cue ?? throw new ArgumentNullException(nameof(cue));
        files.Remove(id);
    }
    public bool TryGetSound(ResourceId id, out AudioCue cue) => sounds.TryGetValue(id, out cue);
    private readonly Dictionary<string, AudioDecoder> decoders = new(StringComparer.OrdinalIgnoreCase);
    internal void SetDecoder(string extension, AudioDecoder decode) => decoders[extension] = decode;
    private readonly Dictionary<ResourceId, (string Source, string Path, DeferredSound Sound, AudioLoadMode Mode)> files = new();
    private IAssetHost host;
    internal AssetCatalog Assets { get; private set; }
    internal AudioCue FindNative(ResourceId id) => host?.FindSound(id);
    internal void Prepare(AssetCatalog assets, IAssetHost source)
    {
        Assets = assets;
        host = source;
        foreach (var entry in files.Values)
        {
            if (host == null) throw new InvalidOperationException("An audio asset host is required for " + entry.Path);
            var ext = System.IO.Path.GetExtension(entry.Path);
            decoders.TryGetValue(ext, out var decode);
            host.BeginSound(entry.Source, entry.Path, entry.Sound, assets, decode, entry.Mode);
        }
        files.Clear();
    }
    internal void RegisterFile(ResourceId id, string source, string path, AudioLoadMode mode)
    {
        AssetCatalog.CheckPath(path);
        var sound = new DeferredSound();
        Register(id, AudioCue.FromDeferred(sound));
        files[id] = (source, path, sound, mode);
    }
    internal void Assemble(AudioSystem system)
    {
        foreach (var entry in channels.Values) entry.Mount(system);
    }
}

public sealed class AudioWriter : ContentContext
{
    private readonly AudioCatalog catalog;
    internal AudioWriter(ContentContext context, AudioCatalog catalog) : base(context) => this.catalog = catalog;
    public void RegisterChannel<T>(ResourceId id, Func<AudioSystem, T> factory) where T : class, IAudioChannel
    {
        RequireActive(); catalog.Register(id, factory); Record(id, id, "Channel");
    }
    public void RegisterDecoder(string extension, AudioDecoder decode)
    {
        RequireActive();
        if (string.IsNullOrEmpty(extension) || extension.Length < 2 || extension[0] != '.') throw new ArgumentException("Expected a file extension.", nameof(extension));
        var id = new ResourceId("ps", "audio_format", extension.Substring(1).ToLowerInvariant());
        catalog.SetDecoder(extension, decode ?? throw new ArgumentNullException(nameof(decode)));
        Record(id, id, "Decoder", true);
    }
    public void RegisterSound(ResourceId id, string relativePath, AudioLoadMode mode = AudioLoadMode.Auto)
    {
        RequireActive(); catalog.RegisterFile(id, Source, relativePath, mode); Record(id, id, "Sound", true);
    }
    public void RegisterSound(ResourceId id, AudioCue cue)
    {
        RequireActive(); catalog.Register(id, cue); Record(id, id, "Sound", true);
    }
}
