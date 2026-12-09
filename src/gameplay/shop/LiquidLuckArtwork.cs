using System;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Unity.Visuals;
using UnityEngine;

namespace ProbablyOverhaul.Shop;

/// <summary>Composite rustwater fill, highlight, and front label layers for <c>ps::item/liquid_luck</c>, matching upstream LiquidLuckHelper.</summary>
public static class LiquidLuckArtwork
{
    private const string LiquidAtlas = "Items/water_container3";
    private const string LabelAtlas = "Items/items_misc";
    private const string LabelSprite = "liquid_luck_label";
    private static readonly string[] Palettes = { "blue", "red", "dark" };

    private static readonly (string ChemicalId, double Share)[] RustwaterShares =
    {
        ("water", 0.93),
        ("organic_waste", 0.07 * 0.22),
        ("microbe", 0.07 * 0.15),
        ("physical_contaminant", 0.07 * 0.10),
        ("chemical_contaminant", 0.07 * 0.30),
        ("mineral", 0.07 * 0.15),
        ("heavy_metal", 0.07 * 0.08)
    };

    public static void Bind(ItemDefinition definition, ISpriteLayerSource sprites, ChemicalCatalog chemicals)
    {
        if (definition == null || sprites == null) return;
        int rgb = ComputeRustwaterRgb(chemicals);
        string palette = Palettes[ClassifyPalette(rgb)];
        var fill = new ShopSpriteReference(LiquidAtlas, "mini_" + palette + "_100");
        var highlight = new ShopSpriteReference(LiquidAtlas, "mini_hl_100");
        var label = new ShopSpriteReference(LabelAtlas, LabelSprite);
        sprites.Prepare(fill.Id);
        sprites.Prepare(highlight.Id);
        sprites.Prepare(label.Id);

        var tint = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        var builder = new ItemVisualBuilder();
        builder.AddLayer("liquid", new StaticLayer(sprites, fill.Id, tint));
        builder.AddLayer("reflection", new StaticLayer(sprites, highlight.Id, null));
        builder.AddLayer("label", new StaticLayer(sprites, label.Id, null));
        var assets = builder.Build();
        definition.Extend(b => b.Add<IRenderAssets>(assets));
    }

    public static int ComputeRustwaterRgb(ChemicalCatalog chemicals)
    {
        if (chemicals == null) return 0;
        double r = 0, g = 0, b = 0, sum = 0;
        for (int i = 0; i < RustwaterShares.Length; i++)
        {
            var (id, share) = RustwaterShares[i];
            if (!chemicals.TryGet(new ResourceId(ResourceId.VanillaSource, "chemical", id), out var chemical)) continue;
            double weight = share * Math.Max(1, chemical.ColorWeight);
            int color = chemical.ColorRgb;
            r += (color >> 16) * weight;
            g += ((color >> 8) & 255) * weight;
            b += (color & 255) * weight;
            sum += weight;
        }
        return sum <= 0 ? 0 : ((int)Math.Round(r / sum) << 16) | ((int)Math.Round(g / sum) << 8) | (int)Math.Round(b / sum);
    }

    private static int ClassifyPalette(int rgb)
    {
        if (rgb == 0xffffff) return 0;
        int red = rgb >> 16, green = (rgb >> 8) & 255, blue = rgb & 255;
        int max = Math.Max(red, Math.Max(green, blue)), min = Math.Min(red, Math.Min(green, blue));
        int span = max - min;
        if (max < 64 || span * 4 < max) return 2;
        double hue = max == red ? 60d * (green - blue) / span
            : max == green ? 120d + 60d * (blue - red) / span
            : 240d + 60d * (red - green) / span;
        if (hue < 0) hue += 360d;
        return hue is >= 170d and <= 260d ? 0 : hue <= 60d || hue >= 330d ? 1 : 2;
    }

    private sealed class StaticLayer : IRenderable
    {
        private readonly ISpriteLayerSource sprites;
        private readonly ResourceId spriteId;
        private readonly Color32? tint;
        private RenderLayerContent? cached;

        internal StaticLayer(ISpriteLayerSource sprites, ResourceId spriteId, Color32? tint)
        {
            this.sprites = sprites;
            this.spriteId = spriteId;
            this.tint = tint;
        }

        public RenderLayerContent Resolve(IGameItem item, IRenderState state)
        {
            cached ??= sprites.GetLayer(spriteId);
            return tint.HasValue ? cached.Value.WithTint(tint.Value) : cached.Value;
        }
    }
}
