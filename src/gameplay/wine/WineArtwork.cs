using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity.Visuals;
using UnityEngine;

namespace ProbablyOverhaul.Gameplay;

internal static class WineArtwork
{
    internal const string Atlas = "Items/items_winemaking";
    private static readonly ShopSpriteReference Empty = new(Atlas, "wine_bottle"), Fermenting = new(Atlas, "wine_fermenting");
    private static readonly ShopSpriteReference[] Finished = Array.ConvertAll(new[] {0,1,2,3,4,5}, tier => new ShopSpriteReference(Atlas, "bottle" + tier));

    internal static void BindBottle(ItemDefinition definition, ISpriteLayerSource sprites)
    {
        Empty.Bind(definition);
        var art = new ItemVisualBuilder();
        if (sprites != null)
        {
            var labels = new ResourceId[Finished.Length + 1];
            for (int i = 0; i < labels.Length; i++)
            {
                labels[i] = new ResourceId("ps", "sprite", Atlas + "/" + (i == Finished.Length ? "wine_label_red" : "wine_label" + i));
                sprites.Prepare(labels[i]);
            }
            art.AddLayer("label", new Layer((_, state) => ((IBottleArt)state).Label is int label ? sprites.GetLayer(labels[label]) : default));
            art.Layer("label").BindState(item => item.Get<IBottleArt>());
        }
        var layers = art.Build();
        definition.Extend(b =>
        {
            var state = new BottleArt();
            b.Add<IItemSpriteVariant>(state);
            b.Add<IBottleArt>(state);
            if (sprites != null) b.Add<IRenderAssets>(layers);
        });
    }

    private interface IBottleArt : IItemComponent, IRenderState { int? Label { get; } }

    private sealed class BottleArt : ItemComponent, IItemSpriteVariant, IBottleArt
    {
        private IWineBottle wine;
        public ShopSpriteReference Art { get; private set; } = Empty;
        public int? Label { get; private set; }
        public event Action Changed;
        protected override void OnCreated()
        {
            wine = Owner.Get<IWineBottle>();
            Owner.Components.InformationChanged += Refresh;
            Refresh();
        }
        protected override void OnDestroyed() { if (Owner != null) Owner.Components.InformationChanged -= Refresh; }
        private void Refresh()
        {
            int tier = Math.Clamp(wine.QualityTier, 0, Finished.Length - 1);
            var art = wine.Stage switch { WineStage.Finished => Finished[wine.IsCounterfeit ? 2 : tier], WineStage.Fermenting => Fermenting, _ => Empty };
            int? label = wine.Stage == WineStage.Finished ? (wine.IsCounterfeit ? Finished.Length : tier) : null;
            if (Art == art && Label == label) return;
            Art = art; Label = label; Changed?.Invoke();
        }
    }

    internal static void BindRack(ItemDefinition definition, ISpriteLayerSource sprites)
    {
        new ShopSpriteReference(Atlas, "wine_rack").Bind(definition);
        if (sprites == null) return;
        var bottom = new ResourceId("ps", "sprite", Atlas + "/wine_bottom");
        sprites.Prepare(bottom);
        var art = new ItemVisualBuilder();
        // REV13's 10 x 8 sprite is anchored by its upper-left corner on a 48 x 48 rack.
        int[] top = { 19, 19, 27, 27, 36, 36 };
        for (int i = 0; i < top.Length; i++)
        {
            int index = i;
            var name = "bottle" + i;
            var bounds = new Rect((i % 2 == 0 ? 15 : 27) / 48f, (48 - top[i] - 8) / 48f, 10 / 48f, 8 / 48f);
            art.AddLayer(name, new Layer((_, state) =>
            {
                if (((IWineRackDisplay)state).VisibleBottles <= index) return default;
                var source = sprites.GetLayer(bottom);
                if (ReferenceEquals(source.Texture, null)) return default;
                var trim = source.Bounds ?? new Rect(0,0,1,1);
                var rect = new Rect(bounds.x + trim.x * bounds.width, bounds.y + trim.y * bounds.height, trim.width * bounds.width, trim.height * bounds.height);
                return new RenderLayerContent(source.Texture, rect, source.Material, source.Uv).WithTint(source.Tint);
            }));
            art.Layer(name).BindState(item => item.Get<IWineRackDisplay>());
        }
        var layers = art.Build();
        definition.Extend(b => b.Add<IRenderAssets>(layers));
    }
    private sealed class Layer : IRenderable
    {
        private readonly Func<IGameItem, IRenderState, RenderLayerContent> resolve;
        internal Layer(Func<IGameItem, IRenderState, RenderLayerContent> resolve) => this.resolve = resolve;
        public RenderLayerContent Resolve(IGameItem item, IRenderState state) => resolve(item, state);
    }
}
