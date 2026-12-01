using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity.Visuals;
using UnityEngine;

namespace ProbablyOverhaul.Machines;

internal static class RechargerArtwork
{
    internal static void Bind(ItemDefinition definition, ISpriteLayerSource sprites)
    {
        var layers = new ItemVisualBuilder();
        var cover = new ShopSpriteReference(ChargingEquipment.Atlas, "recharger_top");
        var green = new ShopSpriteReference(ChargingEquipment.Atlas, "recharger_g");
        var orange = new ShopSpriteReference(ChargingEquipment.Atlas, "recharger_o");
        sprites.Prepare(cover.Id);
        sprites.Prepare(green.Id);
        sprites.Prepare(orange.Id);
        for (int i = 0; i < 8; i++) Add("battery" + i, i, false);
        layers.AddLayer("cover", new Layer(sprites, cover));
        for (int i = 0; i < 8; i++) Add("light" + i, i, true);
        var assets = layers.Build();
        definition.Extend(b => b.Add<IRenderAssets>(assets));

        void Add(string name, int index, bool lamp)
        {
            layers.AddLayer(name, new Layer(sprites, null, index, lamp ? green : null, lamp ? orange : null));
            layers.Layer(name).BindState(item => item.Get<IRechargerDisplay>().Face);
        }
    }

    private sealed class Layer : IRenderable
    {
        private readonly ISpriteLayerSource sprites;
        private readonly ShopSpriteReference cover, full, charging;
        private readonly int index;
        internal Layer(ISpriteLayerSource sprites, ShopSpriteReference cover, int index = 0,
            ShopSpriteReference full = null, ShopSpriteReference charging = null)
        { this.sprites = sprites; this.cover = cover; this.index = index; this.full = full; this.charging = charging; }

        public RenderLayerContent Resolve(IGameItem item, IRenderState state)
        {
            if (cover != null) return sprites.GetLayer(cover.Id);
            var display = (RechargerFace)state;
            var cell = display.Battery(index);
            if (cell == null) return default;
            int column = index % 4, row = index / 4;
            Rect bounds;
            ShopSpriteReference art;
            if (full != null)
            {
                if (!display.Powered || !cell.TryGet<IRechargeablePower>(out var battery)) return default;
                art = battery.IsFull ? full : charging;
                bounds = new Rect((7 + column * 16) / 64f, (21 - row * 16) / 32f, 3 / 64f, 3 / 32f);
            }
            else
            {
                if (cell.TryGet<IItemSpriteVariant>(out var variant)) art = variant.Art;
                else cell.TryGet(out art);
                if (art == null) return default;
                // The faceplate draws the upright sprite even when the cell is rotated inside the tray.
                var shape = cell.Shape.Grid;
                bounds = new Rect(column / 4f, 1 - (row + shape.Height) / 2f, shape.Width / 4f, shape.Height / 2f);
            }
            var layer = sprites.GetLayer(art.Id);
            if (ReferenceEquals(layer.Texture, null)) return default;
            var trim = layer.Bounds ?? new Rect(0, 0, 1, 1);
            var rect = new Rect(bounds.x + trim.x * bounds.width, bounds.y + trim.y * bounds.height,
                trim.width * bounds.width, trim.height * bounds.height);
            return new RenderLayerContent(layer.Texture, rect, layer.Material, layer.Uv).WithTint(layer.Tint);
        }
    }
}
