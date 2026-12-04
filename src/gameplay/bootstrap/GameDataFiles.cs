using System;
using System.Collections.Generic;
using System.IO;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Gameplay;

internal static class GameDataFiles
{
    internal static readonly ResourceId NativeTextMap = Id("i18n/vanilla_map");
    internal static readonly ResourceId ItemSounds = Id("audio/item_sounds");
    private static readonly Dictionary<string, ResourceId> localeFiles = new(StringComparer.Ordinal);
    private static readonly string[] locales = { "en", "de", "es", "fr", "it", "ja", "ko", "pl", "ptBR", "ru", "zh-CN" };

    static GameDataFiles()
    {
        foreach (string locale in locales)
        {
            string code = I18n.I18n.NormalizeLocale(locale);
            localeFiles.Add(code, Id("i18n/" + code));
        }
    }

    private static ResourceId Id(string name) => new(ResourceId.VanillaSource, "data", name);

    internal static AssetCatalog LocalCatalog() => new(packageRoots: new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [ResourceId.VanillaSource] = Path.GetDirectoryName(typeof(GameDataFiles).Assembly.Location)
    });

    internal static void Declare(Action<ResourceId, string> register)
    {
        register(NativeTextMap, "assets/i18n/vanilla-map.tsv");
        register(ItemSounds, "assets/audio/item-sounds.tsv");
        foreach (string locale in locales)
            register(localeFiles[I18n.I18n.NormalizeLocale(locale)], "assets/i18n/" + locale + ".csv");
    }

    internal static AssetCatalog Standalone()
    {
        var assets = LocalCatalog();
        Declare((id, path) => assets.SetFile(id, ResourceId.VanillaSource, path));
        return assets;
    }

    internal static void ImportUiText(string code, AssetCatalog assets, TextCatalog texts)
    {
        if (!localeFiles.TryGetValue(code, out var file)) return;
        using var reader = new StreamReader(assets.OpenRead(file));
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.ReadLine() is string line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            int comma = line.IndexOf(',');
            if (comma < 1) throw new InvalidDataException("Invalid text entry in " + file + ": " + line);
            string key = line.Substring(0, comma).Trim();
            if (texts.TryGetExact(code, key, out var localized) && !string.IsNullOrEmpty(localized)) continue;
            string value = line.Substring(comma + 1).Trim();
            if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
                value = value.Substring(1, value.Length - 2).Replace("\"\"", "\"");
            entries.Add(key, value.Replace("\\n", "\n"));
        }
        texts.Register(code, entries);
    }
}
