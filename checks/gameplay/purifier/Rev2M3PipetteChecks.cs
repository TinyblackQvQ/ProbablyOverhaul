using System;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

static class Rev2M3PipetteChecks
{
    private sealed class CustomPipetteMod : ContentMod
    {
        public static readonly ResourceId ItemId = new("rev2m3", "item", "tri_pipette");
        public CustomPipetteMod() : base("rev2m3") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Items, static w =>
            {
                var options = new WaterBottleOptions(ItemId, ShapeGrid.SingleCell, 1, "Items/water_container3", "pipette")
                {
                    Name = "Tri Pipette",
                    UnitValue = 75,
                    Dropper = true,
                    CapacityMicrolitres = 150,
                    CreateCapacity = static () => new ToggleableLiquidCapacity(new[] { 150, 75, 25 }),
                    ExtraAssemble = static b =>
                    {
                        if (b.TryGet<ILiquidCapacity>(out var c) && c is IToggleableLiquidCapacity t)
                            b.Add<IToggleableLiquidCapacity>(t);
                    }
                };
                var def = LiquidContainerContent.DefineBottle(w, options, null);
                w.Register(def);
            });
        }
    }

    public static void Run(Action<bool, string> check)
    {
        using var bus = new EventBus(e => throw e);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        content.Load(new ContentMod[] { new BaseGameContent(_ => { }), new CustomPipetteMod() });
        var factory = content.ItemFactory;
        var water = content.Chemicals.Get(ResourceId.Parse("ps::chemical/water"));

        using var player = Player.CreateNew(content.Perks);
        using var shop = new ShopSession(player, factory);

        var pipette = factory.Create(CustomPipetteMod.ItemId);
        var cap = pipette.Get<IToggleableLiquidCapacity>();
        var liquid = pipette.Get<ILiquidContainer>();
        int initial = cap.Microlitres;
        int next = cap.Presets[1];
        check(!cap.CanToggle && !cap.TryToggle(), "unowned pipette cannot toggle");

        check(shop.Storage.Place(pipette, 0, 0), "place pipette in owned shop storage");
        int events = 0;
        cap.CapacityChanged += (_, _) => events++;
        check(cap.CanToggle && cap.TryToggle() && cap.Microlitres == next && cap.SelectedIndex == 1 && events == 1,
            "owned empty pipette toggles to the next registered preset");

        var source = factory.Create("ps::item/small_bottled_water");
        source.Get<ILiquidContainer>().SetAmount(water, 10_000);
        check(shop.Storage.Place(source, 2, 0), "place source bottle");
        check(LiquidTransfer.TransferAmount(source, pipette, initial) == next,
            "transfer stops at the selected capacity");
        liquid.SetAmount(water, next);
        check(!cap.CanToggle && !cap.TryToggle() && cap.Microlitres == next,
            "filled pipette refuses capacity toggle");

        var saved = factory.Save(pipette);
        using (var restored = factory.Restore(saved))
        {
            var restoredCap = restored.Get<IToggleableLiquidCapacity>();
            check(restoredCap.Microlitres == next && restored.Get<ILiquidContainer>().Contents.Volume == next,
                "selected pipette preset and liquid volume persist across save/restore");
        }

        liquid.SetAmount(water, 0);
        check(cap.TrySelectIndex(0) && cap.Microlitres == initial, "emptied pipette can reselect the initial capacity");
        liquid.SetAmount(water, initial);
        var invalidSave = factory.Save(pipette);
        invalidSave["components"]["ps::component/toggleable_liquid_capacity"]["microlitres"] = next;
        bool threw = false;
        try { using var bad = factory.Restore(invalidSave); }
        catch (ArgumentException) { threw = true; }
        check(threw, "restoring pipette with volume exceeding saved active preset throws");

        var custom = factory.Create(CustomPipetteMod.ItemId);
        check(shop.Storage.Place(custom, 4, 0), "place custom preset pipette");
        var customCap = custom.Get<IToggleableLiquidCapacity>();
        check(customCap.TryToggle() && customCap.Microlitres == 75 && customCap.TryToggle() && customCap.Microlitres == 25 &&
              customCap.TryToggle() && customCap.Microlitres == 150,
            "external mod custom toggleable capacity cycles cleanly across three presets");
    }
}
