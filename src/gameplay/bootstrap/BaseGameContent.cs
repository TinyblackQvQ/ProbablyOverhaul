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
        plan.OnRegister(BuiltInFlows.Chemicals, BaseGameLiquids.Register);
        plan.OnRegister(BuiltInFlows.ChemicalRecipes, WaterReactions.Register);
        plan.OnRegister(BuiltInFlows.ChemicalRecipes, MixtureReactions.Register);
        plan.OnRegister(BuiltInFlows.Categories, w => w.RegisterCategory("contraband").TooltipColor = "#C07D7D");
        ProbablyOverhaul.Story.Content.ShopStoryContent.Configure(plan);
        NewGame.OpeningSupplies.Configure(plan);
        FarmConnections.Configure(plan);
        plan.OnRegister(BuiltInFlows.Items, WaterMerchantTools.Register);
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            var id = new ResourceId(w.Source, "machine", "bottle_printer");
            I18n.TextRef Hint(string field, string fallback) => openingText?.Invoke(id, field, "mech_bottle_printer_tooltip_" + field, fallback)
                ?? w.Texts.ForSource(w.Source).Bind(id, field, fallback);
            var printer = new BottlePrinterDefinition(new[] {
                Hint("print_small", "Small bottle: {0} power"), Hint("print_normal", "Normal bottle: {0} power"),
                Hint("print_large", "Large bottle: {0} power"), Hint("upgrade", "Expansion: {0}/{1} electronics") });
            w.Register(printer);
            w.SetWindowBuilder(printer.Id, new BottlePrinterWindowBuilder());
        });
        NewGame.ShopOpenings.Configure(plan, openingText);
        plan.OnRegister(BuiltInFlows.Categories, w => w.RegisterCategory("basic_material"));
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            StockItem.Define(w, "salve", "Healing Salve", 80, "Items/items_medical", "salve", 2, 2, null, "medical");
            StockItem.Define(w, "pink_injector", "Pink Injector", 50, "Items/items_medical", "injector_pink", 4, 1,
                b => b.Add<IPlayerItemUse>(new NarcoticUse()), "medical", "narcotic", "substance");
            var immunivax = StockItem.Define(w, "large_purple_injector", "Immunivax", 160, "Items/items_medical", "injector_purple_large", 4, 1, b =>
            {
                var dose = new Immunivax(); b.Add<IImmunivax>(dose); b.Add<IPlayerItemUse>(dose);
                b.Add<IItemAppraisal>(dose); b.Add<IInspectionLayers>(dose); b.Add<Items.IItemUnitValue>(dose); b.Add<IEditableItemLabel>(dose);
            }, "medical");
            var injectorTexts = w.Texts.ForSource(w.Source);
            var name = injectorTexts.Bind(immunivax.Id, "name", immunivax.DefaultName);
            var suffixes = new System.Collections.Generic.Dictionary<string,I18n.TextRef>();
            foreach (var status in new[] { "expired", "counterfeit", "unusable" })
                suffixes.Add(status, injectorTexts.Bind(new ResourceId("ps","localization","Mechanic"),"mech_suffix_" + status,"(" + status + ")"));
            immunivax.NameSource = item => suffixes.TryGetValue(item.Get<IItemAppraisal>().ClaimedState,out var suffix) ? name.Value + " " + suffix.Value : name.Value;
            StockItem.Define(w, "black_injector", "Synaprest", 350, "Items/items_medical", "injector_black", 4, 1,
                b => b.Add<IPlayerItemUse>(new PlayerConsumable(PlayerConsumable.HasAddiction,PlayerConsumable.Synaprest)), "medical", "luxury_item");
        });
        ShopChemicalProduct.Configure(plan);
        PowerSourceContent.Configure(plan, openingText);
        Machines.ChargingEquipment.Configure(plan, liquidSprites);
        WaterFilterContent.Configure(plan);
        LiquidContainerContent.Configure(plan, openingText, liquidSprites);
        HusbandryContent.Configure(plan);
        HydroponicRules.Configure(plan, liquidSprites);
        BloomberryContent.Configure(plan);
        CoffeeContent.Configure(plan);
        HydroreedContent.Configure(plan);
        FieldCrops.Configure(plan);
        plan.OnRegister(BuiltInFlows.Categories, w => w.RegisterCategory("access_card"));
        plan.OnRegister(BuiltInFlows.Items, Manufacturing.Desequencer.Register);
        plan.OnRegister(BuiltInFlows.Items, (w,results) => DnaManipulator.Register(w,results.Get(AgricultureFlows.PlantGenes)));
        plan.OnRegister(BuiltInFlows.Items, PlantAnalyser.Register);
        plan.OnRegister(BuiltInFlows.Items, GeneScanner.Register);
        PlantCanopy.RegisterStock(plan, liquidSprites);
        Blender.Configure(plan);
        LaboratoryEquipment.Configure(plan, openingText);
        AugmentationContent.Configure(plan);
        PrintingContent.Configure(plan, openingText, liquidSprites);
        plan.OnRegister(BuiltInFlows.Categories, w => { w.RegisterCategory("standard_machine").ShowInTooltip = false; w.RegisterCategory("manufacture").ShowInTooltip = false; });
        plan.OnRegister(BuiltInFlows.Items, w => PurifierRules.Register(w, openingText));
        plan.OnRegister(BuiltInFlows.Categories, WineContent.RegisterCategories);
        plan.OnRegister(BuiltInFlows.Items, w => WineContent.Register(w, openingText, liquidSprites));
        plan.OnRegister(BuiltInFlows.WineRecipes, WineRecipes.RegisterRecipes);
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            var fridge = new Nutrition.FridgeDefinition(w);
            w.Register(fridge);
            w.SetWindowBuilder(fridge.Id, ItemInventoryWindow.FromItem);
            Nutrition.RefrigeratedGoods.Register(w);
        });
        plan.OnRegister(BuiltInFlows.Categories, w =>
        {
            foreach (var category in new[] { "chemical_supplies", "munition", "midline", "medical_tool", "machine" }) w.RegisterCategory(category);
        });
        plan.OnRegister(BuiltInFlows.Items, DepartmentStock.Register);
        plan.OnPostRegister(BuiltInFlows.Items, DepartmentStock.RegisterProvenance);
        Machines.HeavyEquipment.Configure(plan);
        Trading.ItemAcquisition.Register(plan);
        plan.OnRegister(BuiltInFlows.Items, Manufacturing.Furnace.Register);
        plan.OnRegister(BuiltInFlows.Items, writer =>
        {
            foreach (var definition in ((Items.ItemDefinitions)writer.Items).Definitions)
                if (definition.Id.Source == ResourceId.VanillaSource) StockItem.BindText(definition, writer.Texts.ForSource(definition.Id.Source));
            ItemTooltipText.Register(writer, openingText ?? ((id, field, _, literal) =>
                writer.Texts.ForSource(id.Source).Bind(id, field, literal)));
        });
        configurePresentation?.Invoke(plan);
    }
}
