using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using ProbablyOverhaul.Audio;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProbablyOverhaul.Resources;

/// <summary>Uploads registered files on the Unity thread. A host supplies package roots and borrowed assets.</summary>
internal abstract class UnityAssetHost : IAssetHost
{
    private readonly List<Object> owned = new();
    private readonly List<(string File, Task<LocalAudio> Task, DeferredSound Sound)> decoding = new();
    private readonly Action<Exception> report;
    protected UnityAssetHost(Action<Exception> report) => this.report = report;
    public abstract Func<Stream> OpenRead(string source, string relativePath);
    public abstract object FindGraphic(ResourceId id);
    public abstract AudioCue FindSound(ResourceId id);

    protected static Func<Stream> OpenLocal(string directory, string relativePath)
    {
        AssetCatalog.CheckPath(relativePath);
        string root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string path = Path.Combine(root, relativePath);
        return () => {
            // Check components on the worker when opening. An asset link cannot grant access outside the package.
            for (string part = path; !string.Equals(part, root, StringComparison.OrdinalIgnoreCase); part = Path.GetDirectoryName(part))
                if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked asset path: " + relativePath);
            return File.OpenRead(path);
        };
    }
    public object Upload(ResourceId id, byte[] bytes)
    {
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        owned.Add(texture);
        if (!texture.LoadImage(bytes)) throw new InvalidDataException("Invalid image: " + id);
        texture.name = id.FullId;
        if (id.Kind == "texture") return texture;
        texture.filterMode = FilterMode.Point;
        texture.wrapMode = TextureWrapMode.Clamp;
        var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), 100);
        owned.Add(sprite); sprite.name = id.FullId;
        return sprite;
    }
    public void BeginSound(string source, string path, DeferredSound sound, AssetCatalog assets, AudioDecoder decode, AudioLoadMode mode)
    {
        try
        {
            if (decode == null) throw new NotSupportedException("Unregistered audio format: " + path);
            var open = OpenRead(source, path);
            decoding.Add((source + "/" + path, assets.RunSound(token => LocalAudio.Prepare(open, decode, mode, token)), sound));
        }
        catch (Exception e) { Fail(sound, new InvalidDataException("Cannot load " + source + "/" + path, e)); }
    }
    public virtual void UpdateSounds()
    {
        for (int i = decoding.Count - 1; i >= 0; i--)
        {
            var entry = decoding[i];
            if (!entry.Task.IsCompleted) continue;
            decoding.RemoveAt(i);
            try
            {
                var pcm = entry.Task.GetAwaiter().GetResult();
                if (pcm.Streaming)
                {
                    entry.Sound.Complete(AudioCue.FromStream(entry.File, pcm));
                    continue;
                }
                var clip = AudioClip.Create(entry.File, pcm.Frames, pcm.Channels, pcm.SampleRate, false);
                if (!clip) throw new InvalidDataException("Unity could not allocate the audio clip.");
                try
                {
                    if (!clip.SetData(pcm.Samples, 0)) throw new InvalidDataException("Unity rejected the PCM samples.");
                    entry.Sound.Complete(new AudioCue(clip));
                    owned.Add(clip);
                }
                catch { Object.Destroy(clip); throw; }
            }
            catch (Exception error) { Fail(entry.Sound, new InvalidDataException("Cannot load sound " + entry.File, error)); }
        }
    }
    protected void Fail(DeferredSound sound, Exception error) { sound.Fail(); report(error); }

    public virtual void Dispose()
    {
        foreach (var entry in decoding)
        {
            entry.Sound.Fail();
            _ = entry.Task.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        }
        for (int i = owned.Count - 1; i >= 0; i--) Object.Destroy(owned[i]);
        decoding.Clear(); owned.Clear();
    }
}
