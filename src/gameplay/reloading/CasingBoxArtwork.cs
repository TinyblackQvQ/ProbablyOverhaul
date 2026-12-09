using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity.Visuals;

namespace ProbablyOverhaul.Reloading;

/// <summary>Layered fill-level and caliber label overlay for reloadable brass casing and hull boxes matching upstream AmmoPressHelper.BuildCasingLayers.</summary>
public static class CasingBoxArtwork
{
    private static readonly string[] FillTiers = { "10", "25", "50", "75", "100" };

    public static void Bind(ItemDefinition definition, ISpriteLayerSource sprites, string labelSprite, string contentPrefix = "casing_content_")
    {
        if (definition == null || sprites == null || string.IsNullOrEmpty(labelSprite)) return;
        var builder = new ItemVisualBuilder();
        var fills = new ShopSpriteReference[FillTiers.Length];
        for (int i = 0; i < FillTiers.Length; i++)
        {
            fills[i] = new ShopSpriteReference(ReloadItemsContent.Atlas, contentPrefix + FillTiers[i]);
            sprites.Prepare(fills[i].Id);
        }
        var label = new ShopSpriteReference(ReloadItemsContent.Atlas, labelSprite);
        sprites.Prepare(label.Id);

        builder.AddLayer("contents", new FillLayer(sprites, fills));
        builder.Layer("contents").BindState(static item => item.Get<IUseCountItem>() as IRenderState);
        builder.AddLayer("label", new LabelLayer(sprites, label));
        var assets = builder.Build();
        definition.Extend(b => b.Add<IRenderAssets>(assets));
    }

    private sealed class FillLayer : IRenderable
    {
        private readonly ISpriteLayerSource sprites;
        private readonly ShopSpriteReference[] fills;

        internal FillLayer(ISpriteLayerSource sprites, ShopSpriteReference[] fills)
        {
            this.sprites = sprites;
            this.fills = fills;
        }

        public RenderLayerContent Resolve(IGameItem item, IRenderState state)
        {
            if (state is not IUseCountItem counter || counter.Uses <= 0 || counter.MaxUses <= 0)
                return default;
            float ratio = (float)counter.Uses / counter.MaxUses;
            int tier = ratio > 0.75f ? 4 : ratio > 0.5f ? 3 : ratio > 0.25f ? 2 : ratio > 0.1f ? 1 : 0;
            return sprites.GetLayer(fills[tier].Id);
        }
    }

    private sealed class LabelLayer : IRenderable
    {
        private readonly ISpriteLayerSource sprites;
        private readonly ShopSpriteReference label;

        internal LabelLayer(ISpriteLayerSource sprites, ShopSpriteReference label)
        {
            this.sprites = sprites;
            this.label = label;
        }

        public RenderLayerContent Resolve(IGameItem item, IRenderState state) => sprites.GetLayer(label.Id);
    }
}
