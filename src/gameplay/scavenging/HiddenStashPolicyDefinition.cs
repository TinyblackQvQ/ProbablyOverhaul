using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Scavenging;

/// <summary>Extensible discovery odds, repair requirement, and initial loot rules for the dumping ground hidden stash (101-rev2).</summary>
public class HiddenStashPolicyDefinition : FunctionDefinition
{
    public static readonly ResourceId DefaultId = new(ResourceId.VanillaSource, "hidden_stash_policy", "default");
    public static readonly ResourceId JunkerScenario = ResourceId.Parse("ps::scenario/junker");

    private double baseDiscoveryChance = 0.5;
    public double BaseDiscoveryChance { get => baseDiscoveryChance; set { RequireEditable(); baseDiscoveryChance = value; } }
    private double fenceDiscoveryChance = 2.5;
    public double FenceDiscoveryChance { get => fenceDiscoveryChance; set { RequireEditable(); fenceDiscoveryChance = value; } }
    private double discoveryChancePerDay = 0.2;
    public double DiscoveryChancePerDay { get => discoveryChancePerDay; set { RequireEditable(); discoveryChancePerDay = value; } }
    private double discoveryChancePerFailedSearch = 0.1;
    public double DiscoveryChancePerFailedSearch { get => discoveryChancePerFailedSearch; set { RequireEditable(); discoveryChancePerFailedSearch = value; } }
    private int repairScrapNeeded = 4;
    public int RepairScrapNeeded { get => repairScrapNeeded; set { RequireEditable(); repairScrapNeeded = value; } }
    private int lootCellEnergy = 24;
    public int LootCellEnergy { get => lootCellEnergy; set { RequireEditable(); lootCellEnergy = value; } }

    public HandlerSlot<Func<ShopSession, double>> ComputeDiscoveryChance { get; }
    public HandlerSlot<Action<ShopSession, IItemFactory, Action<IGameItem>>> PopulateFirstOpenLoot { get; }

    public HiddenStashPolicyDefinition(ResourceId id) : base(id)
    {
        if (id.Kind != "hidden_stash_policy")
            throw new ArgumentException("Expected a hidden_stash_policy resource ID.", nameof(id));
        ComputeDiscoveryChance = DefineFunction<Func<ShopSession, double>>(DefaultDiscoveryChance, nameof(ComputeDiscoveryChance));
        PopulateFirstOpenLoot = DefineFunction<Action<ShopSession, IItemFactory, Action<IGameItem>>>(DefaultPopulateLoot, nameof(PopulateFirstOpenLoot));
    }

    public double DefaultDiscoveryChance(ShopSession shop)
    {
        if (shop == null) return 0;
        bool isBoostedStart = shop.StartingScenarioId?.Equals(SpecialistRules.FenceScenario) == true ||
                              shop.StartingScenarioId?.Equals(JunkerScenario) == true;
        double baseChance = isBoostedStart ? FenceDiscoveryChance : BaseDiscoveryChance;
        int elapsedDays = Math.Max(0, shop.Day - 1);
        int failedSearches = shop.TryGet<DumpingGroundStashHost>(out var host) ? host.FailedSearches : 0;
        int luck = shop.Player.Properties.Get(ShopPlayerProperties.Luck);
        double luckMultiplier = Math.Max(0.0, 1.0 + luck / 100.0);
        return Math.Max(0.0, (baseChance + elapsedDays * DiscoveryChancePerDay + failedSearches * DiscoveryChancePerFailedSearch) * luckMultiplier);
    }

    public void DefaultPopulateLoot(ShopSession shop, IItemFactory factory, Action<IGameItem> addItem)
    {
        if (factory == null || addItem == null) return;

        void TrySpawn(string itemId, Action<IGameItem> configure = null)
        {
            var id = StockItem.Item(itemId);
            if (shop != null && !shop.Catalog.Results.Get(BuiltInFlows.Items).TryGet(id, out _)) return;
            var item = factory.Create(id);
            try
            {
                configure?.Invoke(item);
                addItem(item);
            }
            catch
            {
                if (item.Lifecycle == ItemLifecycle.Alive && !item.IsHeld()) item.Destroy();
                throw;
            }
        }

        int targetEnergy = Math.Max(0, LootCellEnergy);
        TrySpawn("energy_credit", item =>
        {
            if (item.TryGet<IItemPower>(out var power))
            {
                int drain = Math.Max(0, power.Available - targetEnergy);
                if (drain > 0) power.TrySupply(drain);
            }
        });
        TrySpawn("module_programmer", static item =>
        {
            if (item.TryGet<IItemCondition>(out var condition)) condition.SetShabby(true);
        });
        TrySpawn("processed_meat");
        TrySpawn("water_ration_small");
    }

    public static HiddenStashPolicyDefinition Resolve(ShopSession shop) =>
        shop != null && shop.Catalog.Results.Get(BuiltInFlows.HiddenStashPolicies).TryGet(DefaultId, out var policy)
            ? policy
            : null;
}
