using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Localization.Settings;

namespace ProbablyOverhaul.I18n.Native;

/// <summary>Compatibility body for ModHelper.GetLocalized, separate from the new localization core.</summary>
public static class LegacyModText
{
    private static readonly Dictionary<string, LoadedMod> mods = new Dictionary<string, LoadedMod>(StringComparer.Ordinal);
    private static readonly HashSet<string> warnings =
        (HashSet<string>)AccessTools.Field(typeof(ModHelper), "warnedLocalizationKeys").GetValue(null);

    internal static void ReplaceRegistry(IEnumerable<LoadedMod> loaded)
    {
        mods.Clear();
        foreach (var mod in loaded) Register(mod);
    }
    internal static void Register(LoadedMod mod)
    {
        if (!mods.ContainsKey(mod.Manifest.ID)) mods.Add(mod.Manifest.ID, mod);
    }
    internal static void ClearRegistry() => mods.Clear();

    public static string GetLocalized(string modId, string key, params object[] args)
    {
        // Membership is supplied at registry boundaries; live dictionary edits remain immediately visible.
        LoadedMod mod = null;
        if (modId != null) mods.TryGetValue(modId, out mod);
        string text = null;
        if (mod != null)
        {
            var locale = LocalizationSettings.SelectedLocale;
            string code = locale != null ? locale.Identifier.Code : "en";
            if (mod.Localization.TryGetValue(code, out var current) && current.TryGetValue(key, out var selected)) text = selected;
            else if (mod.Localization.TryGetValue("en", out var fallback) && fallback.TryGetValue(key, out var english)) text = english;
        }
        if (text == null)
        {
            if (warnings.Add(modId + ":" + key))
                Debug.LogWarning("[ModHelper] Localization key '" + key + "' not found for mod '" + modId + "' (current locale or en). Returning the key itself.");
            return key;
        }
        if (args != null && args.Length != 0)
        {
            try { return string.Format(text, args); }
            catch (FormatException)
            {
                if (warnings.Add(modId + ":" + key + ":format"))
                    Debug.LogWarning("[ModHelper] Localization entry '" + key + "' in mod '" + modId + "' is not a valid format string.");
                return text;
            }
        }
        return text;
    }
}
