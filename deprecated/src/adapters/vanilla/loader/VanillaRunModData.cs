using System;
using System.Collections.Generic;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>Backs REV13's ModHelper data methods with the store in the selected PO run.</summary>
internal sealed class VanillaRunModData : IHostStateComponent, IDisposable
{
    private const string PatchId = "tinyblack.probablyoverhaul.run-mod-data";
    private static VanillaRunModData active;
    private readonly Harmony harmony = new(PatchId);
    private Dictionary<string, string> values = new();
    public string StateKey => "tinyblack.probablyoverhaul::shop_state/rev13_mod_data";

    internal static VanillaRunModData Open()
    {
        if (active != null) throw new InvalidOperationException("A native mod data store is already bound.");
        var store = new VanillaRunModData();
        store.harmony.Patch(AccessTools.Method(typeof(ModHelper), "ModDataStore"),
            prefix: new HarmonyMethod(typeof(VanillaRunModData), nameof(UseRunStore)));
        active = store;
        return store;
    }

    private static bool UseRunStore(ref Dictionary<string, string> __result)
    {
        var store = active;
        if (store == null) return true;
        __result = store.values;
        return false;
    }

    public JObject SaveState(IItemFactory factory)
    {
        if (values.Count == 0) return null;
        var data = new JObject();
        foreach (var pair in values) data.Add(pair.Key, pair.Value);
        return data;
    }

    public void RestoreState(JObject state, IItemFactory factory)
    {
        var restored = new Dictionary<string, string>(state.Count);
        foreach (var property in state.Properties())
        {
            if (property.Value.Type != JTokenType.String)
                throw new FormatException("Expected a string in the REV13 mod data store.");
            restored.Add(property.Name, (string)property.Value);
        }
        values = restored;
    }

    public void Dispose()
    {
        if (!ReferenceEquals(active, this)) return;
        active = null;
        harmony.UnpatchAll(PatchId);
    }
}
