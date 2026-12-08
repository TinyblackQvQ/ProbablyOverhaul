using System;
using System.Collections.Generic;
using System.Threading;
using System.IO;
using System.Threading.Tasks;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Runtime;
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

public class AssetCatalog : IDisposable, ProbablyOverhaul.Unity.Visuals.ISpriteLayerSource
{
    private sealed class Graphic
    {
        internal object Value;
        internal string Source, Path;
        internal bool Resolved;
    }

    private readonly Dictionary<ResourceId, Graphic> declarations = new();
    private readonly Dictionary<ResourceId, (ResourceId Target, string Source)> aliases = new();
    private readonly Dictionary<ResourceId, Func<Stream>> files = new();
    private readonly Dictionary<ResourceId, string> fileSources = new();
    private readonly Dictionary<ResourceId, object> native = new();
    private readonly List<ResourceId> precursors = new();
    private sealed class WorkQueue
    {
        private readonly object gate = new();
        private readonly Queue<(Action<CancellationToken> Run, Action Cancel)> pending = new();
        private readonly int maxWorkers;
        private readonly Action onDrained;
        private int activeWorkers;
        private bool closed;

        internal WorkQueue(int maxWorkers, Action onDrained)
        {
            this.maxWorkers = maxWorkers;
            this.onDrained = onDrained;
        }

        internal bool HasActiveWorkers { get { lock (gate) return activeWorkers > 0; } }

        internal void Enqueue(Action<CancellationToken> run, Action cancel)
        {
            bool runInline = false;
            bool startWorker = false;
            lock (gate)
            {
                if (closed) { cancel(); return; }
                pending.Enqueue((run, cancel));
                if (activeWorkers < maxWorkers)
                {
                    activeWorkers++;
                    startWorker = true;
                }
            }
            if (!startWorker) return;
            if (!BackgroundWork.TryRun(Drain))
            {
                runInline = true;
            }
            if (runInline) Drain(CancellationToken.None);
        }

        private void Drain(CancellationToken hostToken)
        {
            try
            {
                while (true)
                {
                    (Action<CancellationToken> Run, Action Cancel) item;
                    lock (gate)
                    {
                        if (pending.Count == 0) return;
                        item = pending.Dequeue();
                        if (closed || hostToken.IsCancellationRequested)
                        {
                            item.Cancel();
                            continue;
                        }
                    }
                    try { item.Run(hostToken); }
                    catch { item.Cancel(); }
                }
            }
            finally
            {
                bool notify;
                lock (gate)
                {
                    activeWorkers--;
                    notify = closed && activeWorkers == 0;
                }
                if (notify) onDrained();
            }
        }

        internal void Close()
        {
            List<Action> toCancel = null;
            bool notify;
            lock (gate)
            {
                if (closed) return;
                closed = true;
                if (pending.Count > 0)
                {
                    toCancel = new List<Action>(pending.Count);
                    while (pending.Count > 0) toCancel.Add(pending.Dequeue().Cancel);
                }
                notify = activeWorkers == 0;
            }
            if (toCancel != null)
                foreach (var cancel in toCancel) cancel();
            if (notify) onDrained();
        }
    }

    private readonly object lifetimeGate = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly WorkQueue graphicReaders, soundReaders;
    private readonly int mainThread = Environment.CurrentManagedThreadId;
    private readonly IAssetHost host;
    private readonly IReadOnlyDictionary<string, string> packageRoots;
    private (ResourceId Id, Graphic Graphic, Task<byte[]> Read)[] uploads;
    private Task reads;
    private bool disposed, preparing, lifetimeDisposed;
    internal AssetCatalog(IAssetHost host = null, IReadOnlyDictionary<string, string> packageRoots = null)
    {
        this.host = host;
        this.packageRoots = packageRoots;
        graphicReaders = new WorkQueue(4, TryDisposeLifetime);
        soundReaders = new WorkQueue(2, TryDisposeLifetime);
    }

    private void TryDisposeLifetime()
    {
        lock (lifetimeGate)
        {
            if (lifetimeDisposed || !disposed || graphicReaders.HasActiveWorkers || soundReaders.HasActiveWorkers) return;
            lifetimeDisposed = true;
            lifetime.Dispose();
        }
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
        aliases.Remove(id);
        declarations[id] = new Graphic { Value = value, Source = source, Path = path, Resolved = value != null };
    }

    internal void SetFile(ResourceId id, string source, string path)
    {
        if (id.Kind != "data") throw new ArgumentException("Expected a data ID.", nameof(id));
        CheckPath(path);
        aliases.Remove(id);
        if (host != null) files[id] = host.OpenRead(source, path);
        else if (packageRoots != null && packageRoots.TryGetValue(source, out string directory))
            files[id] = UnityAssetHost.OpenLocal(directory, path);
        else throw new InvalidOperationException("No package host for asset contributor " + source);
        fileSources[id] = source;
    }

    internal void SetAlias(ResourceId alias, ResourceId target, string source)
    {
        if (alias.Kind is not ("sprite" or "texture" or "data"))
            throw new ArgumentException("Unsupported asset kind for alias: " + alias.Kind, nameof(alias));
        if (alias.Kind != target.Kind)
            throw new ArgumentException($"Alias kind '{alias.Kind}' must match target kind '{target.Kind}'.", nameof(target));
        if (alias.Equals(target))
            throw new ArgumentException("An asset alias cannot target itself.", nameof(target));
        // Validate eagerly against existing alias chain to catch immediate cycles during registration.
        var cursor = target;
        var seen = new HashSet<ResourceId> { alias };
        while (aliases.TryGetValue(cursor, out var next))
        {
            if (!seen.Add(next.Target))
                throw new InvalidOperationException("Cyclic asset alias involving " + alias);
            cursor = next.Target;
        }
        declarations.Remove(alias);
        files.Remove(alias);
        fileSources.Remove(alias);
        aliases[alias] = (target, source);
    }

    private ResourceId FollowAlias(ResourceId id)
    {
        if (aliases.Count == 0 || !aliases.TryGetValue(id, out var entry)) return id;
        var cursor = entry.Target;
        int steps = 0;
        while (aliases.TryGetValue(cursor, out entry))
        {
            if (++steps > aliases.Count || cursor.Equals(id))
                throw new InvalidOperationException("Cyclic asset alias involving " + id);
            cursor = entry.Target;
        }
        return cursor;
    }

    public bool IsRegistered(ResourceId id) =>
        declarations.ContainsKey(id) || files.ContainsKey(id) || aliases.ContainsKey(id);

    public bool TryGetSource(ResourceId id, out string source)
    {
        if (declarations.TryGetValue(id, out var graphic)) { source = graphic.Source; return true; }
        if (fileSources.TryGetValue(id, out source)) return true;
        if (aliases.TryGetValue(id, out var alias)) { source = alias.Source; return true; }
        source = null;
        return false;
    }

    public bool TryGetAliasTarget(ResourceId id, out ResourceId target)
    {
        if (aliases.TryGetValue(id, out var alias)) { target = alias.Target; return true; }
        target = default;
        return false;
    }

    /// <summary>Open a registered data file on demand. The caller owns the stream.</summary>
    public Stream OpenRead(ResourceId id)
    {
        RequireMainThread();
        if (id.Kind != "data") throw new ArgumentException("Expected a data ID.", nameof(id));
        var target = FollowAlias(id);
        return files.TryGetValue(target, out var open) ? open() : throw new KeyNotFoundException("Unregistered data file: " + id);
    }

    internal Task<T> RunSound<T>(Func<CancellationToken, T> work) => Run(soundReaders, work);

    private Task<T> Run<T>(WorkQueue queue, Func<CancellationToken, T> work)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken catalogToken;
        lock (lifetimeGate)
        {
            if (disposed) { tcs.TrySetCanceled(); return tcs.Task; }
            catalogToken = lifetime.Token;
        }
        queue.Enqueue(hostToken =>
        {
            CancellationTokenSource linked = null;
            try
            {
                CancellationToken token = hostToken.CanBeCanceled
                    ? (linked = CancellationTokenSource.CreateLinkedTokenSource(catalogToken, hostToken)).Token
                    : catalogToken;
                token.ThrowIfCancellationRequested();
                var value = work(token);
                lock (lifetimeGate)
                {
                    if (disposed || token.IsCancellationRequested) tcs.TrySetCanceled();
                    else tcs.TrySetResult(value);
                }
            }
            catch (OperationCanceledException)
            {
                tcs.TrySetCanceled();
            }
            catch (Exception error)
            {
                lock (lifetimeGate)
                {
                    if (disposed) tcs.TrySetCanceled();
                    else tcs.TrySetException(error);
                }
            }
            finally { linked?.Dispose(); }
        }, () => tcs.TrySetCanceled());
        return tcs.Task;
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
        var target = FollowAlias(id);
        if (declarations.TryGetValue(target, out var entry))
            return entry.Resolved ? entry.Value : throw new InvalidOperationException("Asset is not published: " + target);
        if (!native.TryGetValue(target, out var value)) native[target] = value = host?.FindGraphic(target);
        return value;
    }
    public Sprite GetSprite(ResourceId id) => id.Kind == "sprite" ? (Sprite)Resolve(id) : throw new ArgumentException("Expected a sprite ID.");
    public Texture2D GetTexture(ResourceId id) => id.Kind == "texture" ? (Texture2D)Resolve(id) : throw new ArgumentException("Expected a texture ID.");
    internal void UpdateSounds() => host?.UpdateSounds();

    public void Dispose()
    {
        if (disposed) return;
        RequireMainThread();
        lock (lifetimeGate)
        {
            disposed = true;
            lifetime.Cancel();
            if (reads != null && reads.IsFaulted) _ = reads.Exception;
            if (uploads != null)
                foreach (var entry in uploads)
                    if (entry.Read.IsFaulted) _ = entry.Read.Exception;
        }
        graphicReaders.Close();
        soundReaders.Close();
        host?.Dispose();
        declarations.Clear(); aliases.Clear(); files.Clear(); fileSources.Clear(); native.Clear(); precursors.Clear();
        reads = null; uploads = null;
        TryDisposeLifetime();
    }
}
