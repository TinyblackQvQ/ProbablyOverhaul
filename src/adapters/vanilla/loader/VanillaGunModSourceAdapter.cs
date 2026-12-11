using System;
using System.Collections.Generic;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using UnityEngine;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>Bridges Unity <c>Resources</c> and <c>ModLoader</c> metadata/sprites into <see cref="IGunModEnvironment"/>.</summary>
public class VanillaGunModSourceAdapter : IGunModEnvironment
{
    public string ModsRootPath => ModLoader.ModsPath;

    public IReadOnlyList<GunModLoadedMod> LoadedMods
    {
        get
        {
            var raw = ModLoader.Mods;
            if (raw == null || raw.Count == 0) return Array.Empty<GunModLoadedMod>();
            var list = new List<GunModLoadedMod>(raw.Count);
            for (int i = 0; i < raw.Count; i++)
            {
                var mod = raw[i];
                if (mod?.Manifest == null || !mod.IsEnabled || string.IsNullOrEmpty(mod.Manifest.ID)) continue;
                var capturedMod = mod;
                var folders = ModLoader.AssetFolders(capturedMod, GunModPlacementCodec.FolderName);
                list.Add(new GunModLoadedMod(
                    capturedMod.Manifest.ID,
                    capturedMod.Manifest.Name ?? capturedMod.Manifest.ID,
                    capturedMod.FolderPath,
                    capturedMod.Source == 0,
                    capturedMod.Manifest.ActiveBuildKey,
                    folders,
                    file => ModLoader.IsReplacedByBuild(capturedMod, file, ".json")));
            }
            return list;
        }
    }

    public string LoadVanillaJson()
    {
        var asset = UnityEngine.Resources.Load<TextAsset>(GunModPlacementCodec.VanillaResourcePath);
        return asset != null ? asset.text : null;
    }

    public Sprite FindSprite(string atlas, string spriteMod, string sprite)
    {
        if (string.IsNullOrEmpty(sprite)) return null;
        if (!string.IsNullOrEmpty(spriteMod))
        {
            var mods = ModLoader.Mods;
            if (mods == null) return null;
            for (int i = 0; i < mods.Count; i++)
            {
                var mod = mods[i];
                if (mod?.Manifest != null && string.Equals(mod.Manifest.ID, spriteMod, StringComparison.Ordinal))
                    return mod.Sprites != null && mod.Sprites.TryGetValue(sprite, out var found) ? found : null;
            }
            return null;
        }
        string targetAtlas = string.IsNullOrEmpty(atlas) ? GunModPlacementCodec.DefaultAtlas : atlas;
        return RenderHandler.TryLoadFromAtlas(targetAtlas, sprite);
    }

    public bool TryDescribeSprite(ResourceId spriteId, out string atlas, out string spriteMod, out string sprite)
    {
        if (GunModPlacementCodec.TryParseSpriteResourceId(spriteId, out atlas, out spriteMod, out sprite))
            return true;
        if (NativeShopSprites.TryResolve(spriteId, out string resolvedAtlas, out string resolvedSprite))
        {
            atlas = string.Equals(resolvedAtlas, GunModPlacementCodec.DefaultAtlas, StringComparison.Ordinal) ? string.Empty : resolvedAtlas;
            spriteMod = string.Empty;
            sprite = resolvedSprite;
            return true;
        }
        atlas = string.Empty;
        spriteMod = string.Empty;
        sprite = string.Empty;
        return false;
    }

    public IReadOnlyList<(string Key, Sprite Sprite)> EnumerateSprites()
    {
        var results = new List<(string Key, Sprite Sprite)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        AddAtlas(GunModPlacementCodec.DefaultAtlas, prefix: string.Empty);
        AddAtlas("Items/items_mod2", prefix: "Items/items_mod2:");
        var mods = ModLoader.Mods;
        if (mods != null)
        {
            for (int i = 0; i < mods.Count; i++)
            {
                var mod = mods[i];
                if (mod?.Manifest == null || !mod.IsEnabled || string.IsNullOrEmpty(mod.Manifest.ID) || mod.Sprites == null) continue;
                foreach (var pair in mod.Sprites)
                {
                    if (pair.Value == null) continue;
                    string key = mod.Manifest.ID + ":" + pair.Key;
                    if (seen.Add(key)) results.Add((key, pair.Value));
                }
            }
        }
        results.Sort(static (a, b) => string.CompareOrdinal(a.Key, b.Key));
        return results;

        void AddAtlas(string atlas, string prefix)
        {
            var sprites = UnityEngine.Resources.LoadAll<Sprite>(atlas);
            if (sprites == null) return;
            for (int i = 0; i < sprites.Length; i++)
            {
                var s = sprites[i];
                if (s == null) continue;
                string key = prefix + s.name;
                if (seen.Add(key)) results.Add((key, s));
            }
        }
    }
}
