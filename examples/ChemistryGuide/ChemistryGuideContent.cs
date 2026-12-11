using System;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Shop;

namespace ChemistryGuide;

public sealed class ChemistryGuideContent : ContentMod
{
    public ChemistryGuideContent() : base(ChemIds.Source) { }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        RegisterChemicals(plan);
        RegisterWaterTreatments(plan);
        RegisterFinishingRecipes(plan);
        RegisterItems(plan);
        RegisterRecipes(plan);
        ExtendPurifier(plan);
    }

    #region register-chemicals
    private static void RegisterChemicals(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Chemicals, chemicals =>
        {
            Chemical vapor = chemicals.RegisterChemical(
                ChemIds.HerbalVapor,
                boilingPoint: null,
                density: 0.5,
                specificHeatCapacity: 1.8);
            vapor.DisappearOnBoiling = false;
            vapor.SetLiquidColor(0xbce8cf, weight: 1);

            Chemical sap = chemicals.RegisterChemical(
                ChemIds.HerbalSap,
                boilingPoint: 85,
                freezingPoint: -5,
                decompositionTemperature: 140,
                density: 0.92,
                specificHeatCapacity: 2.4);
            sap.LatentHeatOfVaporization = 420;
            sap.LatentHeatOfFusion = 110;
            sap.BoilingProduct = vapor;
            sap.ParticleSize = 18;
            sap.SetScannerEffects(euphoria: 0.4, toxicity: 0.1);
            sap.SetLiquidColor(0x3a9d68, weight: 2);

            Chemical resin = chemicals.RegisterChemical(
                ChemIds.HerbalResin,
                density: 1.15,
                specificHeatCapacity: 1.6);
            resin.ParticleSize = 35;
            resin.SetLiquidColor(0x8a5a2b, weight: 3);
        });
    }
    #endregion

    #region register-water-treatment
    private static void RegisterWaterTreatments(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.WaterTreatments, rules =>
        {
            var rule = new WaterTreatmentRule(
                id: ChemIds.HerbalSapTreatment,
                chemicalId: ChemIds.HerbalSap,
                particleSize: 18,
                purifierFloorBasisPoints: 10,
                removeLast: false,
                cartridgeStep: 1000,
                cartridgeCost: 2,
                cartridgeFloor: 0.002,
                includedInPurifier: true,
                includedInStandardCartridges: true);

            rules.Register(rule);

            // 可选：替换滤芯单步处理与耐久扣除逻辑
            rules.ReplaceMain(rule.CartridgeStepHandler, ctx =>
            {
                int target = Math.Min(ctx.AvailableMicroliters, ctx.RemainingDurability * 500);
                return new WaterCartridgeStepResult(target, stepMicroliters: 1000, costPerStep: 2);
            });
        });
    }
    #endregion

    #region register-finishing-recipe
    private void RegisterFinishingRecipes(RegistrationPlan plan)
    {
        plan.OnRegister(FinishingRecipe.Definitions, recipes =>
        {
            Chemical resin = recipes.Chemicals.Get(ChemIds.HerbalResin);
            var texts = recipes.Texts.ForSource(Source);
            TextRef name = texts.Bind(ChemIds.HerbalCapsule, "name", "Herbal Capsule");
            TextRef highGrade = texts.Bind(ChemIds.HerbalCapsule, "grade_high", "High Purity");
            TextRef stdGrade = texts.Bind(ChemIds.HerbalCapsule, "grade_std", "Standard");
            TextRef roughGrade = texts.Bind(ChemIds.HerbalCapsule, "grade_rough", "Crude");

            var recipe = new FinishingRecipe(
                id: ChemIds.HerbalCapsuleRecipe,
                product: ChemIds.HerbalCapsule,
                name: name,
                microlitres: 2000,
                requiresDry: true,
                activeIngredient: resin,
                sprite: new ShopSpriteReference(ChemIds.HerbalCapsuleSprite),
                footprint: ShapeGrid.SingleCell,
                quote: (dose, baseValue) =>
                {
                    double ratio = dose.Volume > 0 ? (double)dose.GetAmount(resin) / dose.Volume : 0;
                    long unitValue = Math.Max(1, (long)Math.Round(baseValue * (0.4 + ratio)));
                    TextRef grade = ratio >= 0.9 ? highGrade : ratio >= 0.6 ? stdGrade : roughGrade;
                    return new FinishingQuote(grade, unitValue);
                });

            recipes.Register(recipe);
        });
    }
    #endregion

    private static void RegisterItems(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, items =>
        {
            Chemical sap = items.Chemicals.Get(ChemIds.HerbalSap);

            #region register-bottle
            var flaskOptions = new WaterBottleOptions(
                id: ChemIds.SampleFlask,
                bodyShape: ShapeGrid.Rectangle(1, 3),
                millilitres: 500,
                atlas: "Items/water_container3",
                sprite: "water_bottle")
            {
                Name = "Sample Flask",
                UnitValue = 18,
                FilterSocket = true,
                DefaultDeclaredPurity = 9850,
                LiquidMicrolitresPerUnitValue = 25_000
            };
            LiquidBottleDefinition flask = LiquidContainerContent.DefineBottle(items, flaskOptions);
            #endregion

            #region register-raw-container
            var beaker = new ItemDefinition(ChemIds.RawBeaker, ShapeGrid.Rectangle(2, 2), builder =>
            {
                var liquid = new LiquidContainer(items.Chemistry, maximumVolume: 1_000_000);
                liquid.Register(builder);
                LiquidPourTarget.Register(builder);
            })
            {
                DefaultName = "Raw Beaker",
                DefaultUnitValue = 20
            };
            items.Register(beaker);
            items.SetSharedComponent<ILiquidCapacity>(ChemIds.RawBeaker, new LiquidCapacity(1_000_000));
            #endregion

            #region register-blendable-item
            var herbComposition = new GameLiquid(
                items.Chemicals,
                temperature: 20,
                components: new[] { new ChemicalAmount(sap, 12_000) });

            var herb = new ItemDefinition(ChemIds.DriedHerb, ShapeGrid.SingleCell, builder =>
            {
                builder.Add<IItemTargetTool>(new SimpleDissolver());
            })
            {
                DefaultName = "Dried Herb",
                DefaultUnitValue = 12
            };
            items.Register(herb);
            items.SetSharedComponent<IBlendableIngredient>(ChemIds.DriedHerb, new BlendableIngredient(herbComposition));
            #endregion

            #region register-filter-cartridge
            WaterFilterContent.Cartridge(
                writer: items,
                id: ChemIds.FineCarbonFilter,
                height: 2,
                durability: 300,
                rechargeable: true,
                minimumParticleSize: 15,
                recoveryPerNight: 40,
                wearPricing: FilterWearPricing.HalfAtZero);
            #endregion

            #region register-recovery-module-item
            var recoveryModule = new ItemDefinition(ChemIds.SapRecoveryModule, ShapeGrid.Rectangle(1, 4))
            {
                DefaultName = "Sap Recovery Module",
                DefaultUnitValue = 220
            };
            items.Register(recoveryModule);
            items.SetSharedComponent<ISolventRecovery>(ChemIds.SapRecoveryModule, new SapRecoveryModule(sap));
            #endregion

            _ = flask;
        });
    }

    private static void RegisterRecipes(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.ChemicalRecipes, recipes =>
        {
            Chemical sap = recipes.Chemicals.Get(ChemIds.HerbalSap);
            Chemical alcohol = recipes.Chemicals.Get(ChemIds.Alcohol);
            Chemical resin = recipes.Chemicals.Get(ChemIds.HerbalResin);

            #region recipe-formula
            var formula = new ReactionFormula(
                inputs: new[]
                {
                    new ChemicalAmount(sap, 1000),
                    new ChemicalAmount(alcohol, 500)
                },
                outputs: new[]
                {
                    new ChemicalAmount(resin, 600)
                },
                maximumBatchesPerRound: 5,
                energyMillijoulesPerBatch: -12_000);

            recipes.Register(formula.ToRecipe(
                id: ChemIds.ResinSynthesis,
                order: 60,
                temperature: new ChemicalRecipeEntryTemperature(NumberRelation.MoreOrEqual, 60)));
            #endregion

            #region recipe-callback
            recipes.Register(new ChemicalRecipe(
                id: ChemIds.SapConcentrate,
                order: 45,
                entryComponents: new[] { sap },
                calculateNext: reaction =>
                {
                    int available = reaction.GetAmount(sap);
                    int consumed = Math.Min(available, Math.Max(500, available / 10));
                    int produced = (int)Math.Round(consumed * 0.4);
                    reaction.TryConvert(sap, consumed, resin, produced);
                },
                entryTemperature: new ChemicalRecipeEntryTemperature(NumberRelation.MoreOrEqual, 75)));
            #endregion
        });
    }

    #region extend-purifier
    private static void ExtendPurifier(RegistrationPlan plan)
    {
        plan.OnPostRegister(BuiltInFlows.Items, items =>
        {
            if (!items.Items.TryGet(PurifierRules.PurifierId, out var def) || def is not PurifierDefinition purifier)
                return;

            Chemical sap = items.Chemicals.Get(ChemIds.HerbalSap);
            purifier.AddContaminant(new PurifierContaminant(sap, particleSize: 18, removeLast: false));
        });
    }
    #endregion
}
