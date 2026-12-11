using System.Collections.Generic;
using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Settings;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;

namespace ProbablyOverhaul.Content;

public static class BuiltInFlows
{
    public static readonly ContentFlow<CategoryWriter, CategoryRegistry> Categories =
        new(Id("categories"));
    public static readonly ContentFlow<ItemWriter, IItemRegistry> Items =
        new(Id("items"));
    public static readonly ContentFlow<DefinitionWriter<SceneDefinition>, SceneRegistry> Scenes =
        new(Id("scenes"));

    private static ResourceId Id(string name) => new(ResourceId.VanillaSource, "flow", name);

    public static readonly ContentFlow<AssetWriter, AssetCatalog> Assets = new(Id("assets"));
    public static readonly ContentFlow<DefinitionWriter<Shop.CassetteTrackDefinition>, PublishedDefinitions<Shop.CassetteTrackDefinition>> CassetteTracks =
        new(Id("cassette_tracks"));
    public static readonly ContentFlow<AudioWriter, AudioCatalog> Audio = new(Id("audio"));

    public static readonly ContentFlow<SettingsWriter, SettingsRegistry> Settings =
        new(Id("settings"));

    public static readonly ContentFlow<DefinitionWriter<TextEffectDefinition>, IReadOnlyDictionary<ResourceId, TextEffectDefinition>> TextEffects =
        new(Id("text_effects"));

    public static readonly ContentFlow<ChemicalWriter, ChemicalCatalog> Chemicals =
        new(Id("chemicals"));
    public static readonly ContentFlow<ChemicalRecipeWriter, ChemicalScheduler> ChemicalRecipes =
        new(Id("chemical_recipes"));

    public static readonly ContentFlow<DefinitionWriter<StartingScenarioDefinition>, NewGameCatalog> StartingScenarios =
        new(Id("starting_scenarios"));
    public static readonly ContentFlow<DefinitionWriter<DifficultySectionDefinition>, IReadOnlyList<DifficultySectionDefinition>> DifficultySections =
        new(Id("difficulty_sections"));
    public static readonly ContentFlow<DefinitionWriter<DifficultySettingDefinition>, IReadOnlyList<DifficultySettingDefinition>> DifficultySettings =
        new(Id("difficulty_settings"));
    public static readonly ContentFlow<DefinitionWriter<DifficultyDefinition>, NewGameCatalog> Difficulties =
        new(Id("difficulties"));

    public static readonly ContentFlow<PlayerPropertyWriter, PlayerPropertyRegistry> PlayerProperties = PlayerPropertyRegistration.Flow;
    public static readonly ContentFlow<DefinitionWriter<PerkDefinition>, PerkRegistry> Perks =
        new(Id("perks"));

    public static readonly ContentFlow<DefinitionWriter<InspectionGraphic>, IReadOnlyDictionary<ResourceId,InspectionGraphic>> InspectionGraphics = new(Id("inspection_graphics"));
    public static readonly ContentFlow<Gameplay.AppraisalProfileWriter, Gameplay.PublishedAppraisalProfiles> AppraisalProfiles = new(Id("appraisal_profiles"));
    public static readonly ContentFlow<DefinitionWriter<AppraisalTypeDefinition>, IReadOnlyDictionary<ResourceId,AppraisalTypeDefinition>> AppraisalTypes = new(Id("appraisal_types"));
    public static readonly ContentFlow<DefinitionWriter<VendingGoodsRule>, IReadOnlyList<VendingGoodsRule>> VendingGoods = new(Id("vending_goods"));
    public static readonly ContentFlow<DefinitionWriter<FountainSale>, IReadOnlyList<FountainSale>> FountainSales = new(Id("fountain_sales"));
    public static readonly ContentFlow<DefinitionWriter<EquipmentOrderDefinition>, PublishedDefinitions<EquipmentOrderDefinition>> EquipmentOrders = new(Id("equipment_orders"));
    public static readonly ContentFlow<DefinitionWriter<ShopOrderDefinition>, PublishedDefinitions<ShopOrderDefinition>> ShopOrders = new(Id("shop_orders"));
    public static readonly ContentFlow<DefinitionWriter<OutingEventDefinition>, IReadOnlyDictionary<ResourceId, OutingEventDefinition>> OutingEvents = new(Id("outing_events"));
    public static readonly ContentFlow<DefinitionWriter<CommissaryProduct>, IReadOnlyDictionary<ResourceId, CommissaryProduct>> CommissaryProducts = new(Id("commissary_products"));
    public static readonly ContentFlow<DefinitionWriter<MarketEventDefinition>, PublishedDefinitions<MarketEventDefinition>> MarketEvents = new(Id("market_events"));
    public static readonly ContentFlow<DefinitionWriter<NightServiceDefinition>, IReadOnlyList<NightServiceDefinition>> NightServices = new(Id("night_services"));
    public static readonly ContentFlow<DefinitionWriter<WantedNotice>, PublishedDefinitions<WantedNotice>> WantedNotices = new(Id("wanted_notices"));
    public static readonly ContentFlow<DefinitionWriter<Players.FactionDefinition>, IReadOnlyList<Players.FactionDefinition>> Factions = new(Id("factions"));
    public static readonly ContentFlow<DefinitionWriter<PhoneContactDefinition>, IReadOnlyList<PhoneContactDefinition>> PhoneContacts = new(Id("phone_contacts"));
    public static readonly ContentFlow<DefinitionWriter<BarterStockOption>, BarterStockCatalog> BarterStock =
        new(Id("barter_stock"));
    public static readonly ContentFlow<DefinitionWriter<CustomerDefinition>, IReadOnlyList<CustomerDefinition>> Customers =
        new(Id("customers"));
    public static readonly ContentFlow<DefinitionWriter<Manufacturing.FirearmDisassemblyRecipe>, PublishedDefinitions<Manufacturing.FirearmDisassemblyRecipe>> FirearmDisassemblyRecipes =
        new(Id("firearm_disassembly_recipes"));
    public static readonly ContentFlow<DefinitionWriter<Machines.RepackagerDefinition>, PublishedDefinitions<Machines.RepackagerDefinition>> RepackagerDefinitions =
        new(Id("repackager_definitions"));
    public static readonly ContentFlow<DefinitionWriter<Manufacturing.ProgrammableChipPolicyDefinition>, PublishedDefinitions<Manufacturing.ProgrammableChipPolicyDefinition>> ProgrammableChipPolicies =
        new(Id("programmable_chip_policies"));
    public static readonly ContentFlow<DefinitionWriter<Machines.ModuleProgrammerDefinition>, PublishedDefinitions<Machines.ModuleProgrammerDefinition>> ModuleProgrammerDefinitions =
        new(Id("module_programmer_definitions"));
    public static readonly ContentFlow<DefinitionWriter<Manufacturing.KeycardLockMappingDefinition>, PublishedDefinitions<Manufacturing.KeycardLockMappingDefinition>> KeycardLockMappings =
        new(Id("keycard_lock_mappings"));
    public static readonly ContentFlow<DefinitionWriter<Scavenging.HiddenStashPolicyDefinition>, PublishedDefinitions<Scavenging.HiddenStashPolicyDefinition>> HiddenStashPolicies =
        new(Id("hidden_stash_policies"));
    public static readonly ContentFlow<DefinitionWriter<Shop.ArmorItemDefinition>, PublishedDefinitions<Shop.ArmorItemDefinition>> ArmorDefinitions =
        new(Id("armor_definitions"));
    public static readonly ContentFlow<DefinitionWriter<Chemistry.ShopWaterSourceDefinition>, IReadOnlyList<Chemistry.ShopWaterSourceDefinition>> ShopWaterSources =
        new(Id("shop_water_sources"));
    public static readonly ContentFlow<DefinitionWriter<Shop.EquipmentSupplyPolicyDefinition>, PublishedDefinitions<Shop.EquipmentSupplyPolicyDefinition>> EquipmentSupplyPolicies =
        new(Id("equipment_supply_policies"));
    public static readonly ContentFlow<DefinitionWriter<Perks.SpecialistGroupDefinition>, PublishedDefinitions<Perks.SpecialistGroupDefinition>> SpecialistGroups =
        new(Id("specialist_groups"));
    public static readonly ContentFlow<DefinitionWriter<Perks.NightEatingCalorieRule>, IReadOnlyList<Perks.NightEatingCalorieRule>> NightEatingCalorieRules =
        new(Id("night_eating_calorie_rules"));
    public static readonly ContentFlow<DefinitionWriter<Perks.NightEatingPolicyDefinition>, PublishedDefinitions<Perks.NightEatingPolicyDefinition>> NightEatingPolicies =
        new(Id("night_eating_policies"));
    public static readonly ContentFlow<DefinitionWriter<NetworkUpgradeDefinition>, PublishedDefinitions<NetworkUpgradeDefinition>> NetworkUpgrades = new(Id("network_upgrades"));
    public static readonly ContentFlow<DefinitionWriter<Shop.PermitGuaranteedChipDefinition>, PublishedDefinitions<Shop.PermitGuaranteedChipDefinition>> PermitGuaranteedChips =
        new(Id("permit_guaranteed_chips"));
    public static readonly ContentFlow<DefinitionWriter<PhoneServiceDefinition>, IReadOnlyList<PhoneServiceDefinition>> PhoneServices =
        new(Id("phone_services"));
    public static readonly ContentFlow<DefinitionWriter<OutsideDestinationDefinition>, IReadOnlyList<OutsideDestinationDefinition>> OutsideDestinations =
        new(Id("outside_destinations"));

    public static readonly ContentFlow<DefinitionWriter<StoryEventDefinition>, StoryCatalog> StoryEvents = StoryRegistration.Flow;

    public static readonly ContentFlow<WineRecipeWriter, WineRecipeCatalog> WineRecipes =
        new(Id("wine_recipes"));

    public static readonly ContentFlow<DefinitionWriter<Gameplay.WaterTreatmentRule>, Gameplay.WaterTreatmentCatalog> WaterTreatments =
        new(Id("water_treatments"));

    public static readonly ContentFlow<DefinitionWriter<Nutrition.RefrigeratedProductRule>, PublishedDefinitions<Nutrition.RefrigeratedProductRule>> RefrigeratedGoods =
        new(Id("refrigerated_goods"));

    public static readonly ContentFlow<DefinitionWriter<Machines.MachineManualDefinition>, Machines.MachineManualCatalog> MachineManuals =
        new(Id("machine_manuals"));
    public static readonly ContentFlow<DefinitionWriter<Shop.MachineSectionType>, PublishedDefinitions<Shop.MachineSectionType>> MachineSectionTypes =
        new(Id("machine_section_types"));

    public static readonly ContentFlow<DefinitionWriter<Manufacturing.KeycardProgramDefinition>, PublishedDefinitions<Manufacturing.KeycardProgramDefinition>> KeycardPrograms =
        new(Id("keycard_programs"));

    public static readonly ContentFlow<DefinitionWriter<Manufacturing.PrintProgramDefinition>, PublishedDefinitions<Manufacturing.PrintProgramDefinition>> PrintPrograms =
        new(Id("print_programs"));

    public static readonly ContentFlow<DefinitionWriter<Reloading.ReloadRecipeDefinition>, PublishedDefinitions<Reloading.ReloadRecipeDefinition>> ReloadRecipes =
        new(Id("reload_recipes"));

    public static readonly ContentFlow<DefinitionWriter<Salvage.RuinedMachineTierDefinition>, PublishedDefinitions<Salvage.RuinedMachineTierDefinition>> RuinedMachineTiers =
        new(Id("ruined_machine_tiers"));

    public static readonly ContentFlow<DefinitionWriter<Salvage.RuinedMachineLayoutDefinition>, PublishedDefinitions<Salvage.RuinedMachineLayoutDefinition>> RuinedMachineLayouts =
        new(Id("ruined_machine_layouts"));
    public static readonly ContentFlow<DefinitionWriter<Recycling.MaterialCompactorKindDefinition>, Recycling.MaterialCompactorCatalog> MaterialCompactorKinds =
        new(Id("material_compactor_kinds"));
    public static readonly ContentFlow<DefinitionWriter<Recycling.RecycleRecipeDefinition>, PublishedDefinitions<Recycling.RecycleRecipeDefinition>> RecycleRecipes =
        new(Id("recycle_recipes"));
    public static readonly ContentFlow<DefinitionWriter<Recycling.RecycleRecoveryRuleDefinition>, PublishedDefinitions<Recycling.RecycleRecoveryRuleDefinition>> RecycleRecoveryRules =
        new(Id("recycle_recovery_rules"));

    public static readonly ContentFlow<DefinitionWriter<Manufacturing.BottlePrinterRecipeDefinition>, PublishedDefinitions<Manufacturing.BottlePrinterRecipeDefinition>> BottlePrinterRecipes =
        new(Id("bottle_printer_recipes"));

    public static readonly ContentFlow<DefinitionWriter<Trading.ManufacturerDefinition>, PublishedDefinitions<Trading.ManufacturerDefinition>> Manufacturers =
        new(Id("manufacturers"));

    public static readonly ContentFlow<DefinitionWriter<Story.Content.CharacterCalendarEntry>, PublishedDefinitions<Story.Content.CharacterCalendarEntry>> StoryCalendar =
        new(Id("story_calendar"));

    public static readonly ContentFlow<DefinitionWriter<Story.Content.CustomerReceptionProfileDefinition>, PublishedDefinitions<Story.Content.CustomerReceptionProfileDefinition>> CustomerProfiles =
        new(Id("customer_profiles"));

    public static readonly ContentFlow<DefinitionWriter<Trading.BargainingRulesDefinition>, PublishedDefinitions<Trading.BargainingRulesDefinition>> BargainingRules =
        new(Id("bargaining_rules"));

    public static readonly ContentFlow<DefinitionWriter<Shop.CounterSecurityPolicyDefinition>, PublishedDefinitions<Shop.CounterSecurityPolicyDefinition>> CounterSecurityPolicies =
        new(Id("counter_security_policies"));

    public static readonly ContentFlow<DefinitionWriter<Shop.AppraisalPolicyDefinition>, PublishedDefinitions<Shop.AppraisalPolicyDefinition>> AppraisalPolicies =
        new(Id("appraisal_policies"));

    public static readonly ContentFlow<DefinitionWriter<Shop.TradeFeedbackPolicyDefinition>, PublishedDefinitions<Shop.TradeFeedbackPolicyDefinition>> TradeFeedbackPolicies =
        new(Id("trade_feedback_policies"));

    public static readonly ContentFlow<DefinitionWriter<TooltipBlockDefinition>, PublishedDefinitions<TooltipBlockDefinition>> TooltipBlocks =
        new(Id("tooltip_blocks"));

    public static readonly ContentFlow<DefinitionWriter<CustomerTooltipBlockDefinition>, PublishedDefinitions<CustomerTooltipBlockDefinition>> CustomerTooltipBlocks =
        new(Id("customer_tooltip_blocks"));

    public static readonly ContentFlow<DefinitionWriter<ControlTooltipBlockDefinition>, PublishedDefinitions<ControlTooltipBlockDefinition>> ControlTooltipBlocks =
        new(Id("control_tooltip_blocks"));
    public static readonly ContentFlow<DefinitionWriter<Manufacturing.GunModPlacementContribution>, Manufacturing.GunModPlacementRegistry> GunModPlacements =
        new(Id("gun_mod_placements"));

    public static readonly ContentFlow<DefinitionWriter<Shop.GunModCaliberDefinition>, PublishedDefinitions<Shop.GunModCaliberDefinition>> GunModCalibers =
        new(Id("gun_mod_calibers"));

    public static readonly ContentFlow<DefinitionWriter<Shop.GunOrderFactionDefinition>, PublishedDefinitions<Shop.GunOrderFactionDefinition>> GunOrderFactions =
        new(Id("gun_order_factions"));

    public static readonly ContentFlow<DefinitionWriter<Shop.GunOrderRewardChipDefinition>, PublishedDefinitions<Shop.GunOrderRewardChipDefinition>> GunOrderRewardChips =
        new(Id("gun_order_reward_chips"));

    public static readonly ContentFlow<DefinitionWriter<Shop.GunOrderBulkGoodDefinition>, PublishedDefinitions<Shop.GunOrderBulkGoodDefinition>> GunOrderBulkGoods =
        new(Id("gun_order_bulk_goods"));

    public static readonly ContentFlow<DefinitionWriter<Shop.GunOrderRegisteredGunDefinition>, PublishedDefinitions<Shop.GunOrderRegisteredGunDefinition>> GunOrderRegisteredGuns =
        new(Id("gun_order_registered_guns"));

    public static readonly ContentFlow<DefinitionWriter<TooltipPresenterDefinition>, PublishedDefinitions<TooltipPresenterDefinition>> TooltipPresenters =
        new(Id("tooltip_presenters"));

    internal static void Define(FlowSchedule<ContentContext> schedule, ContentRegistration content, JObject savedSettings)
    {
        var plan = new RegistrationPlan(schedule, ResourceId.VanillaSource);
        try { Define(plan, content, savedSettings); }
        finally { plan.Close(); }
    }

    private static void Define(RegistrationPlan plan, ContentRegistration content, JObject savedSettings)
    {
        ContentFlow previous = null;
        void InSequence(FlowOrdering flow)
        {
            if (previous != null) flow.After(previous);
            previous = flow.Key;
        }
        void Add<TWriter, TResult>(ContentFlow<TWriter, TResult> key, Func<ContentContext, TWriter> open,
            Func<TResult> complete, Action publish = null) =>
            InSequence(plan.Define(key, open, complete, publish));
        void Definitions<T, TResult>(ContentFlow<DefinitionWriter<T>, TResult> key, Action<T> register,
            Func<TResult> complete, Action publish = null, Action<ContentContext, T> onRegistered = null)
            where T : class, IContentDefinition =>
            Add(key, c => new DefinitionWriter<T>(c, register, onRegistered), complete, publish);

        Add(Settings, c => new SettingsWriter(c), () => { content.Settings.Publish(savedSettings); return content.Settings; });
        InSequence(plan.DefineDefinitions(TextEffects));
        Add(Assets, c => new AssetWriter(c), () => content.Assets);
        InSequence(plan.DefineDefinitions(CassetteTracks));
        var audio = new Audio.AudioCatalog();
        Add(BuiltInFlows.Audio, c => new Audio.AudioWriter(c, audio), () => audio);
        Add(Categories, c => new CategoryWriter(c), () => { content.Categories.Close(); return content.Categories; });
        Add(Chemicals, c => new ChemicalWriter(c), () => { content.Chemicals.PublishDefinitions(); return content.Chemicals; });
        InSequence(plan.DefineDefinitions(WaterTreatments,
            static entries => new Gameplay.WaterTreatmentCatalog(entries)));
        InSequence(plan.DefineOrdered(ModuleStatReader.Definitions, reader => reader.Priority));
        InSequence(ModuleAffixes.DefineFlow(plan));
        InSequence(FinishingRecipe.DefineFlow(plan));
        InSequence(Manufacturing.EquipmentSockets.DefineFlow(plan));
        InSequence(Manufacturing.EquipmentArtwork.DefineFlow(plan));
        InSequence(plan.DefineDefinitions(GunModPlacements, static entries => new Manufacturing.GunModPlacementRegistry(entries.Values)));
        InSequence(plan.DefineDefinitions(GunModCalibers));
        InSequence(plan.DefineDefinitions(GunOrderFactions));
        InSequence(plan.DefineDefinitions(GunOrderRewardChips));
        InSequence(plan.DefineDefinitions(GunOrderBulkGoods));
        InSequence(plan.DefineDefinitions(GunOrderRegisteredGuns));
        InSequence(plan.DefineDefinitions(FirearmDisassemblyRecipes));
        InSequence(plan.DefineDefinitions(RepackagerDefinitions));
        InSequence(plan.DefineDefinitions(ProgrammableChipPolicies));
        InSequence(plan.DefineDefinitions(ModuleProgrammerDefinitions));
        InSequence(plan.DefineDefinitions(KeycardLockMappings));
        InSequence(plan.DefineDefinitions(HiddenStashPolicies));
        InSequence(plan.DefineDefinitions(ArmorDefinitions));
        InSequence(Gameplay.ItemAppraisal.DefineFlow(plan));
        InSequence(plan.DefineDefinitions(RefrigeratedGoods));
        InSequence(plan.DefineDefinitions(MachineManuals, static entries => new Machines.MachineManualCatalog(entries)));
        InSequence(plan.DefineDefinitions(MachineSectionTypes));
        InSequence(plan.DefineDefinitions(KeycardPrograms));
        InSequence(plan.DefineDefinitions(PrintPrograms));
        InSequence(plan.DefineDefinitions(ReloadRecipes));
        InSequence(plan.DefineDefinitions(RuinedMachineTiers));
        InSequence(plan.DefineDefinitions(RuinedMachineLayouts));
        InSequence(plan.DefineDefinitions(MaterialCompactorKinds, static entries => new Recycling.MaterialCompactorCatalog(entries)));
        InSequence(plan.DefineDefinitions(RecycleRecipes));
        InSequence(plan.DefineDefinitions(RecycleRecoveryRules));
        InSequence(plan.DefineDefinitions(BottlePrinterRecipes));
        InSequence(plan.DefineDefinitions(Manufacturers));
        InSequence(plan.Define(Items, content.OpenItems));
        Add(ChemicalRecipes, c => new ChemicalRecipeWriter(c), () => content.Chemistry, content.Chemistry.PublishRecipes);
        Add(WineRecipes, c => new WineRecipeWriter(c), () => content.WineRecipes, content.WineRecipes.Publish);
        InSequence(content.PlayerProperties.DefineFlow(plan));
        PlayerPropertyRegistration.RegisterPlayerCarryInventory(plan);
        PlayerPropertyRegistration.RegisterPlayerOuting(plan);
        PlayerPropertyRegistration.RegisterPlayerReputation(plan);
        PlayerTrade.Register(plan);
        Definitions(Perks, content.Perks.Register, () => content.Perks, content.Perks.Publish);
        Definitions(StartingScenarios, content.NewGame.Register, content.NewGame.CloseScenarios);
        InSequence(plan.DefineOrdered(DifficultySections, static section => section.Order == int.MinValue ? int.MaxValue : -section.Order));
        InSequence(plan.DefineOrdered(DifficultySettings, static setting => setting.Order == int.MinValue ? int.MaxValue : -setting.Order));
        Definitions(Difficulties, content.NewGame.Register, () => content.NewGame, content.NewGame.Publish);
        Definitions(Factions, content.Shop.Register, content.Shop.CloseFactions);
        Definitions(PhoneContacts, content.Shop.Register, content.Shop.CloseContacts);
        InSequence(plan.DefineDefinitions(WantedNotices));
        InSequence(plan.DefineDefinitions(InspectionGraphics));
        InSequence(plan.DefineDefinitions(AppraisalTypes));
        ShopRegistration.Configure(plan, content.Shop);
        InventoryWindowRegistration.Register(plan);
        Trading.VisitTradeRegistration.Configure(plan);
        InSequence(plan.DefineDefinitions(StoryCalendar));
        InSequence(plan.DefineDefinitions(EquipmentOrders));
        InSequence(plan.DefineDefinitions(CustomerProfiles));
        InSequence(plan.DefineDefinitions(BargainingRules));
        InSequence(plan.DefineDefinitions(CounterSecurityPolicies));
        InSequence(plan.DefineDefinitions(AppraisalPolicies));
        InSequence(plan.DefineDefinitions(TradeFeedbackPolicies));
        InSequence(plan.DefineDefinitions(BarterStock, static entries => new BarterStockCatalog(entries)));
        Definitions(Customers, content.Shop.Register, content.Shop.CloseCustomers);
        InSequence(ShopOrderBoard.DefineFlow(plan));
        InSequence(plan.DefineDefinitions(OutingEvents));
        InSequence(CommissaryInventory.DefineFlow(plan));
        InSequence(plan.DefineOrdered(VendingGoods, rule => rule.Priority));
        InSequence(plan.DefineDefinitions(FountainSales));
        InSequence(Shop.ShopCalendar.DefineFlow(plan));
        InSequence(UndergroundExchangeOffer.DefineFlow(plan));
        InSequence(ShopNightServices.DefineFlow(plan));
        InSequence(plan.DefineOrdered(ShopWaterSources, source => source.Priority));
        InSequence(plan.DefineDefinitions(EquipmentSupplyPolicies));
        InSequence(plan.DefineDefinitions(SpecialistGroups));
        InSequence(plan.DefineOrdered(NightEatingCalorieRules, rule => rule.Priority));
        InSequence(plan.DefineDefinitions(NightEatingPolicies));
        InSequence(NetworkAccount.DefineFlow(plan));
        InSequence(plan.DefineDefinitions(PermitGuaranteedChips));
        Definitions(PhoneServices, content.Shop.Register, content.Shop.ClosePhoneServices);
        Definitions(OutsideDestinations, content.Shop.Register, content.Shop.CloseDestinations, content.Shop.Publish);
        InSequence(content.Stories.DefineFlow(plan));
        Definitions(Scenes, content.Scenes.Register, () => content.Scenes, content.Scenes.Publish,
            (c, scene) => c.Record(scene.Id, scene.Id, "Slot:" + scene.FactorySlot.Key));

        AgricultureFlows.Define(plan);
        Shop.ShopLoot.Define(plan);
        InSequence(Presentation.TooltipBlocks.DefineFlow(plan));
        InSequence(Presentation.CustomerTooltipBlocks.DefineFlow(plan));
        InSequence(Presentation.ControlTooltipBlocks.DefineFlow(plan));
        InSequence(plan.DefineDefinitions(TooltipPresenters));
    }
}
