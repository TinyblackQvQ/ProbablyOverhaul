using System.Linq;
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
    public static readonly ContentFlow<DefinitionWriter<DifficultyDefinition>, NewGameCatalog> Difficulties =
        new(Id("difficulties"));

    public static readonly ContentFlow<PlayerPropertyWriter, PlayerPropertyRegistry> PlayerProperties = new(Id("player_properties"));
    public static readonly ContentFlow<DefinitionWriter<PerkDefinition>, PerkRegistry> Perks =
        new(Id("perks"));

    public static readonly ContentFlow<DefinitionWriter<InspectionGraphic>, IReadOnlyDictionary<ResourceId,InspectionGraphic>> InspectionGraphics = new(Id("inspection_graphics"));
    public static readonly ContentFlow<DefinitionWriter<AppraisalTypeDefinition>, IReadOnlyDictionary<ResourceId,AppraisalTypeDefinition>> AppraisalTypes = new(Id("appraisal_types"));
    public static readonly ContentFlow<DefinitionWriter<VendingGoodsRule>, IReadOnlyList<VendingGoodsRule>> VendingGoods = new(Id("vending_goods"));
    public static readonly ContentFlow<DefinitionWriter<FountainSale>, IReadOnlyList<FountainSale>> FountainSales = new(Id("fountain_sales"));
    public static readonly ContentFlow<DefinitionWriter<ShopOrderDefinition>, IReadOnlyList<ShopOrderDefinition>> ShopOrders = new(Id("shop_orders"));
    public static readonly ContentFlow<DefinitionWriter<OutingEventDefinition>, IReadOnlyDictionary<ResourceId, OutingEventDefinition>> OutingEvents = new(Id("outing_events"));
    public static readonly ContentFlow<DefinitionWriter<CommissaryProduct>, IReadOnlyDictionary<ResourceId, CommissaryProduct>> CommissaryProducts = new(Id("commissary_products"));
    public static readonly ContentFlow<DefinitionWriter<MarketEventDefinition>, IReadOnlyList<MarketEventDefinition>> MarketEvents = new(Id("market_events"));
    public static readonly ContentFlow<DefinitionWriter<NightServiceDefinition>, IReadOnlyList<NightServiceDefinition>> NightServices = new(Id("night_services"));
    public static readonly ContentFlow<DefinitionWriter<WantedNotice>, IReadOnlyList<WantedNotice>> WantedNotices = new(Id("wanted_notices"));
    public static readonly ContentFlow<DefinitionWriter<Players.FactionDefinition>, IReadOnlyList<Players.FactionDefinition>> Factions = new(Id("factions"));
    public static readonly ContentFlow<DefinitionWriter<PhoneContactDefinition>, IReadOnlyList<PhoneContactDefinition>> PhoneContacts = new(Id("phone_contacts"));
    public static readonly ContentFlow<DefinitionWriter<CustomerDefinition>, IReadOnlyList<CustomerDefinition>> Customers =
        new(Id("customers"));
    public static readonly ContentFlow<DefinitionWriter<NetworkUpgradeDefinition>, IReadOnlyList<NetworkUpgradeDefinition>> NetworkUpgrades = new(Id("network_upgrades"));
    public static readonly ContentFlow<DefinitionWriter<PhoneServiceDefinition>, IReadOnlyList<PhoneServiceDefinition>> PhoneServices =
        new(Id("phone_services"));
    public static readonly ContentFlow<DefinitionWriter<OutsideDestinationDefinition>, IReadOnlyList<OutsideDestinationDefinition>> OutsideDestinations =
        new(Id("outside_destinations"));

    public static readonly ContentFlow<DefinitionWriter<StoryEventDefinition>, StoryCatalog> StoryEvents = new(Id("story_events"));

    public static readonly ContentFlow<WineRecipeWriter, WineRecipeCatalog> WineRecipes =
        new(Id("wine_recipes"));

    private sealed class Handler<TWriter, TResult> : IContentFlowHandler<TWriter, TResult>, IContentFlowPublisher
    {
        private readonly Func<ContentContext, TWriter> open;
        private readonly Func<TResult> complete;
        private readonly Action publish;
        internal Handler(Func<ContentContext, TWriter> open, Func<TResult> complete, Action publish)
        { this.open = open; this.complete = complete; this.publish = publish; }
        public TWriter OpenWriter(ContentContext context) => open(context);
        public TResult Complete() => complete();
        public void Publish(FlowResults results) => publish?.Invoke();
    }

    internal static void Define(FlowSchedule<ContentContext> schedule, ContentRegistration content, JObject savedSettings)
    {
        ContentFlow previous = null;
        void Declare<TWriter, TResult>(ContentFlow<TWriter, TResult> key, Func<IContentFlowHandler<TWriter, TResult>> create)
        {
            schedule.Define(key, create);
            if (previous != null) schedule.Order(previous, key);
            previous = key;
        }
        void Add<TWriter, TResult>(ContentFlow<TWriter, TResult> key, Func<ContentContext, TWriter> open,
            Func<TResult> complete, Action publish = null) =>
            Declare(key, () => new Handler<TWriter, TResult>(open, complete, publish));
        void Definitions<T, TResult>(ContentFlow<DefinitionWriter<T>, TResult> key, Action<T> register,
            Func<TResult> complete, Action publish = null, Action<ContentContext, T> onRegistered = null)
            where T : class, IContentDefinition =>
            Add(key, c => new DefinitionWriter<T>(c, register, onRegistered), complete, publish);

        Add(Settings, c => new SettingsWriter(c), () => { content.Settings.Publish(savedSettings); return content.Settings; });
        var effects = new System.Collections.Generic.Dictionary<ResourceId, TextEffectDefinition>();
        Definitions(TextEffects, definition => effects[definition.Id] = definition,
            () => new System.Collections.ObjectModel.ReadOnlyDictionary<ResourceId, TextEffectDefinition>(effects));
        Add(Assets, c => new AssetWriter(c), () => content.Assets);
        var audio = new Audio.AudioCatalog();
        Add(BuiltInFlows.Audio, c => new Audio.AudioWriter(c, audio), () => audio);
        Add(Categories, c => new CategoryWriter(c), () => { content.Categories.Close(); return content.Categories; });
        Add(Chemicals, c => new ChemicalWriter(c), () => { content.Chemicals.PublishDefinitions(); return content.Chemicals; });
        var affixes = new System.Collections.Generic.Dictionary<ResourceId, Machines.ModuleAffixDefinition>();
        Definitions(Machines.ModuleAffixes.Definitions, value => affixes[value.Id] = value,
            () => new System.Collections.ObjectModel.ReadOnlyDictionary<ResourceId, Machines.ModuleAffixDefinition>(affixes));
        var finishing = new Dictionary<ResourceId, FinishingRecipe>();
        Definitions(FinishingRecipe.Definitions, recipe => finishing[recipe.Id] = recipe,
            () => new System.Collections.ObjectModel.ReadOnlyDictionary<ResourceId, FinishingRecipe>(finishing));
        Declare(Items, content.OpenItems);
        Add(ChemicalRecipes, c => new ChemicalRecipeWriter(c), () => content.Chemistry, content.Chemistry.PublishRecipes);
        Add(WineRecipes, c => new WineRecipeWriter(c), () => content.WineRecipes, content.WineRecipes.Publish);
        Add(PlayerProperties, c => new Players.PlayerPropertyWriter(c), () => content.PlayerProperties);
        Definitions(Perks, content.Perks.Register, () => content.Perks, content.Perks.Publish);
        Definitions(StartingScenarios, content.NewGame.Register, () => content.NewGame);
        Definitions(Difficulties, content.NewGame.Register, () => content.NewGame, content.NewGame.Publish);
        Definitions(Factions, content.Shop.Register, content.Shop.CloseFactions);
        Definitions(PhoneContacts, content.Shop.Register, content.Shop.CloseContacts);
        Definitions(WantedNotices, content.Shop.Register, content.Shop.CloseWantedNotices);
        var graphics = new Dictionary<ResourceId,InspectionGraphic>();
        Definitions(InspectionGraphics,g => graphics[g.Id] = g,() => content.Shop.InspectionGraphics =
            new System.Collections.ObjectModel.ReadOnlyDictionary<ResourceId,InspectionGraphic>(graphics));
        var appraisalTypes = new Dictionary<ResourceId,AppraisalTypeDefinition>();
        Definitions(AppraisalTypes,t => appraisalTypes[t.Id] = t,() => content.Shop.AppraisalTypes =
            new System.Collections.ObjectModel.ReadOnlyDictionary<ResourceId,AppraisalTypeDefinition>(appraisalTypes));
        Definitions(Customers, content.Shop.Register, content.Shop.CloseCustomers);
        Definitions(ShopOrders, content.Shop.Register, content.Shop.CloseOrders);
        var outingEvents = new Dictionary<ResourceId, OutingEventDefinition>();
        Definitions(OutingEvents, e => outingEvents[e.Id] = e, () => content.Shop.OutingEvents =
            new System.Collections.ObjectModel.ReadOnlyDictionary<ResourceId, OutingEventDefinition>(outingEvents));
        var provisions = new Dictionary<ResourceId, CommissaryProduct>();
        Definitions(CommissaryProducts, p => provisions[p.Id] = p, () => content.Shop.CommissaryProducts =
            new System.Collections.ObjectModel.ReadOnlyDictionary<ResourceId, CommissaryProduct>(provisions));
        Definitions(VendingGoods, content.Shop.Register, content.Shop.CloseVendingRules);
        Definitions(FountainSales, content.Shop.Register, content.Shop.CloseFountainSales);
        Definitions(MarketEvents, content.Shop.Register, content.Shop.CloseMarketEvents);
        var exchanges = new Dictionary<ResourceId,UndergroundExchangeOffer>();
        Definitions(UndergroundExchangeOffer.Definitions, offer => exchanges[offer.Id] = offer,
            () => Array.AsReadOnly(exchanges.Values.ToArray()));
        Definitions(NightServices, content.Shop.Register, content.Shop.CloseNightServices);
        Definitions(NetworkUpgrades, content.Shop.Register, content.Shop.CloseNetworkUpgrades);
        Definitions(PhoneServices, content.Shop.Register, content.Shop.ClosePhoneServices);
        Definitions(OutsideDestinations, content.Shop.Register, content.Shop.CloseDestinations, content.Shop.Publish);
        Definitions(StoryEvents, content.Stories.Register, () => content.Stories, content.Stories.Publish);
        Definitions(Scenes, content.Scenes.Register, () => content.Scenes, content.Scenes.Publish,
            (c, scene) => c.Record(scene.Id, scene.Id, "Slot:" + scene.FactorySlot.Key));

        var plan = new RegistrationPlan(schedule, ResourceId.VanillaSource);
        try { AgricultureFlows.Define(plan); Shop.ShopLoot.Define(plan,content.Shop); }
        finally { plan.Close(); }
    }
}
