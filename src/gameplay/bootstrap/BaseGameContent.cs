using System;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Settings;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

/// <summary>Contributions bundled with the game, including those supplied by the presentation host.</summary>
internal sealed class BaseGameContent : ContentMod
{
    private readonly Action<RegistrationPlan> configurePresentation;
    private readonly Func<ResourceId, string, string, string, I18n.TextRef> openingText;
    private readonly ProbablyOverhaul.Unity.Visuals.ISpriteLayerSource liquidSprites;
    internal BaseGameContent(Action<RegistrationPlan> configurePresentation = null,
        Func<ResourceId, string, string, string, I18n.TextRef> openingText = null, ProbablyOverhaul.Unity.Visuals.ISpriteLayerSource liquidSprites = null) : base(ResourceId.VanillaSource)
    {
        this.configurePresentation = configurePresentation;
        this.openingText = openingText;
        this.liquidSprites = liquidSprites;
    }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.PlayerProperties, writer =>
            writer.Define(ShopPlayerProperties.Luck, 0, static (left, right) => checked(left + right)));
        plan.OnRegister(BuiltInFlows.Settings, context=>
        {
            var texts = context.Texts.ForSource(context.Source);
            var chemistry = context.Chemistry;
            var inventory=context.RegisterSettingGroup("inventory");
            context.RegisterSetting("inventory/follow_layout",false,group:inventory);
            var chemGroup = context.RegisterSettingGroup("chemistry",
                label: texts.Bind(new ResourceId(context.Source, "setting_group", "chemistry"), "label", "Chemistry"));
            var vanillaBoiling = context.RegisterSetting("chemistry/vanilla_boiling", false,
                apply: enabled => chemistry.UseVanillaBoiling = enabled,
                group: chemGroup,
                slot: new SettingSlot<BoolSetting>(new BoolSetting()));
            vanillaBoiling.Label = texts.Bind(vanillaBoiling.Id, "label", "Vanilla Boiling Behavior");
            vanillaBoiling.Description = texts.Bind(vanillaBoiling.Id, "description",
                "Use vanilla percentage evaporation without latent heat or boiling-point clamping.");
            vanillaBoiling.ShowInGameOptions = true;
        });
        plan.OnRegister(BuiltInFlows.MachineSectionTypes, w => Shop.MachineSectionTypes.RegisterDefaults(w.Register));
        StandardTextEffects.Configure(plan);
        plan.OnRegister(BuiltInFlows.Assets, writer => GameDataFiles.Declare(writer.RegisterFile));
        GameAudio.Configure(plan);
        ShopCassettePlayer.Register(plan);
        plan.OnPostRegister(BuiltInFlows.Items,GameItemSoundBindings.Register);
        ShopPublicServices.Configure(plan);
        ShopRunStatisticsRegistration.Configure(plan);
        ShopNightServices.RegisterNightServices(plan);
        IssuedDocuments.Register(plan);
        AppraisalContent.Register(plan);
        MarketContent.Register(plan);
        TradeRestrictions.Register(plan);
        PerfumeInfluence.Configure(plan);
        PlayerTradeTerms.Register(plan);
        DefaultCounterSecurityRules.Register(plan);
        CounterSecuritySession.Register(plan);
        CounterMerchants.Register(plan);
        FirearmLicensing.Register(plan);
        ArmorStock.Register(plan);
        ArmorEquipmentContent.Configure(plan);
        Medical.DressingMaterials.Configure(plan);
        Scavenging.ScavengingContent.Configure(plan);
        Scavenging.HiddenStashContent.Configure(plan);
        Scavenging.ScavengingInjuries.Configure(plan);
        OutingNightReport.Configure(plan);
        Nutrition.TreatableAddictions.Configure(plan);
        SentinelIllness.Configure(plan);
        SalvageContent.Register(plan);
        WeeklyLotteryContent.Register(plan, liquidSprites);
        RetailFacilityContent.Register(plan);
        OutOfStockSign.Configure(plan);
        StorageBayExpansion.Register(plan);
        AdditionalShopOrders.Register(plan);
        FactionTradeReputation.Configure(plan);
        Story.Content.OdinContact.Configure(plan);
        BaseGameLiquids.Configure(plan);
        StockWaterTreatment.Configure(plan);
        plan.OnRegister(BuiltInFlows.Categories, w => w.RegisterCategory("contraband").TooltipColor = "#C07D7D");
        ProbablyOverhaul.Story.Content.ShopStoryContent.Configure(plan);
        NewGame.OpeningSupplies.Configure(plan);
        FarmConnections.Configure(plan);
        plan.OnRegister(BuiltInFlows.Items, WaterMerchantTools.Register);
        BottlePrinterDefinition.Configure(plan, openingText);
        NewGame.ShopOpenings.Configure(plan, openingText);
        NewGame.CustomDifficultyContent.Configure(plan, openingText);
        Perks.SpecialistContent.Register(plan);
        plan.OnRegister(BuiltInFlows.Categories, w => w.RegisterCategory("basic_material"));
        Medical.MedicalConsumables.Configure(plan);
        ShopChemicalProduct.Configure(plan);
        BlackPowderContent.Configure(plan);
        PowerSourceContent.Configure(plan, openingText);
        Machines.ChargingEquipment.Configure(plan, liquidSprites);
        WaterFilterContent.Configure(plan);
        LiquidContainerContent.Configure(plan, openingText, liquidSprites);
        PipetteContent.Configure(plan, liquidSprites);
        AgricultureContent.ConfigureFarms(plan, liquidSprites);
        plan.OnRegister(BuiltInFlows.Categories, w => w.RegisterCategory("access_card"));
        Manufacturing.Desequencer.Configure(plan);
        AgricultureContent.ConfigureGenetics(plan, liquidSprites);
        Blender.Configure(plan);
        LaboratoryEquipment.Configure(plan, openingText);
        AugmentationContent.Configure(plan);
        Recycling.RecyclingContent.Configure(plan);
        PrintingContent.Configure(plan, openingText, liquidSprites);
        Manufacturing.PrecisionToolContent.Configure(plan);
        Manufacturing.ProgrammablePrintChipContent.Configure(plan);
        Manufacturing.HackedKeycardContent.Configure(plan);
        Machines.ModuleProgrammerContent.Configure(plan);
        Machines.RepackagerContent.Configure(plan);
        Reloading.ReloadItemsContent.Register(plan, liquidSprites);
        Reloading.ReloadNetworkContent.Register(plan);
        Salvage.RuinedMachinePartsContent.Register(plan, liquidSprites);
        Salvage.RuinedMachineNetworkContent.Register(plan);
        plan.OnRegister(BuiltInFlows.Categories, w => { w.RegisterCategory("standard_machine").ShowInTooltip = false; w.RegisterCategory("manufacture").ShowInTooltip = false; });
        PurifierRules.Configure(plan, openingText);
        Purifier.GutterflowPressContent.Configure(plan);
        WineContent.Configure(plan, openingText, liquidSprites);
        Nutrition.FridgeDefinition.Configure(plan);
        DepartmentStock.Configure(plan);
        Machines.HeavyEquipment.Configure(plan);
        Trading.ItemAcquisition.Register(plan);
        Manufacturing.Furnace.Configure(plan);
        ItemTooltipText.Configure(plan, openingText);
        Presentation.TooltipBlocks.Configure(plan);
        Presentation.CustomerTooltipBlocks.Configure(plan);
        Presentation.ControlTooltipBlocks.Configure(plan);
        Presentation.ShopTooltipPresenters.Configure(plan);
        configurePresentation?.Invoke(plan);
    }
}
