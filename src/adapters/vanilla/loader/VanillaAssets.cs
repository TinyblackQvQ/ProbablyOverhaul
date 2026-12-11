using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using UnityEngine;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal sealed class VanillaAssets : UnityAssetHost
{
    private readonly Dictionary<string, LoadedMod> mods = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> contributors = new(StringComparer.Ordinal);
    private readonly Dictionary<ContentMod, string> moduleOwners = new();
    private readonly Dictionary<ResourceId, AudioCue> soundCache = new();
    private Dictionary<string,Sprite> summarySprites;

    private Sprite SummarySprite(string name)
    {
        if (name.StartsWith("perk/",StringComparison.Ordinal))
            return StartingPerkIconLoader.perkIcons.TryGetValue(name.Substring(5),out var perkArt) ? perkArt : null;
        // UI illustrations are embedded in scene and prefab assets, outside the inventory atlases.
        // Build this small index on first opening a summary. Native assets stay owned by Unity.
        if (summarySprites == null)
        {
            summarySprites = new Dictionary<string,Sprite>(StringComparer.Ordinal);
            foreach (var sprite in UnityEngine.Resources.FindObjectsOfTypeAll<Sprite>())
                if (sprite && (sprite.name.StartsWith("icons_",StringComparison.Ordinal) ||
                    sprite.name.StartsWith("gen_button_2x_",StringComparison.Ordinal) ||
                    sprite.name is "panel" or "seperator" or "confirmation_dialog_2x" or "wall" or "blue_button_2x" or "perk_slot_normal"))
                    summarySprites.TryAdd(sprite.name,sprite);
        }
        return summarySprites.TryGetValue(name,out var value) ? value : null;
    }

    // The native loader fires once per LoadedMod and may outlive this host.
    private static readonly ConditionalWeakTable<LoadedMod, object> finished = new();
    private readonly List<(ResourceId Id, LoadedMod Mod, DeferredSound Sound)> waiting = new();

    internal bool TryGetModIdForModule(ContentMod module, out string modId)
    {
        modId = null;
        return module != null && moduleOwners.TryGetValue(module, out modId);
    }

    internal bool TryGetModIdForSource(string source, out string modId) =>
        contributors.TryGetValue(source ?? "", out modId);

    internal VanillaAssets(Action<Exception> report) : base(report)
    {
        BindContributor(ResourceId.VanillaSource, InstalledGameContent.ModId);
        ModHook.OnModAssetsLoaded += OnLoaded;
    }
    internal void BindModule(ContentMod module, string manifest)
    {
        if (module != null && !string.IsNullOrEmpty(manifest))
            moduleOwners[module] = manifest;
    }

    internal void BindContributor(string source, string manifest)
    {
        if (contributors.TryGetValue(source, out var previous) && previous != manifest)
            throw new InvalidOperationException($"Asset source {source} belongs to both {previous} and {manifest}.");
        contributors[source] = manifest;
    }
    internal void Index(I18n.I18n texts, IEnumerable<ContentMod> content)
    {
        var enabled = ModLoader.Mods.Where(mod => mod.IsEnabled);
        VanillaModIds.BindInstalled(enabled.Select(mod => mod.Manifest.ID), content.Select(mod => mod.Source),
            contributors, msg => Debug.LogWarning("[ProbablyOverhaul] " + msg));
        var manifests = new HashSet<string>(contributors.Values, StringComparer.Ordinal);
        foreach (var mod in enabled)
            if (manifests.Contains(mod.Manifest.ID)) mods.Add(mod.Manifest.ID, mod);

        foreach (var owner in contributors)
            if (owner.Value != InstalledGameContent.ModId && mods.TryGetValue(owner.Value, out var mod))
                VanillaModIds.ImportTexts(mod, owner.Key, texts);
    }
    private static void OnLoaded(LoadedMod mod) => finished.GetOrCreateValue(mod);

    public override Func<Stream> OpenRead(string source, string relativePath)
    {
        if (!contributors.TryGetValue(source, out var manifest))
            throw new InvalidOperationException("No installed Mod owns asset source " + source);
        if (!mods.TryGetValue(manifest, out var mod)) throw new InvalidOperationException("Missing asset owner " + manifest);
        return OpenPackageFile(mod.FolderPath, mod.Manifest.ActiveBuild?.Folder, relativePath);
    }

    internal static Func<Stream> OpenPackageFile(string root, string build, string relativePath)
    {
        var common = OpenLocal(root, relativePath);
        if (string.IsNullOrEmpty(build)) return common;
        var specific = OpenLocal(root, Path.Combine(build, relativePath));
        return () =>
        {
            try { return specific(); }
            catch (FileNotFoundException) { return common(); }
            catch (DirectoryNotFoundException) { return common(); }
        };
    }
    public override object FindGraphic(ResourceId id)
    {
        if (id.Source == ResourceId.VanillaSource)
        {
            if (id.Kind == "texture") return UnityEngine.Resources.Load<Texture2D>(id.Id);
            if (id.Kind == "sprite" && id.Id.StartsWith("summary/",StringComparison.Ordinal)) return SummarySprite(id.Id.Substring(8));
            if (NativeShopSprites.TryPortrait(id, out var portrait)) return SpriteDict.Instance?.spriteDictionary.TryGetValue(portrait, out var visitor) == true ? visitor : null;
            const string modSpritePrefix = "mod_sprite/";
            if (id.Kind == "sprite" && id.Id.StartsWith(modSpritePrefix, StringComparison.Ordinal))
            {
                string rest = id.Id.Substring(modSpritePrefix.Length);
                int sep = rest.IndexOf('/');
                if (sep > 0 && sep < rest.Length - 1)
                    return new VanillaGunModSourceAdapter().FindSprite(null, rest.Substring(0, sep), rest.Substring(sep + 1));
            }
            if (NativeShopSprites.TryResolve(id, out var itemAtlas, out var itemSprite)) return RenderHandler.TryLoadFromAtlas(itemAtlas, itemSprite);
            int split = id.Id.LastIndexOf('/');
            if (split < 1) return null;
            string atlas = id.Id.Substring(0, split), name = id.Id.Substring(split + 1);
            if (atlas == "portraits") return SpriteDict.Instance?.spriteDictionary.TryGetValue(name, out var face) == true ? face : null;
            return RenderHandler.TryLoadFromAtlas(atlas, name);
        }
        if (!contributors.TryGetValue(id.Source, out var raw) || !mods.TryGetValue(raw, out var mod)) return null;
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
            if (!contributors.TryGetValue(id.Source, out var raw) || !mods.TryGetValue(raw, out var mod)) return null;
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
        summarySprites?.Clear(); waiting.Clear(); mods.Clear(); soundCache.Clear(); contributors.Clear(); moduleOwners.Clear();
    }
}
