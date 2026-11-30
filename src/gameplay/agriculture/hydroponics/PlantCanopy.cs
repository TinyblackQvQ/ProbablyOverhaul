using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Unity.Visuals;

namespace ProbablyOverhaul.Agriculture;

/// <summary>Growth overlays are supplied by the seed definition. Declare sprite resources during registration.</summary>
public sealed class PlantCanopy : ISharableComponent
{
    public ResourceId Growing { get; }
    public ResourceId Ripening { get; }
    public PlantCanopy(ResourceId growing, ResourceId? ripening = null)
    {
        if (growing.Kind != "sprite" || ripening.HasValue && ripening.Value.Kind != "sprite") throw new ArgumentException("Expected a crop sprite.");
        Growing = growing;
        Ripening = ripening ?? growing;
    }

    internal static void RegisterStock(RegistrationPlan plan, ISpriteLayerSource sprites)
    {
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            void Crop(string seed, string product, bool ripening = false)
            {
                ResourceId Sprite(string suffix) => new(w.Source, "sprite", "Items/items_hydroponic_plant/" + product + suffix);
                var art = new PlantCanopy(Sprite("_p"), ripening ? Sprite("_p2") : null);
                sprites?.Prepare(art.Growing);
                if (ripening) sprites?.Prepare(art.Ripening);
                w.SetSharedComponent<PlantCanopy>(FieldCrops.Item(seed), art);
            }
            Crop("coffee_bean", "coffee_bean"); Crop("nutrifruit_seed", "nutrifruit"); Crop("kotton_seed", "kotton_fiber");
            Crop("dream_cap_seed", "dream_cap"); Crop("fillerweed_seed", "fillerweed"); Crop("hydroreed_seed", "hydroreed");
            Crop("bloomberry_seed", "bloomberry", true);
        });
    }

    internal static void BindMachine(ItemDefinition definition, ISpriteLayerSource sprites)
    {
        var art = new ItemVisualBuilder();
        art.AddLayer("crop", new CropLayer(sprites));
        art.Layer("crop").BindState(item => item.Get<CanopyState>());
        var layers = art.Build();
        definition.Extend(b => { b.Add<CanopyState>(new CanopyState()); b.Add<IRenderAssets>(layers); });
    }
    private sealed class CropLayer : IRenderable
    {
        private readonly ISpriteLayerSource sprites;
        internal CropLayer(ISpriteLayerSource sprites) => this.sprites = sprites;
        public RenderLayerContent Resolve(IGameItem item, IRenderState state) =>
            ((CanopyState)state).Sprite is ResourceId id ? sprites.GetLayer(id) : default;
    }

    private sealed class CanopyState : ItemComponent, IRenderState
    {
        internal ResourceId? Sprite { get; private set; }
        public event Action Changed;
        private IHydroponicMachine machine;
        protected override void OnCreated()
        {
            machine = Owner.Get<IHydroponicMachine>();
            Owner.Components.InformationChanged += Refresh;
            Refresh();
        }
        protected override void OnDestroyed() { if (Owner != null) Owner.Components.InformationChanged -= Refresh; }
        private void Refresh()
        {
            var item = machine.GetSlot(HydroponicDefinition.SeedSlot).Item;
            ResourceId? next = null;
            if (item?.TryGet<PlantCanopy>(out var canopy) == true && item.TryGet<IItemHydroponicSeed>(out var seed) && seed.IsGrowing)
                next = seed.Crop.Perennial && seed.Progress >= (long)seed.TargetProgress * 4 / 5 ? canopy.Ripening : canopy.Growing;
            if (Nullable.Equals(next, Sprite)) return;
            Sprite = next;
            Changed?.Invoke();
        }
    }
}
