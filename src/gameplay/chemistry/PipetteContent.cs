using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Registers the precision pipette (ps::item/pipette, 100 uL / 50 uL toggleable dropper).</summary>
public static class PipetteContent
{
    public static readonly ResourceId ItemId = StockItem.Item("pipette");
    public static int LargeVolumeMicrolitres { get; } = 100;
    public static int SmallVolumeMicrolitres { get; } = 50;
    public static int BaseUnitValue { get; } = 150;
    public static IReadOnlyList<int> DefaultPresets { get; } = Array.AsReadOnly(new[] { LargeVolumeMicrolitres, SmallVolumeMicrolitres });

    public static void Configure(RegistrationPlan plan, Unity.Visuals.ISpriteLayerSource sprites = null)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));
        plan.OnRegister(BuiltInFlows.Items, writer =>
        {
            var layerSource = sprites ?? (writer.Assets.HasHost ? writer.Assets : null);
            var options = new WaterBottleOptions(ItemId, ShapeGrid.Rectangle(1, 2), 1, "Items/water_container3", "pipette")
            {
                Name = "Pipette",
                UnitValue = BaseUnitValue,
                Dropper = true,
                PlasticHandlingSound = false,
                CapacityMicrolitres = LargeVolumeMicrolitres,
                CreateCapacity = () => new ToggleableLiquidCapacity(DefaultPresets),
                ExtraAssemble = static builder =>
                {
                    if (builder.TryGet<ILiquidCapacity>(out var cap) && cap is IToggleableLiquidCapacity toggle)
                    {
                        builder.Add<IToggleableLiquidCapacity>(toggle);
                        if (toggle is Shop.IItemContextActions actions)
                            builder.Add<Shop.IItemContextActions>(actions);
                    }
                }
            };
            var def = LiquidContainerContent.DefineBottle(writer, options, layerSource);
            def.DefaultDescription = "A high-precision pipette. Toggle it while empty to switch between 0.1 ml and 0.05 ml.";
            writer.Register(def);
        });
    }
}
