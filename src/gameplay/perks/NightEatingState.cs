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
    void AddCalories(int kcal);
    IGameItem SettleNight(ShopSession shop, Random random = null);
}

/// <summary>Tracks calorie deficit and resolves nightly random food consumption (matching upstream 101-rev2 StartingPerkContent).</summary>
public class NightEatingState : IHostStateComponent, INightEatingState
{
    public const int BurnKcal = 200;
    public const int StartKcal = 200;
    public const int MaxKcal = 2000;
    public const int ChancePerStep = 20;
    public const int ChanceStepKcal = 200;
    public const int MaxDeficitKcal = 1000;
    public const int ZeroChewKcal = 600;

    private static readonly ResourceId State = new(ResourceId.VanillaSource, "component", "night_eating");
    private static readonly ResourceId ProtectedProperty = StockItem.Category("protected_property");
    private static readonly ResourceId ZeroChewId = StockItem.Item("zerochew");
    public static readonly ResourceId ZeroChewRuleId = new(ResourceId.VanillaSource, "night_eating_calorie_rule", "zerochew");
    public static readonly ResourceId ReportId = ResourceId.Parse("ps::night_report/night_eating");
    public static readonly PlayerPropertyKey<bool> ActiveProperty = new("ps::player_property/night_eating");

    private readonly Player player;
    private readonly I18n.TextRef ateReportText;
    private int balance = StartKcal;

    public NightEatingState(Player player, I18n.TextRef ateReportText = null)
    {
        this.player = player ?? throw new ArgumentNullException(nameof(player));
        this.ateReportText = ateReportText;
    }

    ResourceId IHostStateComponent.StateId => State;
    public int Balance => balance;
    public int TriggerChance => GetChance(balance);

    public static int GetChance(int balance)
    {
        if (balance >= 0) return 0;
        long chance = -(long)balance * ChancePerStep / ChanceStepKcal;
        return (int)Math.Min(100L, chance);
    }

    public void AddCalories(int kcal)
    {
        if (kcal <= 0) return;
        balance = (int)Math.Min(MaxKcal, (long)balance + kcal);
    }

    public static int GetCalories(ShopSession shop, IGameItem item) =>
        GetCalories(item, shop?.Catalog.Results.Get(BuiltInFlows.NightEatingCalorieRules));

    public static int GetCalories(IGameItem item, IReadOnlyList<NightEatingCalorieRule> rules = null)
    {
        if (item == null || item.Lifecycle != ItemLifecycle.Alive) return 0;
        if (item.Categories.Contains(ProtectedProperty)) return 0;
        if (item.TryGet<ILivestockAnimal>(out _)) return 0;
        if (IsBehindLockedContainer(item)) return 0;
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
        if (shop == null || !player.Properties.GetOrDefault(ActiveProperty)) return null;
        balance = (int)Math.Max(-MaxDeficitKcal, (long)balance - BurnKcal);
        var rng = random ?? GameplayRandom.Current;
        int chance = GetChance(balance);
        if (chance <= 0 || rng.Next(100) >= chance) return null;

        var rules = shop.Catalog.Results.Get(BuiltInFlows.NightEatingCalorieRules);
        var candidates = new List<(IGameItem Item, int Kcal)>();
        long totalWeight = 0;
        foreach (var item in shop.OwnedItems())
        {
            int kcal = GetCalories(item, rules);
            if (kcal <= 0) continue;
            candidates.Add((item, kcal));
            totalWeight = checked(totalWeight + kcal);
        }
        if (candidates.Count == 0 || totalWeight <= 0) return null;

        long pick = (long)(rng.NextDouble() * totalWeight);
        var chosen = candidates[candidates.Count - 1];
        for (int i = 0; i < candidates.Count; i++)
        {
            pick -= candidates[i].Kcal;
            if (pick < 0)
            {
                chosen = candidates[i];
                break;
            }
        }
        AddCalories(chosen.Kcal);
        if (shop.TryGet<ShopNightServices>(out var night))
            night.AddNightReportLine(ateReportText ?? shop.Texts.Bind(ReportId, "ate"), chosen.Item.DisplayName);
        chosen.Item.Destroy();
        return chosen.Item;
    }

    JObject IHostStateComponent.SaveState(IItemFactory factory) => new() { ["balance"] = balance };

    void IHostStateComponent.RestoreState(JObject data, IItemFactory factory)
    {
        if (data?["balance"]?.Type != JTokenType.Integer)
            throw new ArgumentException("Invalid night eating state.");
        balance = Math.Clamp((int)data["balance"], -MaxDeficitKcal, MaxKcal);
    }

    internal static void Register(RegistrationPlan plan)
    {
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
                zeroChew.Extend(static b => b.Add<IPlayerItemUse>(new NightEatingCurbUse(ZeroChewKcal)));
        });
    }
}
