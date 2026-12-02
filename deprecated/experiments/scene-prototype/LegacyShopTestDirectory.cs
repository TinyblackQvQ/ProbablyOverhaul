using System;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using UnityEngine;

namespace ProbablyOverhaul.Integration;

/// <summary>Registers a plain test item through the game's actual Directory methods.</summary>
public sealed class LegacyShopTestDirectory : ItemDirectory
{
    private const string LegacyId = "po_runcheck_legacy_stock";
    private const string Source = "ao_scene_run";

    protected override void InitDirectory() => Add(LegacyId, () => new Probe(1, "Initial legacy stock"));

    internal static StockItemDefinition Import(GameObject parent) =>
        VanillaItemRegistration.Bridge(Source, LegacyId, () =>
        {
            var directory = parent.AddComponent<LegacyShopTestDirectory>();
            if (!directory.Has(LegacyId) || !directory.Set(LegacyId, () => new Probe(2, "Legacy stock")))
                throw new InvalidOperationException("The legacy directory did not accept Add and Set.");
        });

    internal static void Compare(ProbablyOverhaul.Content.ContentRegistration content, StockItemDefinition definition)
    {
        var original = DirectoryMaster.Create<global::GameItem>(LegacyId) ??
            throw new InvalidOperationException("Native baseline could not create the registered item.");
        try
        {
            using var imported = content.ItemFactory.Create(definition.Id);
            var nativeGrid = original.shape;
            var newGrid = imported.Components.Get<IItemShape>().Grid;
            if (original.identifier != definition.Id.Id || original.name != imported.DisplayName ||
                original.shortDescription != imported.Description || original.unitValue != imported.UnitValue ||
                nativeGrid.globalWidth != newGrid.Width || nativeGrid.globalHeight != newGrid.Height ||
                content.Assets.GetSprite(imported.Components.Get<ShopSpriteReference>().Id) != RenderHandler.TryLoadFromAtlas(original.spriteAtlasPath, original.spritePath))
                throw new InvalidOperationException("The imported item differs from the original registration.");
            for (int y = 0; y < newGrid.Height; y++)
                for (int x = 0; x < newGrid.Width; x++)
                    if ((nativeGrid.Get(nativeGrid.minX + x, nativeGrid.minY + y) != 0) != newGrid.Contains(x, y))
                        throw new InvalidOperationException("The imported item has a different footprint.");
            Debug.Log("[PO.LegacyStock] A/B PASS native Add/Set and original identity, name, description, unit value, footprint and sprite.");
        }
        finally { original.Destroy(); }
    }

    private sealed class Probe : global::GameItem
    {
        internal Probe(int width, string title) : base(null)
        {
            name = title;
            shortDescription = title + " description";
            unitValue = 3_000_000_000L + width;
            spriteAtlasPath = "Items/items_material";
            spritePath = "metal_ingot";
            shape = new GridShapeBuilder().SetDataFill(width, 1);
            modifiedShape = shape.Clone();
        }

        public override void Validate() { }
        public override void Destroy() { }
    }
}
