using System;
using System.Linq;
using ProbablyOverhaul.Adapters.Vanilla;
using System.Collections.Generic;
using System.Reflection.Emit;
using ProbablyOverhaul.Resources;
using HarmonyLib;
using ProbablyOverhaul.Unity;

namespace ProbablyOverhaul.I18n.Native;

/// <summary>Explicit game adapter. The core has no dependency on this assembly, Harmony or Unity.</summary>
public sealed class GameI18n : IDisposable
{
    public const string PatchId = "tinyblack.ao.original-design.i18n";
    private static GameI18n active;
    private readonly Harmony harmony = new Harmony(PatchId);
    private readonly I18n texts;
    private readonly VanillaLocalizationSource vanilla;
    private bool attached;

    public GameI18n(I18n texts)
    {
        this.texts = texts ?? throw new ArgumentNullException(nameof(texts));
        vanilla = new VanillaLocalizationSource(texts);
    }

    /// <summary>Attach input and legacy-query boundaries. Does not initialize Unity localization.</summary>
    public void Attach()
    {
        if (attached) return;
        if (active != null) throw new InvalidOperationException("Another i18n game adapter is attached.");
        active = this;
        attached = true;
        try
        {
            harmony.Patch(AccessTools.Method(typeof(ModHelper), nameof(ModHelper.GetLocalized)),
                transpiler: new HarmonyMethod(typeof(GameI18n), nameof(ReplaceModQuery)));
            ModHook.OnModAssetsLoaded += ImportMod;
            ModLoader.OnTrustRefreshed += RefreshRegistry;
            RefreshRegistry();
            foreach (var mod in ModLoader.Mods) ImportMod(mod);
        }
        catch { Dispose(); throw; }
    }

    /// <summary>Invoke from game startup after constructing the core and attaching inputs.</summary>
    public void FollowGameLocale() => vanilla.FollowGameLocale();

    public void ImportMod(LoadedMod mod)
    {
        LegacyModText.Register(mod);
        var ids = new VanillaModIds(ModLoader.Mods.Where(entry => entry.IsEnabled || ReferenceEquals(entry, mod))
            .Select(entry => entry.Manifest.ID).Append(mod.Manifest.ID), message => UnityEngine.Debug.LogWarning(message));
        ids.ImportTexts(mod, texts, replace: true);
    }

    /// <summary>Registry lifecycle boundary; the future loader integration also calls this after membership edits.</summary>
    public void RefreshRegistry() => LegacyModText.ReplaceRegistry(ModLoader.Mods);

    /// <summary>Bind a new item/resource field to a known vanilla table entry.</summary>
    public TextRef BindVanilla(ResourceId resource, string field, string table, string key) =>
        vanilla.BindVanilla(resource, field, table, key);

    private static IEnumerable<CodeInstruction> ReplaceModQuery(IEnumerable<CodeInstruction> unused)
    {
        return new[] {
            new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldarg_2),
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(LegacyModText), nameof(LegacyModText.GetLocalized))),
            new CodeInstruction(OpCodes.Ret)
        };
    }

    public void Dispose()
    {
        vanilla.Dispose();
        if (attached)
        {
            ModHook.OnModAssetsLoaded -= ImportMod;
            ModLoader.OnTrustRefreshed -= RefreshRegistry;
            harmony.UnpatchAll(PatchId);
            LegacyModText.ClearRegistry();
            attached = false;
        }
        if (ReferenceEquals(active, this)) active = null;
    }
}
