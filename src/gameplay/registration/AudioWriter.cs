using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Audio;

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
