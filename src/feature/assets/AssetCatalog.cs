using System;
using System.Collections.Generic;
using System.Threading;
using System.IO;
using System.Threading.Tasks;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Content;
using UnityEngine;

namespace ProbablyOverhaul.Resources;

// The host owns objects it uploads. Registered objects and native resources are borrowed.
internal interface IAssetHost : IDisposable
{
    Func<Stream> OpenRead(string source, string relativePath);
    object Upload(ResourceId id, byte[] bytes);
    object FindGraphic(ResourceId id);
    AudioCue FindSound(ResourceId id);
    void BeginSound(string source, string path, DeferredSound sound, AssetCatalog assets, AudioDecoder decode, AudioLoadMode mode);
    void UpdateSounds();
}

public sealed class AssetCatalog : IDisposable, ProbablyOverhaul.Unity.Visuals.ISpriteLayerSource
{
    private sealed class Graphic
    {
        internal object Value;
        internal string Source, Path;
        internal bool Resolved;
    }

    private readonly Dictionary<ResourceId, Graphic> declarations = new();
    private readonly Dictionary<ResourceId, Func<Stream>> files = new();
    private readonly Dictionary<ResourceId, object> native = new();
    private readonly List<ResourceId> precursors = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim graphicReaders = new(4), soundReaders = new(2);
    private readonly int mainThread = Environment.CurrentManagedThreadId;
    private readonly IAssetHost host;
    private readonly IReadOnlyDictionary<string, string> packageRoots;
    private (ResourceId Id, Graphic Graphic, Task<byte[]> Read)[] uploads;
    private Task reads;
    private bool disposed, preparing;
    internal AssetCatalog(IAssetHost host = null, IReadOnlyDictionary<string, string> packageRoots = null)
    {
        this.host = host;
        this.packageRoots = packageRoots;
    }
    internal bool HasHost => host != null;

    internal void RequireMainThread()
    {
        if (disposed) throw new ObjectDisposedException(nameof(AssetCatalog));
        if (Environment.CurrentManagedThreadId != mainThread) throw new InvalidOperationException("Resolve assets on the host thread.");
    }
    internal static void CheckPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.IndexOf(':') >= 0) throw new ArgumentException("Expected a relative asset path.", nameof(path));
        foreach (var part in path.Split('/', '\\'))
            if (part.Length == 0 || part == "." || part == ".." || part.EndsWith(" ", StringComparison.Ordinal) || part.EndsWith(".", StringComparison.Ordinal)) throw new ArgumentException("Invalid relative asset path: " + path);
    }

    internal void Set(ResourceId id, string kind, string source, string path, object value)
    {
        if (id.Kind != kind) throw new ArgumentException("Expected a " + kind + " ID: " + id);
        if (value == null) CheckPath(path);
        declarations[id] = new Graphic { Value = value, Source = source, Path = path, Resolved = value != null };
    }

    internal void SetFile(ResourceId id, string source, string path)
    {
        if (id.Kind != "data") throw new ArgumentException("Expected a data ID.", nameof(id));
        CheckPath(path);
        if (host != null) files[id] = host.OpenRead(source, path);
        else if (packageRoots != null && packageRoots.TryGetValue(source, out string directory))
            files[id] = UnityAssetHost.OpenLocal(directory, path);
        else throw new InvalidOperationException("No package host for asset contributor " + source);
    }

    /// <summary>Open a registered data file on demand. The caller owns the stream.</summary>
    public Stream OpenRead(ResourceId id)
    {
        RequireMainThread();
        if (id.Kind != "data") throw new ArgumentException("Expected a data ID.", nameof(id));
        return files.TryGetValue(id, out var open) ? open() : throw new KeyNotFoundException("Unregistered data file: " + id);
    }

    internal Task<T> RunSound<T>(Func<CancellationToken, T> work) => Run(soundReaders, work);

    private Task<T> Run<T>(SemaphoreSlim readers, Func<CancellationToken, T> work)
    {
        var token = lifetime.Token;
        return Task.Run(async () => {
            await readers.WaitAsync(token).ConfigureAwait(false);
            try { token.ThrowIfCancellationRequested(); return work(token); }
            finally { readers.Release(); }
        }, token);
    }

    private Task<byte[]> ReadGraphic(string source, string path)
    {
        Func<Stream> open;
        try { open = host.OpenRead(source, path); }
        catch (Exception error) { return Task.FromException<byte[]>(error); }
        return Run(graphicReaders, token => {
            using var stream = open();
            var bytes = new byte[checked((int)stream.Length)];
            for (int offset = 0; offset < bytes.Length;)
            {
                token.ThrowIfCancellationRequested();
                int count = stream.Read(bytes, offset, Math.Min(bytes.Length - offset, 65536));
                if (count == 0) throw new EndOfStreamException(path);
                offset += count;
            }
            return bytes;
        });
    }

    internal void Prepare(AudioCatalog audio)
    {
        RequireMainThread();
        preparing = true;
        var pending = new List<(ResourceId, Graphic, Task<byte[]>)>();
        foreach (var entry in declarations)
        {
            var graphic = entry.Value;
            if (graphic.Resolved) continue;
            if (host == null) throw new InvalidOperationException("A graphics host is required for " + entry.Key);
            pending.Add((entry.Key, graphic, ReadGraphic(graphic.Source, graphic.Path)));
        }
        uploads = pending.ToArray();
        reads = Task.WhenAll(Array.ConvertAll(uploads, entry => entry.Read));
        audio.Prepare(this, host);
    }
    internal void WaitForReads()
    {
        try { reads.GetAwaiter().GetResult(); }
        catch { /* TryPublish reports the failed declaration with its ID and path. */ }
    }
    internal bool TryPublish()
    {
        RequireMainThread();
        if (!reads.IsCompleted) return false;
        foreach (var entry in uploads)
        {
            try
            {
                entry.Graphic.Value = host.Upload(entry.Id, entry.Read.GetAwaiter().GetResult()) ??
                    throw new InvalidOperationException("Decoder returned no asset.");
                entry.Graphic.Resolved = true;
            }
            catch (Exception error) { throw new InvalidOperationException($"Cannot publish {entry.Id} from {entry.Graphic.Source}/{entry.Graphic.Path}.", error); }
        }
        foreach (var id in precursors) Resolve(id);
        precursors.Clear();
        uploads = null; reads = null;
        return true;
    }

    void ProbablyOverhaul.Unity.Visuals.ISpriteLayerSource.Prepare(ResourceId id)
    {
        RequireMainThread();
        if (preparing || id.Kind != "sprite") throw new InvalidOperationException("Declare sprite layers during registration.");
        precursors.Add(id);
    }
    ProbablyOverhaul.Unity.Visuals.RenderLayerContent ProbablyOverhaul.Unity.Visuals.ISpriteLayerSource.GetLayer(ResourceId id)
    {
        var sprite = GetSprite(id);
        if (sprite == null) return default;
        var pixels = sprite.textureRect;
        var offset = sprite.textureRectOffset;
        var size = sprite.rect.size;
        var texture = sprite.texture;
        var uv = new Rect(pixels.x / texture.width, pixels.y / texture.height, pixels.width / texture.width, pixels.height / texture.height);
        var bounds = new Rect(offset.x / size.x, offset.y / size.y, pixels.width / size.x, pixels.height / size.y);
        return new ProbablyOverhaul.Unity.Visuals.RenderLayerContent(texture, bounds, uv: uv);
    }
    internal object Resolve(ResourceId id)
    {
        RequireMainThread();
        if (declarations.TryGetValue(id, out var entry))
            return entry.Resolved ? entry.Value : throw new InvalidOperationException("Asset is not published: " + id);
        if (!native.TryGetValue(id, out var value)) native[id] = value = host?.FindGraphic(id);
        return value;
    }
    public Sprite GetSprite(ResourceId id) => id.Kind == "sprite" ? (Sprite)Resolve(id) : throw new ArgumentException("Expected a sprite ID.");
    public Texture2D GetTexture(ResourceId id) => id.Kind == "texture" ? (Texture2D)Resolve(id) : throw new ArgumentException("Expected a texture ID.");
    internal void UpdateSounds() => host?.UpdateSounds();

    public void Dispose()
    {
        if (disposed) return;
        RequireMainThread();
        disposed = true;
        lifetime.Cancel();
        host?.Dispose();
        declarations.Clear(); files.Clear(); native.Clear(); precursors.Clear();
        if (reads != null) _ = reads.ContinueWith(task => { _ = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        reads = null; uploads = null;
        lifetime.Dispose();
    }
}

public sealed class AssetWriter : ContentContext
{
    internal AssetWriter(ContentContext scope) : base(scope) { }
    private void Set(ResourceId id, string kind, string path, object value)
    {
        RequireActive();
        Assets.Set(id, kind, Source, path, value);
        Record(id, id, "Asset", true);
    }
    public void RegisterSprite(ResourceId id, string path) => Set(id, "sprite", path, null);
    public void RegisterTexture(ResourceId id, string path) => Set(id, "texture", path, null);
    public void RegisterSprite(ResourceId id, Sprite sprite) => Set(id, "sprite", null, sprite ?? throw new ArgumentNullException(nameof(sprite)));
    public void RegisterTexture(ResourceId id, Texture2D texture) => Set(id, "texture", null, texture ?? throw new ArgumentNullException(nameof(texture)));

    /// <summary>Bind a data resource to a file relative to the contributing package root.</summary>
    public void RegisterFile(ResourceId id, string path)
    {
        RequireActive();
        Assets.SetFile(id, Source, path);
        Record(id, id, "Asset", true);
    }
}
