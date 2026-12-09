using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity.Visuals;

namespace ProbablyOverhaul.Salvage;

/// <summary>Overlays orthogonal branch stubs onto wire tiles with three or four connected links so T-junctions and crosses read cleanly.</summary>
public static class RuinedWireArtwork
{
    private static readonly (string Name, int Bit, string Sprite)[] Branches =
    {
        ("up", RuinedWireBits.Up, "rm_wire_vertical_upper"),
        ("down", RuinedWireBits.Down, "rm_wire_vertical_lower"),
        ("left", RuinedWireBits.Left, "rm_wire_horizontal_left"),
        ("right", RuinedWireBits.Right, "rm_wire_horizontal_right")
    };

    public static void Bind(ItemDefinition definition, ISpriteLayerSource sprites)
    {
        if (definition == null || sprites == null) return;
        var builder = new ItemVisualBuilder();
        for (int i = 0; i < Branches.Length; i++)
        {
            var (name, bit, spriteName) = Branches[i];
            var art = new ShopSpriteReference(RuinedMachineLocks.ComponentAtlas, spriteName);
            sprites.Prepare(art.Id);
            builder.AddLayer(name, new WireBranchLayer(sprites, art, bit));
            builder.Layer(name).BindState(static item => item.Get<IPuzzleGridComponent>() as IRenderState);
        }
        var assets = builder.Build();
        definition.Extend(b => b.Add<IRenderAssets>(assets));
    }

    private sealed class WireBranchLayer : IRenderable
    {
        private readonly ISpriteLayerSource sprites;
        private readonly ShopSpriteReference art;
        private readonly int bit;

        internal WireBranchLayer(ISpriteLayerSource sprites, ShopSpriteReference art, int bit)
        {
            this.sprites = sprites;
            this.art = art;
            this.bit = bit;
        }

        public RenderLayerContent Resolve(IGameItem item, IRenderState state)
        {
            if (state is not IPuzzleGridComponent part) return default;
            int links = part.WireLinks;
            int count = ((links & RuinedWireBits.Up) != 0 ? 1 : 0)
                      + ((links & RuinedWireBits.Down) != 0 ? 1 : 0)
                      + ((links & RuinedWireBits.Left) != 0 ? 1 : 0)
                      + ((links & RuinedWireBits.Right) != 0 ? 1 : 0);
            return count >= 3 && (links & bit) != 0 ? sprites.GetLayer(art.Id) : default;
        }
    }
}
