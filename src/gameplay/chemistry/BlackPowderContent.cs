using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Registers the 101-rev2 black-powder reaction chain, gunpowder item base definition, and chemical finisher recipe.</summary>
public static class BlackPowderContent
{
    public const int GunpowderPressVolume = 50_000;
    public const int GunpowderMinimumPurity = 45;
    public const int GunpowderMaxUses = 60;
    public const long GunpowderFullValue = 90;

    public static readonly ResourceId GunpowderId = StockItem.Item("gun_powder");
    public static readonly ResourceId GunpowderRecipeId = ResourceId.Parse("ps::finishing_recipe/gun_powder");
    public static readonly ResourceId SecuritySupplyCategory = StockItem.Category("security_supply");

    public static int GetGunpowderUses(double purity)
    {
        if (purity >= 99.0) return 60;
        if (purity >= 90.0) return 45;
        if (purity >= 80.0) return 35;
        if (purity >= 60.0) return 25;
        if (purity >= 45.0) return 15;
        return 10;
    }

    public static double GetPressPurity(IItemLiquid sample, Chemical activeIngredient, int lossPercent)
    {
        if (sample == null || activeIngredient == null || sample.Volume <= 0 || !sample.Catalog.Contains(activeIngredient))
            return 0.0;
        int active = sample.GetAmount(activeIngredient);
        int clampedLoss = Math.Clamp(lossPercent, 0, 100);
        return 100.0 * active / sample.Volume * (100 - clampedLoss) / 100.0;
    }

    public static void Configure(RegistrationPlan plan)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));

        plan.OnRegister(BuiltInFlows.Categories, static writer =>
        {
            writer.RegisterCategory("security_supply");
        });

        plan.OnRegister(BuiltInFlows.ChemicalRecipes, RegisterRecipes);

        plan.OnRegister(FinishingRecipe.Definitions, static writer =>
        {
            var blackPowder = writer.Chemicals.Get(ChemicalId("black_powder"));
            var texts = writer.Texts.ForSource(ResourceId.VanillaSource);
            var name = texts.Bind(GunpowderId, "name", "Gunpowder");
            var usesLabel = texts.Bind(GunpowderRecipeId, "uses", "{0} uses");
            var tooImpure = texts.Bind(GunpowderRecipeId, "too_impure", "Too impure (under {0}%)");
            var sprite = new ShopSpriteReference("Items/items_reload", "gun_powder");
            var footprint = ShapeGrid.Rectangle(2, 3);

            var recipe = new FinishingRecipe(GunpowderRecipeId, GunpowderId, name, GunpowderPressVolume, true,
                blackPowder, sprite, footprint, (batch, baseValue) =>
                {
                    double purity = GetPressPurity(batch, blackPowder, 0);
                    int uses = GetGunpowderUses(purity);
                    return new FinishingQuote(new Dialogue.DialogueText(usesLabel, null, uses),
                        UseCountComponent.ProportionalValue(baseValue, uses, GunpowderMaxUses));
                });

            recipe.PrepareBatch = context => PrepareUseCountBatch(context, blackPowder, GunpowderMinimumPurity,
                GunpowderMaxUses, GetGunpowderUses, usesLabel, tooImpure);
            writer.Register(recipe);
        });

        plan.OnRegister(BuiltInFlows.Items, static writer =>
        {
            var securitySupply = writer.Categories.Get(SecuritySupplyCategory);
            var sprite = new ShopSpriteReference("Items/items_reload", "gun_powder");
            var definition = new ItemDefinition(GunpowderId, ShapeGrid.Rectangle(2, 3), static builder =>
            {
                UseCountComponent.Attach(builder, GunpowderMaxUses, GunpowderMaxUses, transferable: true,
                    destroyOnEmpty: true, valueCalculator: static (uses, max) =>
                        UseCountComponent.ProportionalValue(GunpowderFullValue, uses, max));
            })
            {
                DefaultName = "Gunpowder",
                DefaultUnitValue = GunpowderFullValue
            };
            sprite.Bind(definition);
            definition.AddCategory(securitySupply);
            writer.Register(definition);
        });
    }

    /// <summary>Reusable batch planner for chemical finisher recipes that press powder into a finite-use item.</summary>
    public static FinishingBatch PrepareUseCountBatch(FinishingContext context, Chemical activeIngredient,
        int minimumPurity, int maxUses, Func<double, int> usesFromPurity, TextRef usesLabel = null, TextRef tooImpureLabel = null)
    {
        var remaining = context.Remaining.Contents;
        if (remaining.Volume == 0) return FinishingBatch.DeclineKeyed("empty");
        if (context.Recipe.RequiresDry && IsWet(remaining)) return FinishingBatch.DeclineKeyed("wet");
        if (remaining.Volume < context.Recipe.Volume) return FinishingBatch.DeclineKeyed("insufficient");
        if (!remaining.Catalog.Contains(activeIngredient) || remaining.GetAmount(activeIngredient) <= 0)
            return FinishingBatch.DeclineKeyed("insufficient");

        double mixPurity = GetPressPurity(remaining, activeIngredient, 0);
        if (minimumPurity > 0 && mixPurity < minimumPurity)
        {
            string reason = tooImpureLabel?.Format(minimumPurity) ?? $"Too impure (under {minimumPurity}%)";
            return FinishingBatch.DeclineKeyed("too_impure", reason);
        }

        double pressPurity = GetPressPurity(remaining, activeIngredient, context.Finisher.Loss);
        int uses = usesFromPurity(pressPurity);
        if (uses <= 0)
        {
            string reason = tooImpureLabel?.Format(minimumPurity > 0 ? minimumPurity : 45)
                ?? $"Too impure (under {(minimumPurity > 0 ? minimumPurity : 45)}%)";
            return FinishingBatch.DeclineKeyed("too_impure", reason);
        }

        int producedUses = Math.Clamp(uses, 1, Math.Max(1, maxUses));
        context.WithdrawDose(context.Recipe.Volume);
        long value = UseCountComponent.ProportionalValue(context.BaseValue, producedUses, maxUses);
        string caption = usesLabel?.Format(producedUses) ?? $"{producedUses} uses";
        var quote = new FinishingQuote(usesLabel != null ? new Dialogue.DialogueText(usesLabel, null, producedUses) : (Dialogue.DialogueText)caption, value);
        double reduction = Math.Max(0.0, mixPurity - pressPurity);
        return FinishingBatch.Produce(quote, pressPurity, reduction, null,
            context.OutputMergedUses(producedUses, maxUses: maxUses));
    }

    public static void RegisterRecipes(ChemicalRecipeWriter writer)
    {
        if (writer == null) throw new ArgumentNullException(nameof(writer));
        if (!writer.Chemicals.TryGet(ChemicalId("char"), out var charcoal) ||
            !writer.Chemicals.TryGet(ChemicalId("saltpeter"), out var saltpeter) ||
            !writer.Chemicals.TryGet(ChemicalId("catalytic_culture"), out var culture) ||
            !writer.Chemicals.TryGet(ChemicalId("sulfur"), out var sulfur) ||
            !writer.Chemicals.TryGet(ChemicalId("black_powder"), out var blackPowder))
            return;

        var waste = writer.Chemicals.Get(ChemicalId("organic_waste"));
        var mineral = writer.Chemicals.Get(ChemicalId("mineral"));
        var debris = writer.Chemicals.Get(ChemicalId("debris"));
        writer.Chemicals.TryGet(ChemicalId("plant_matter"), out var plantMatter);
        writer.Chemicals.TryGet(ChemicalId("starch"), out var starch);
        writer.Chemicals.TryGet(ChemicalId("sugar"), out var sugar);
        var charrable = Array.FindAll(new[] { plantMatter, starch, sugar }, static c => c != null);

        writer.RegisterChemicalRecipe("catalytic_culture_heat", 15, new[] { culture }, sample =>
        {
            int amount = sample.GetAmount(culture);
            if (amount <= 0) return;
            int remaining = sample.Temperature >= 100.0 ? 0 : (int)Math.Max(0.0, amount * 0.8);
            sample.SetAmount(culture, remaining);
        }, new ChemicalRecipeEntryTemperature(NumberRelation.MoreOrEqual, 70.0));

        if (charrable.Length > 0)
        {
            writer.RegisterChemicalRecipe("charring_reaction", 112, Array.Empty<Chemical>(), sample =>
            {
                if (sample.Volume <= 0 || IsWet(sample.Contents)) return;
                int charProduced = 0;
                for (int i = 0; i < charrable.Length; i++)
                {
                    var chem = charrable[i];
                    int current = sample.GetAmount(chem);
                    if (current <= 0) continue;
                    int reacted = (int)Math.Round(current * 0.2);
                    reacted = Math.Max(reacted, Math.Min(current, 100));
                    reacted = Math.Min(reacted, current);
                    charProduced += (int)Math.Round(reacted * 0.5);
                    sample.TryConsume(chem, reacted);
                }
                if (charProduced > 0) sample.AddAmount(charcoal, charProduced);
            }, new ChemicalRecipeEntryTemperature(NumberRelation.MoreOrEqual, 130.0));
        }

        writer.RegisterChemicalRecipe("char_ashing", 114, new[] { charcoal }, sample =>
        {
            if (sample.Temperature <= 150.0 || sample.Volume <= 0 || IsWet(sample.Contents)) return;
            int current = sample.GetAmount(charcoal);
            if (current <= 0) return;
            double scale = Math.Min(1.0, (sample.Temperature - 150.0) / 10.0);
            int burn = (int)Math.Round(current * 0.005 * scale);
            if (burn <= 0) return;
            int ash = (int)Math.Round(burn * 0.25);
            sample.TryConvert(charcoal, burn, mineral, ash);
        }, new ChemicalRecipeEntryTemperature(NumberRelation.MoreOrEqual, 150.0));

        writer.RegisterChemicalRecipe("saltpeter_reaction", 116, new[] { culture, waste, mineral }, sample =>
        {
            if (sample.Temperature > 40.0) return;
            int cultureAmount = sample.GetAmount(culture);
            int wasteAmount = sample.GetAmount(waste);
            int mineralAmount = sample.GetAmount(mineral);
            if (cultureAmount <= 0 || wasteAmount <= 0 || mineralAmount <= 0) return;
            double coverage = Math.Min(1.0, cultureAmount * 20.0 / wasteAmount);
            int reacted = (int)Math.Round(wasteAmount * 0.2 * coverage);
            reacted = Math.Max(reacted, Math.Min(wasteAmount, (int)(10.0 * coverage)));
            long mineralCap = (long)Math.Floor((mineralAmount * 10L) / 0.25);
            reacted = (int)Math.Min(reacted, Math.Min(wasteAmount, mineralCap));
            if (reacted <= 0) return;
            int produced = (int)Math.Round(reacted * 0.25);
            int debrisProduced = reacted - produced;
            int mineralUsed = Math.Min(mineralAmount, (int)Math.Round(produced / 10.0, MidpointRounding.AwayFromZero));
            sample.TryConsume(waste, reacted);
            sample.TryConsume(mineral, mineralUsed);
            if (produced > 0) sample.AddAmount(saltpeter, produced);
            if (debrisProduced > 0) sample.AddAmount(debris, debrisProduced);
        }, new ChemicalRecipeEntryTemperature(NumberRelation.MoreOrEqual, 20.0));

        writer.RegisterChemicalRecipe("black_powder_reaction", 118, new[] { sulfur, saltpeter, charcoal }, sample =>
        {
            int saltpeterAmount = sample.GetAmount(saltpeter);
            int charAmount = sample.GetAmount(charcoal);
            int sulfurAmount = sample.GetAmount(sulfur);
            int sets = Math.Min(saltpeterAmount / 15, Math.Min(charAmount / 3, sulfurAmount / 2));
            if (sets <= 0) return;
            int reacted = (int)Math.Round(sets * 0.2);
            reacted = Math.Max(reacted, Math.Min(sets, 50));
            reacted = Math.Min(reacted, sets);
            int saltpeterUsed = reacted * 15;
            int charUsed = reacted * 3;
            int sulfurUsed = reacted * 2;
            sample.TryConsume(saltpeter, saltpeterUsed);
            sample.TryConsume(charcoal, charUsed);
            sample.TryConsume(sulfur, sulfurUsed);
            sample.AddAmount(blackPowder, saltpeterUsed + charUsed + sulfurUsed);
        });
    }

    private static bool IsWet(IItemLiquid sample)
    {
        long volatileVolume = 0;
        var volatiles = sample.Catalog.VolatileChemicals;
        for (int i = 0; i < volatiles.Length; i++)
            volatileVolume += sample.GetAmount(volatiles[i]);
        return volatileVolume > 100;
    }

    private static ResourceId ChemicalId(string id) => new(ResourceId.VanillaSource, "chemical", id);
}
