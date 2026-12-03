using System;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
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
        plan.OnRegister(BuiltInFlows.PlayerProperties, w => w.Define(ShopPlayerProperties.SaleMultiplier, 1m,
            (a, b) => checked(a * b), new Settings.SettingCodec<decimal>(Settings.SettingCodecs.Decimal.Write,
                Settings.SettingCodecs.Decimal.TryRead, value => value >= 0)));
        plan.OnRegister(BuiltInFlows.Settings, context=>
        {
            var inventory=context.RegisterSettingGroup("inventory");
            context.RegisterSetting("inventory/follow_layout",false,group:inventory);
        });
        StandardTextEffects.Configure(plan);
        plan.OnRegister(BuiltInFlows.Assets, writer => GameDataFiles.Declare(writer.RegisterFile));
        GameAudio.Configure(plan);
        ShopCassettePlayer.Register(plan);
        plan.OnPostRegister(BuiltInFlows.Items,GameItemSoundBindings.Register);
        ShopPublicServices.Configure(plan);
        ShopNightServices.RegisterNightServices(plan);
        IssuedDocuments.Register(plan);
        AppraisalContent.Register(plan);
        MarketContent.Register(plan);
        TradeRestrictions.Register(plan);
        PerfumeInfluence.Configure(plan);
        ShopPlayerProperties.RegisterTradePenalty(plan);
        DefaultCounterSecurityRules.Register(plan);
        CounterSecuritySession.Register(plan);
        CounterMerchants.Register(plan);
        FirearmLicensing.Register(plan);
        ArmorStock.Register(plan);
        Medical.DressingMaterials.Configure(plan);
        Scavenging.ScavengingInjuries.Configure(plan);
        OutingNightReport.Configure(plan);
        SubstanceNightReport.Configure(plan);
        SentinelIllness.Configure(plan);
        SalvageContent.Register(plan);
        WeeklyLotteryContent.Register(plan);
        RetailFacilityContent.Register(plan);
        StorageBayExpansion.Register(plan);
        AdditionalShopOrders.Register(plan);
        FactionTradeReputation.Configure(plan);
        Story.Content.OdinContact.Configure(plan);
        BaseGameLiquids.Configure(plan);
        plan.OnRegister(BuiltInFlows.Categories, w => w.RegisterCategory("contraband").TooltipColor = "#C07D7D");
        ProbablyOverhaul.Story.Content.ShopStoryContent.Configure(plan);
        NewGame.OpeningSupplies.Configure(plan);
        FarmConnections.Configure(plan);
        plan.OnRegister(BuiltInFlows.Items, WaterMerchantTools.Register);
        BottlePrinterDefinition.Configure(plan, openingText);
        NewGame.ShopOpenings.Configure(plan, openingText);
        plan.OnRegister(BuiltInFlows.Categories, w => w.RegisterCategory("basic_material"));
        Medical.MedicalConsumables.Configure(plan);
        ShopChemicalProduct.Configure(plan);
        PowerSourceContent.Configure(plan, openingText);
        Machines.ChargingEquipment.Configure(plan, liquidSprites);
        WaterFilterContent.Configure(plan);
        LiquidContainerContent.Configure(plan, openingText, liquidSprites);
        AgricultureContent.ConfigureFarms(plan, liquidSprites);
        plan.OnRegister(BuiltInFlows.Categories, w => w.RegisterCategory("access_card"));
        plan.OnRegister(BuiltInFlows.Items, Manufacturing.Desequencer.Register);
        AgricultureContent.ConfigureGenetics(plan, liquidSprites);
        Blender.Configure(plan);
        LaboratoryEquipment.Configure(plan, openingText);
        AugmentationContent.Configure(plan);
        PrintingContent.Configure(plan, openingText, liquidSprites);
        plan.OnRegister(BuiltInFlows.Categories, w => { w.RegisterCategory("standard_machine").ShowInTooltip = false; w.RegisterCategory("manufacture").ShowInTooltip = false; });
        plan.OnRegister(BuiltInFlows.Items, w => PurifierRules.Register(w, openingText));
        WineContent.Configure(plan, openingText, liquidSprites);
        Nutrition.FridgeDefinition.Configure(plan);
        DepartmentStock.Configure(plan);
        Machines.HeavyEquipment.Configure(plan);
        Trading.ItemAcquisition.Register(plan);
        plan.OnRegister(BuiltInFlows.Items, Manufacturing.Furnace.Register);
        ItemTooltipText.Configure(plan, openingText);
        configurePresentation?.Invoke(plan);
    }
}
