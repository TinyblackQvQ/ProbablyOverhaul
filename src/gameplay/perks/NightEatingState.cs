using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Perks;

/// <summary>Player-owned calorie reserve for the Indiscriminate Night Eating Disorder perk and compatible consumables.</summary>
public interface INightEatingState : IComponent
{
    int Balance { get; }
    int TriggerChance { get; }
    IModifiableProperty<int> BurnPerNight { get; }
    IModifiableProperty<int> MaxReserve { get; }
    IModifiableProperty<int> MaxDeficit { get; }
    IModifiableProperty<int> ChancePerStepAmount { get; }
    IModifiableProperty<int> ChanceStepSize { get; }
    event Action<ShopSession, IGameItem, int> ItemConsumed;
    void AddCalories(int kcal);
    IGameItem SettleNight(ShopSession shop, Random random = null);
}

/// <summary>Tracks calorie deficit and resolves nightly random food consumption (matching upstream 101-rev2 StartingPerkContent).</summary>
public class NightEatingState : IHostStateComponent, INightEatingState
{
    public static int BurnKcal { get; } = 200;
    public static int StartKcal { get; } = 200;
    public static int MaxKcal { get; } = 2000;
    public static int ChancePerStep { get; } = 20;
    public static int ChanceStepKcal { get; } = 200;
    public static int MaxDeficitKcal { get; } = 1000;
    public static int ZeroChewKcal { get; } = 600;

    private static readonly ResourceId State = new(ResourceId.VanillaSource, "component", "night_eating");
    private static readonly ResourceId ProtectedProperty = StockItem.Category("protected_property");
    private static readonly ResourceId ZeroChewId = StockItem.Item("zerochew");
    public static readonly ResourceId ZeroChewRuleId = new(ResourceId.VanillaSource, "night_eating_calorie_rule", "zerochew");
    public static readonly ResourceId ReportId = ResourceId.Parse("ps::night_report/night_eating");
    public static readonly PlayerPropertyKey<bool> ActiveProperty = new("ps::player_property/night_eating");

    private readonly Player player;
    private readonly I18n.TextRef ateReportText;
    private int balance = StartKcal;
    private bool settling;

    public NightEatingState(Player player, I18n.TextRef ateReportText = null)
    {
        this.player = player ?? throw new ArgumentNullException(nameof(player));
        this.ateReportText = ateReportText;
    }

    ResourceId IHostStateComponent.StateId => State;
    public IModifiableProperty<int> BurnPerNight { get; } = new ModifiableProperty<int>(BurnKcal, static (a, b) => checked(a + b));
    public IModifiableProperty<int> MaxReserve { get; } = new ModifiableProperty<int>(MaxKcal, static (a, b) => checked(a + b));
    public IModifiableProperty<int> MaxDeficit { get; } = new ModifiableProperty<int>(MaxDeficitKcal, static (a, b) => checked(a + b));
    public IModifiableProperty<int> ChancePerStepAmount { get; } = new ModifiableProperty<int>(ChancePerStep, static (a, b) => checked(a + b));
    public IModifiableProperty<int> ChanceStepSize { get; } = new ModifiableProperty<int>(ChanceStepKcal, static (a, b) => checked(a + b));
    public event Action<ShopSession, IGameItem, int> ItemConsumed;
    public int Balance => balance;
    public int TriggerChance => GetChance(balance, ChancePerStepAmount.Value, ChanceStepSize.Value);

    public static int GetChance(int balance) => GetChance(balance, ChancePerStep, ChanceStepKcal);

    public static int GetChance(int balance, int chancePerStep, int chanceStepKcal)
    {
        if (balance >= 0 || chancePerStep <= 0 || chanceStepKcal <= 0) return 0;
        long chance = -(long)balance * chancePerStep / chanceStepKcal;
        return (int)Math.Min(100L, chance);
    }

    public void AddCalories(int kcal)
    {
        if (kcal <= 0) return;
        int cap = Math.Max(0, MaxReserve.Value);
        balance = (int)Math.Min(cap, (long)balance + kcal);
    }

    public static bool DefaultIsEligible(ShopSession shop, IGameItem item) =>
        item != null && item.Lifecycle == ItemLifecycle.Alive &&
        !item.Categories.Contains(ProtectedProperty) &&
        !item.TryGet<ILivestockAnimal>(out _) &&
        !IsBehindLockedContainer(item);

    public static (IGameItem Item, int Kcal) DefaultSelectTarget(
        ShopSession shop,
        IReadOnlyList<(IGameItem Item, int Kcal)> candidates,
        Random random)
    {
        var cumulative = new decimal[candidates.Count];
        decimal total = 0;
        int last = -1;
        for (int i = 0; i < candidates.Count; i++)
        {
            var entry = candidates[i];
            decimal weight = entry.Item == null ? 0 : (decimal)Math.Max(0, entry.Kcal) * UnitCount(entry.Item);
            if (weight > 0) last = i;
            cumulative[i] = total += weight;
        }
        if (last < 0) return default;
        decimal pick = (decimal)random.NextDouble() * total;
        for (int i = 0; i < last; i++)
            if (pick < cumulative[i]) return candidates[i];
        return candidates[last];
    }

    internal static int UnitCount(IGameItem item) =>
        item.TryGet<IItemUnitCount>(out var units) ? Math.Max(0, units.UnitCount) : 1;

    private static NightEatingPolicyDefinition ResolvePolicy(ShopSession shop) =>
        shop != null && shop.Catalog.Results.Get(BuiltInFlows.NightEatingPolicies).TryGet(NightEatingPolicyDefinition.DefaultId, out var policy)
            ? policy
            : null;

    public static int GetCalories(ShopSession shop, IGameItem item)
    {
        var policy = ResolvePolicy(shop);
        if (policy != null && !policy.IsItemEligible.Value(shop, item)) return 0;
        return GetCalories(item, shop?.Catalog.Results.Get(BuiltInFlows.NightEatingCalorieRules), skipDefaultEligibility: policy != null);
    }

    public static int GetCalories(IGameItem item, IReadOnlyList<NightEatingCalorieRule> rules = null) =>
        GetCalories(item, rules, skipDefaultEligibility: false);

    private static int GetCalories(IGameItem item, IReadOnlyList<NightEatingCalorieRule> rules, bool skipDefaultEligibility)
    {
        if (!skipDefaultEligibility && !DefaultIsEligible(null, item)) return 0;
        if (item == null || item.Lifecycle != ItemLifecycle.Alive) return 0;
        if (rules != null)
        {
            for (int i = 0; i < rules.Count; i++)
                if (rules[i].ReadCalories.Value(item) is { } supplied)
                    return Math.Max(0, supplied);
        }
        else if (item.Definition.Id.Equals(ZeroChewId))
        {
            return ZeroChewKcal;
        }
        return item.TryGet<IItemCalories>(out var edible) && edible.Calories is > 0 and int kcal ? kcal : 0;
    }

    private static bool IsBehindLockedContainer(IGameItem item)
    {
        var current = item.ImmediateHolder();
        while (current != null)
        {
            if (current is ILockableStorage { IsLocked: true }) return true;
            current = current is IItemOwnedComponent owned ? owned.Owner?.ImmediateHolder() : null;
        }
        return false;
    }

    public IGameItem SettleNight(ShopSession shop, Random random = null)
    {
        if (settling || shop?.Player != player || !player.Properties.GetOrDefault(ActiveProperty)) return null;
        settling = true;
        try { return Settle(shop, random ?? GameplayRandom.Current); }
        finally { settling = false; }
    }

    private IGameItem Settle(ShopSession shop, Random rng)
    {
        int burn = Math.Max(0, BurnPerNight.Value);
        int maxDeficit = Math.Max(0, MaxDeficit.Value);
        balance = (int)Math.Max(-maxDeficit, (long)balance - burn);
        int chance = TriggerChance;
        if (chance <= 0 || rng.Next(100) >= chance) return null;

        var policy = ResolvePolicy(shop);
        var rules = shop.Catalog.Results.Get(BuiltInFlows.NightEatingCalorieRules);
        var candidates = new List<(IGameItem Item, int Kcal)>();
        var pool = shop.OwnedItems();
        var seen = new HashSet<IGameItem>(pool, ItemReferenceComparer.Instance);
        shop.CollectStoredPlayerItems(item => { if (seen.Add(item)) pool.Add(item); });
        foreach (var item in pool)
        {
            if (policy != null && !policy.IsItemEligible.Value(shop, item)) continue;
            int kcal = GetCalories(item, rules, skipDefaultEligibility: policy != null);
            if (kcal <= 0 || UnitCount(item) == 0) continue;
            candidates.Add((item, kcal));
        }
        if (candidates.Count == 0) return null;

        var chosen = policy != null
            ? policy.SelectTarget.Value(shop, candidates.AsReadOnly(), rng)
            : DefaultSelectTarget(shop, candidates, rng);
        if (chosen.Item == null || chosen.Item.Lifecycle != ItemLifecycle.Alive ||
            !candidates.Exists(candidate => ReferenceEquals(candidate.Item, chosen.Item) && candidate.Kcal == chosen.Kcal)) return null;
        if (chosen.Item.Components.Possession is { } title && !ReferenceEquals(title, player.HeldItems)) return null;
        if (!player.HeldItems.Contains(chosen.Item))
        {
            bool stored = false;
            shop.CollectStoredPlayerItems(item => stored |= ReferenceEquals(item, chosen.Item));
            if (!stored) return null;
        }
        bool counted = chosen.Item.TryGet<IItemUnitCount>(out var units);
        using var serving = counted ? units.TryReserveOne() : null;
        if (counted && serving?.Amount != 1) return null;
        AddCalories(chosen.Kcal);
        try
        {
            if (policy != null) policy.OnItemConsumed.Value(shop, chosen.Item, chosen.Kcal);
            else if (shop.TryGet<ShopNightServices>(out var night))
                night.AddNightReportLine(ateReportText ?? shop.Texts.Bind(ReportId, "ate"), chosen.Item.DisplayName);
            ItemConsumed?.Invoke(shop, chosen.Item, chosen.Kcal);
        }
        finally
        {
            // The report may use a component-backed display name. Release this serving after reporting it.
            if (counted) serving.Commit();
            else if (chosen.Item.Lifecycle == ItemLifecycle.Alive) chosen.Item.Destroy();
        }
        return chosen.Item;
    }

    JObject IHostStateComponent.SaveState(IItemFactory factory) => new() { ["balance"] = balance };

    void IHostStateComponent.RestoreState(JObject data, IItemFactory factory)
    {
        if (data?["balance"]?.Type != JTokenType.Integer)
            throw new ArgumentException("Invalid night eating state.");
        balance = (int)data["balance"];
    }

    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.NightEatingPolicies, static w =>
        {
            var ateReport = w.Texts.ForSource(ReportId.Source).Bind(ReportId, "ate", "You ate in your sleep: {0}.");
            w.Register(new NightEatingPolicyDefinition(
                NightEatingPolicyDefinition.DefaultId,
                DefaultIsEligible,
                DefaultSelectTarget,
                (shop, item, _) =>
                {
                    if (shop.TryGet<ShopNightServices>(out var night))
                        night.AddNightReportLine(ateReport, item.DisplayName);
                }));
        });
        plan.OnRegister(BuiltInFlows.PlayerProperties, static w =>
        {
            var ateReport = w.Texts.ForSource(ReportId.Source).Bind(ReportId, "ate", "You ate in your sleep: {0}.");
            w.Define(ActiveProperty, false, static (a, b) => a || b);
            w.OnPlayerCreated(player =>
            {
                var state = new NightEatingState(player, ateReport);
                player.Set(state);
                player.Set<INightEatingState>(state);
            });
            w.OnShopCreated(static shop => shop.NightEnding += static s =>
            {
                if (s.Player.TryGet<INightEatingState>(out var state)) state.SettleNight(s);
            });
        });
        plan.OnRegister(BuiltInFlows.NightEatingCalorieRules, static w =>
            w.Register(new NightEatingCalorieRule(ZeroChewRuleId,
                static item => item.Definition.Id.Equals(ZeroChewId) ? ZeroChewKcal : null,
                priority: 0)));
        plan.OnPostRegister(BuiltInFlows.Items, static w =>
        {
            if (w.Items.TryGet(ZeroChewId, out var zeroChew))
                zeroChew.Extend(static b =>
                {
                    if (!b.TryGet<IItemUnitCount>(out _)) b.Add<IItemUnitCount>(new ItemUnitCount());
                    b.Add<IPlayerItemUse>(new NightEatingCurbUse(ZeroChewKcal));
                });
        });
    }
}
