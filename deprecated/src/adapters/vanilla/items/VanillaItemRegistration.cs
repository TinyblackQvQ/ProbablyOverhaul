using System;
using System.Linq;
using HarmonyLib;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using UnityEngine;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>Imports selected plain stock from the populated legacy directory during content registration.</summary>
public static class VanillaItemRegistration
{
    private const string BridgePatchId = "tinyblack.probablyoverhaul.legacy-stock";
    private static Registration capture;
    internal static VanillaModIds BatchNamespaces { get; set; }
    internal static VanillaItemBehaviorImport BatchBehaviors { get; set; }

    private sealed class Registration
    {
        internal readonly string Id;
        internal readonly int Thread = Environment.CurrentManagedThreadId;
        internal global::Directory<global::GameItem> Directory;
        internal Registration(string id) { Id = id; }
    }

    /// <summary>Project stock into this mod's namespace and bind the native tags to registered categories.</summary>
    public static StockItemDefinition Import(ItemWriter writer, string legacyId) =>
        Project(new ResourceId(writer.Source, "item", legacyId), RegisteredFactory(legacyId), writer.Categories);

    public static StockItemDefinition Import(string source, string legacyId)
    {
        var id = new ResourceId(ResolveSource(source), "item", legacyId);
        return Project(id, RegisteredFactory(legacyId));
    }

    private static Func<global::GameItem> RegisteredFactory(string key) =>
        VanillaItemCatalog.TryGetNativeFactory(key, out var factory) ? Capture(key, factory) :
            throw new InvalidOperationException("No native factory registered " + key + ".");

    /// <summary>Captures accepted native Add/Set calls during a plain item's registration, before publishing the new registry.</summary>
    public static StockItemDefinition Bridge(ItemWriter writer, string legacyId, Action registerLegacy) =>
        Bridge(writer.Source, legacyId, registerLegacy, writer.Categories);

    public static StockItemDefinition Bridge(string source, string legacyId, Action registerLegacy) =>
        Bridge(ResolveSource(source), legacyId, registerLegacy, null);

    private static StockItemDefinition Bridge(string source, string legacyId, Action registerLegacy, CategoryRegistry categories)
    {
        if (registerLegacy == null) throw new ArgumentNullException(nameof(registerLegacy));
        if (capture != null) throw new InvalidOperationException("A legacy item registration is already being captured.");
        var id = new ResourceId(source, "item", legacyId);
        var current = new Registration(legacyId);
        var directory = typeof(global::Directory<global::GameItem>);
        var arguments = new[] { typeof(string), typeof(Func<global::GameItem>) };
        var postfix = new HarmonyMethod(typeof(VanillaItemRegistration), nameof(RecordAccepted));
        var harmony = new Harmony(BridgePatchId);
        capture = current;
        try
        {
            harmony.Patch(AccessTools.Method(directory, "Add", arguments), postfix: postfix);
            harmony.Patch(AccessTools.Method(directory, "Set", arguments), postfix: postfix);
            registerLegacy();
            if (current.Directory == null)
                throw new InvalidOperationException("The native directory did not register " + legacyId + ".");
        }
        finally
        {
            capture = null;
            harmony.UnpatchAll(BridgePatchId);
        }
        return Project(id, Capture(legacyId, current.Directory.factoryDictionary[legacyId]), categories);
    }

    private static Func<global::GameItem> Capture(string key, Func<global::GameItem> factory)
    {
        if (factory == null) throw new InvalidOperationException("No native factory registered " + key + ".");
        string name = TagSystem.StringToDisplayString(key);
        return () =>
        {
            var item = factory();
            if (item != null) { item.identifier = key; item.identifierName = name; }
            return item;
        };
    }

    private static void RecordAccepted(object __instance, string __0, bool __result)
    {
        var current = capture;
        if (__result && current != null && current.Thread == Environment.CurrentManagedThreadId &&
            current.Id == __0 && __instance is global::Directory<global::GameItem> directory)
            current.Directory = directory;
    }

    private static StockItemDefinition Project(ResourceId id, Func<global::GameItem> factory, CategoryRegistry categories = null)
    {
        var sample = factory();
        if (sample == null) throw new InvalidOperationException("No legacy factory produced " + id.Id + ".");
        try
        {
            if (sample.contentWindow != null || sample.shape == null)
                throw new InvalidOperationException("This import requires plain stock with a footprint.");
            var footprint = sample.shape;
            int width = footprint.globalWidth, height = footprint.globalHeight;
            var cells = new byte[checked(width * height)];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    cells[y * width + x] = footprint.Get(footprint.minX + x, footprint.minY + y) == 0 ? (byte)0 : (byte)1;
            var definition = new StockItemDefinition(id, sample.name, new ShapeGrid(width, height, cells))
            {
                DefaultUnitValue = sample.unitValue,
                DefaultDescription = sample.shortDescription
            };
            if (categories != null)
            {
                // Only published framework categories can become memberships. Native state flags stay private.
                for (int i = 0; i < categories.Count; i++)
                {
                    var category = categories.At(i);
                    if (category.Id.Source != ResourceId.VanillaSource) continue;
                    if (VanillaCategoryTags.HasDefaultMembership(sample, category)) definition.AddCategory(category);
                }
            }
            if (!string.IsNullOrEmpty(sample.spritePath) && !string.IsNullOrEmpty(sample.spriteAtlasPath))
            {
                var sprite = sample.useSpriteFromMod ?
                    new ResourceId(ResolveSource(sample.spriteAtlasPath, true), "sprite", sample.spritePath) :
                    new ResourceId("ps", "sprite", sample.spriteAtlasPath + "/" + sample.spritePath);
                new ShopSpriteReference(sprite).Bind(definition);
            }
            BatchBehaviors?.Bind(definition, sample, factory);
            return definition;
        }
        finally { sample.Destroy(); }
    }

    private static string ResolveSource(string raw, bool requireManifest = false)
    {
        var ids = BatchNamespaces ?? new VanillaModIds(ModLoader.Mods.Where(mod => mod.IsEnabled).Select(mod => mod.Manifest.ID),
            message => Debug.LogWarning("[ProbablyOverhaul] " + message));
        string normalized = ResourceId.NormalizeSource(raw);
        if (!requireManifest && !ids.Unavailable(normalized) && !ids.TryManifest(normalized, out _)) return normalized;
        return ids.TrySource(raw, out var source) ? source : throw new ArgumentException("Unavailable native namespace: " + raw);
    }
}
