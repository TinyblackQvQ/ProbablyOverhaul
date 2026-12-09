using System;
using System.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

internal static class BlackPowderChecks
{
    internal static void Run(ContentRegistration content, Action<bool, string> check)
    {
        IGameItem Item(string id) => content.ItemFactory.Create("ps::item/" + id);
        Chemical Matter(string id) => content.Chemicals.Get(ResourceId.Parse("ps::chemical/" + id));

        LiquidReaction React(double temperature, params (string Id, int Amount)[] parts)
        {
            var sample = new LiquidReaction(content.Chemicals);
            foreach (var (id, amount) in parts) sample.SetAmount(Matter(id), amount);
            sample.Temperature = temperature;
            content.Chemistry.CalculateNext(sample);
            return sample;
        }

        // Catalytic culture thermal kill at 70-99°C (20% drop) and >= 100°C (complete kill)
        var warm = React(80, ("catalytic_culture", 1000));
        check(warm.GetAmount(Matter("catalytic_culture")) == 800, "catalytic culture decays by 20% at 80C");
        var boiled = React(100, ("catalytic_culture", 1000));
        check(boiled.GetAmount(Matter("catalytic_culture")) == 0, "catalytic culture is eliminated at 100C");

        // Chlorine spends remaining budget on catalytic culture after contaminants and microbes
        var chlorinated = React(20, ("water", 500_000), ("chlorine", 1000), ("catalytic_culture", 2000));
        check(chlorinated.GetAmount(Matter("catalytic_culture")) == 0, "chlorine neutralizes catalytic culture in water");

        // UV filter removes catalytic culture without converting it into water
        using (var bottle = Item("bottled_water"))
        using (var uv = Item("uv_filter"))
        {
            var tank = bottle.Get<ILiquidContainer>();
            tank.SetContents(new GameLiquid(content.Chemicals, components: new[]
            {
                new ChemicalAmount(Matter("water"), 100_000),
                new ChemicalAmount(Matter("catalytic_culture"), 5_000)
            }));
            check(uv.Get<IItemTargetTool>().TryUseOn(bottle), "UV filter runs on bottle with catalytic culture");
            check(tank.Contents.GetAmount(Matter("catalytic_culture")) == 0 &&
                  tank.Contents.GetAmount(Matter("water")) == 100_000,
                "UV filter zeros catalytic culture without converting it to water");
        }

        // Charring (dry >= 130C), blocked when wet
        var wetChar = React(140, ("water", 500), ("plant_matter", 1000));
        check(wetChar.GetAmount(Matter("char")) == 0, "charring blocked when volatile volume exceeds 100 uL");
        var dryChar = React(140, ("plant_matter", 1000));
        check(dryChar.GetAmount(Matter("plant_matter")) == 800 && dryChar.GetAmount(Matter("char")) == 100,
            "dry charring converts 20% plant matter into char at 50% yield");

        // Char ashing above 150C
        var ashed = React(160, ("char", 10_000));
        check(ashed.GetAmount(Matter("char")) < 10_000 && ashed.GetAmount(Matter("mineral")) > 0,
            "char ashes slowly into mineral above 150C");

        // Catalytic saltpeter synthesis (20..40C) preserves catalyst and handles large mineral amounts without overflow
        var salt = React(30, ("catalytic_culture", 500), ("organic_waste", 1000), ("mineral", 500_000_000));
        check(salt.GetAmount(Matter("catalytic_culture")) == 500 &&
              salt.GetAmount(Matter("saltpeter")) == 50 &&
              salt.GetAmount(Matter("debris")) == 150 &&
              salt.GetAmount(Matter("organic_waste")) == 800,
            "saltpeter reaction preserves catalytic culture and avoids int overflow");
        var tooHotSalt = React(45, ("catalytic_culture", 500), ("organic_waste", 1000), ("mineral", 1000));
        check(tooHotSalt.GetAmount(Matter("saltpeter")) == 0, "saltpeter reaction halts above 40C");

        // Black powder synthesis (15:3:2 saltpeter:char:sulfur)
        var powder = React(20, ("saltpeter", 1500), ("char", 300), ("sulfur", 200));
        check(powder.GetAmount(Matter("black_powder")) == 1000 &&
              powder.GetAmount(Matter("saltpeter")) == 750 &&
              powder.GetAmount(Matter("char")) == 150 &&
              powder.GetAmount(Matter("sulfur")) == 100,
            "black powder combines 15:3:2 ratio with mass conservation");

        // 6 purity tiers + finisher threshold
        check(BlackPowderContent.GetGunpowderUses(99.5) == 60 &&
              BlackPowderContent.GetGunpowderUses(90.0) == 45 &&
              BlackPowderContent.GetGunpowderUses(80.0) == 35 &&
              BlackPowderContent.GetGunpowderUses(60.0) == 25 &&
              BlackPowderContent.GetGunpowderUses(45.0) == 15 &&
              BlackPowderContent.GetGunpowderUses(44.9) == 10,
            "gunpowder purity tiers yield 60/45/35/25/15/10 uses");

        using (var finisherItem = Item("chem_finisher"))
        using (var lowBottle = Item("large_bottled_water"))
        {
            var finisher = finisherItem.Get<IChemicalFinisher>();
            var slots = finisherItem.Get<IWorkstationAccess>();
            check(finisher.Select(BlackPowderContent.GunpowderRecipeId), "select gun_powder finishing recipe");
            lowBottle.Get<ILiquidContainer>().SetContents(new GameLiquid(content.Chemicals, components: new[]
            {
                new ChemicalAmount(Matter("black_powder"), 20_000),
                new ChemicalAmount(Matter("debris"), 30_000)
            }));
            check(slots.TryPutItem(lowBottle, slots.FindInput(lowBottle)), "load low-purity black powder bottle");
            check(finisher.Preview.Status == "too_impure" && !finisher.TryFinish(), "gunpowder finisher declines batch below 45% purity");

            lowBottle.Get<ILiquidContainer>().SetContents(new GameLiquid(content.Chemicals, components: new[]
            {
                new ChemicalAmount(Matter("black_powder"), 50_000)
            }));
            check(finisher.TryFinish(), "gunpowder finisher presses pure dry batch");
            var tin = finisherItem.Get<IItemContents>().ContainedItems.FirstOrDefault(i => i.Definition.Id.Equals(BlackPowderContent.GunpowderId));
            int expectedUses = BlackPowderContent.GetGunpowderUses(100.0 * (100 - finisher.Loss) / 100.0);
            check(tin != null && tin.Get<IUseCountItem>().Uses == expectedUses,
                $"gunpowder press outputs tin with {expectedUses} uses (loss={finisher.Loss}%)");

            // Pressing additional black powder tops up an existing partial tin before spawning a second tin
            tin.Get<IUseCountItem>().SetUses(20);
            lowBottle.Get<ILiquidContainer>().SetContents(new GameLiquid(content.Chemicals, components: new[]
            {
                new ChemicalAmount(Matter("black_powder"), 50_000)
            }));
            check(finisher.TryFinish(), "gunpowder finisher merges output into partial tin");
            var tins = finisherItem.Get<IItemContents>().ContainedItems.Where(i => i.Definition.Id.Equals(BlackPowderContent.GunpowderId)).ToArray();
            int totalUses = tins.Sum(i => i.Get<IUseCountItem>().Uses);
            check(tin.Get<IUseCountItem>().Uses == Math.Min(60, 20 + expectedUses) && totalUses == 20 + expectedUses,
                $"partial tin topped up to {tin.Get<IUseCountItem>().Uses}, total={totalUses}");

            // Multi-batch preview credits spare capacity left on a newly reserved partial container
            bool threwOversized = false;
            try { _ = new FinishingOutput(tin.Definition, ShapeGrid.Rectangle(2, 3), null, mergeUses: 61, mergeMaxUses: 60); }
            catch (ArgumentOutOfRangeException) { threwOversized = true; }
            check(threwOversized, "FinishingOutput rejects MergeUses exceeding MergeMaxUses");
            foreach (var existingTin in tins) existingTin.Destroy();
            int batchActive = Math.Min(50_000, (int)Math.Ceiling(50_000.0 * 50.0 / Math.Max(1, 100 - finisher.Loss)));
            IGameItem lastBlocker = null;
            for (int guard = 0; guard < 16; guard++)
            {
                lowBottle.Get<ILiquidContainer>().SetContents(new GameLiquid(content.Chemicals, components: new[]
                {
                    new ChemicalAmount(Matter("black_powder"), 50_000)
                }));
                if (!finisher.TryFinish()) break;
                foreach (var placed in finisherItem.Get<IItemContents>().ContainedItems.Where(i => i.Definition.Id.Equals(BlackPowderContent.GunpowderId)))
                    placed.Get<IUseCountItem>().SetUses(60);
            }
            lastBlocker = finisherItem.Get<IItemContents>().ContainedItems.LastOrDefault(i => i.Definition.Id.Equals(BlackPowderContent.GunpowderId));
            lastBlocker?.Destroy();
            lowBottle.Get<ILiquidContainer>().SetContents(new GameLiquid(content.Chemicals, components: new[]
            {
                new ChemicalAmount(Matter("black_powder"), batchActive * 2),
                new ChemicalAmount(Matter("debris"), (50_000 - batchActive) * 2)
            }));
            check(lastBlocker != null && finisher.AvailableBatches() == 2 && finisher.TryFinishBatch(2),
                $"single-slot multi-batch gunpowder preview sees and commits 2 merged batches (actual={finisher.AvailableBatches()})");
        }

        // Reagent bottles and advanced chemistry manual exist
        foreach (var id in new[] { "med_bottle_sulfur", "med_bottle_catalytic_culture", "med_bottle_saltpeter", "chemistry_guide_adv" })
        {
            using var sample = Item(id);
            check(sample.Lifecycle == ItemLifecycle.Alive, $"spawn {id}");
        }
    }
}
