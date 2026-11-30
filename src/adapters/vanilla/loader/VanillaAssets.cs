using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Resources;
using UnityEngine;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal sealed class VanillaAssets : UnityAssetHost
{
    private readonly Dictionary<string, LoadedMod> mods = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> contributors = new(StringComparer.Ordinal);
    private readonly Dictionary<ResourceId, AudioCue> soundCache = new();
    // The native loader fires once per LoadedMod and may outlive this host.
    private static readonly ConditionalWeakTable<LoadedMod, object> finished = new();
    private readonly List<(ResourceId Id, LoadedMod Mod, DeferredSound Sound)> waiting = new();
    internal VanillaModIds Ids { get; private set; }

    internal VanillaAssets(Action<Exception> report) : base(report)
    {
        ModHook.OnModAssetsLoaded += OnLoaded;
    }
    internal void BindContributor(string source, string manifest)
    {
        if (contributors.TryGetValue(source, out var previous) && previous != manifest)
            throw new InvalidOperationException($"Asset source {source} belongs to both {previous} and {manifest}.");
        contributors[source] = manifest;
    }
    internal void Index(I18n.I18n texts)
    {
        foreach (var mod in ModLoader.Mods)
            if (mod.IsEnabled) mods.Add(mod.Manifest.ID, mod);
        Ids = new VanillaModIds(mods.Keys, msg => Debug.LogWarning("[ProbablyOverhaul] " + msg));
        foreach (var mod in mods.Values) Ids.ImportTexts(mod, texts);
        if (mods.TryGetValue(InstalledGameContent.ModId, out var bundled))
        {
            var catalog = texts.ForSource(ResourceId.VanillaSource);
            foreach (var locale in bundled.Localization)
                catalog.Register(locale.Key, locale.Value);
        }
    }
    private static void OnLoaded(LoadedMod mod) => finished.GetOrCreateValue(mod);

    public override Func<Stream> OpenRead(string source, string relativePath)
    {
        if (!contributors.TryGetValue(source, out var manifest) && !Ids.TryManifest(source, out manifest))
            throw new InvalidOperationException("No installed Mod owns asset source " + source);
        if (!mods.TryGetValue(manifest, out var mod)) throw new InvalidOperationException("Missing asset owner " + manifest);
        return OpenLocal(mod.FolderPath, relativePath);
    }
    public override object FindGraphic(ResourceId id)
    {
        if (id.Source == ResourceId.VanillaSource)
        {
            if (id.Kind == "texture") return UnityEngine.Resources.Load<Texture2D>(id.Id);
            if (NativeShopSprites.TryPortrait(id, out var portrait)) return SpriteDict.Instance?.spriteDictionary.TryGetValue(portrait, out var visitor) == true ? visitor : null;
            if (NativeShopSprites.TryResolve(id, out var itemAtlas, out var itemSprite)) return RenderHandler.TryLoadFromAtlas(itemAtlas, itemSprite);
            int split = id.Id.LastIndexOf('/');
            if (split < 1) return null;
            string atlas = id.Id.Substring(0, split), name = id.Id.Substring(split + 1);
            if (atlas == "portraits") return SpriteDict.Instance?.spriteDictionary.TryGetValue(name, out var face) == true ? face : null;
            return RenderHandler.TryLoadFromAtlas(atlas, name);
        }
        if (!Ids.TryManifest(id.Source, out var raw) || !mods.TryGetValue(raw, out var mod)) return null;
        if (id.Kind == "texture") return mod.Textures.TryGetValue(id.Id, out var tex) ? tex : null;
        if (id.Id.StartsWith("Paper/", StringComparison.Ordinal)) return mod.PaperSprites.TryGetValue(id.Id.Substring(6), out var paper) ? paper : null;
        return mod.Sprites.TryGetValue(id.Id, out var sprite) ? sprite : null;
    }
    public override AudioCue FindSound(ResourceId id)
    {
        if (id.Kind != "sound") return null;
        if (soundCache.TryGetValue(id, out var cue)) return cue;
        if (id.Source == ResourceId.VanillaSource)
        {
            var directory = AudioManager.Exists ? AudioManager.Instance.audioDirectory : null;
            if (directory == null || !directory.HasAudioClip(id.Id)) return null;
            cue = new AudioCue(directory.GetAudioClip(id.Id));
        }
        else
        {
            if (!Ids.TryManifest(id.Source, out var raw) || !mods.TryGetValue(raw, out var mod)) return null;
            if (mod.Sounds.TryGetValue(id.Id, out var clip)) cue = new AudioCue(clip);
            else
            {
                var sound = new DeferredSound();
                cue = AudioCue.FromDeferred(sound);
                if (finished.TryGetValue(mod, out _)) Fail(sound, new InvalidDataException("Missing native sound: " + id));
                else waiting.Add((id, mod, sound));
            }
        }
        soundCache.Add(id, cue);
        return cue;
    }
    public override void UpdateSounds()
    {
        for (int i = waiting.Count - 1; i >= 0; i--)
        {
            var entry = waiting[i];
            if (entry.Mod.Sounds.TryGetValue(entry.Id.Id, out var clip)) entry.Sound.Complete(new AudioCue(clip));
            else if (finished.TryGetValue(entry.Mod, out _)) Fail(entry.Sound, new InvalidDataException("Missing native sound: " + entry.Id));
            else continue;
            waiting.RemoveAt(i);
        }
        base.UpdateSounds();
    }
    public override void Dispose()
    {
        ModHook.OnModAssetsLoaded -= OnLoaded;
        foreach (var entry in waiting) entry.Sound.Fail();
        base.Dispose();
        waiting.Clear(); mods.Clear(); soundCache.Clear(); contributors.Clear();
    }
}
