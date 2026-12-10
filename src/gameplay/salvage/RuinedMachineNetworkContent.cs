using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scavenging;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Salvage;

/// <summary>Registers RUINED_MACHINE1..3 network upgrades, rm_scav display-sign visitors, retired_junker weekly visits, and dump finds.</summary>
public static class RuinedMachineNetworkContent
{
    public const long Tier1Cost = 350;
    public const long Tier2Cost = 400;
    public const long Tier3Cost = 600;
    public const int SignVisitorChance = 45;
    public const int ScavengerCooldownDays = 3;
    public const int RetiredJunkerWeekday = 1;

    public static readonly ResourceId Tier1 = ResourceId.Parse("ps::network_upgrade/ruined_machine1");
    public static readonly ResourceId Tier2 = ResourceId.Parse("ps::network_upgrade/ruined_machine2");
    public static readonly ResourceId Tier3 = ResourceId.Parse("ps::network_upgrade/ruined_machine3");
    public static readonly ResourceId LegacyUnlock = ResourceId.Parse("ps::network_upgrade/ruined_machine_unlock");
    public static readonly ResourceId RetiredJunkerId = new(ResourceId.VanillaSource, "customer", OutOfStockSign.Junker);

    public static readonly int[][] ScavengerMachinesByTier =
    {
        new[] { 2, 0, 0 },
        new[] { 1, 1, 0 },
        new[] { 1, 1, 1 }
    };

    private static readonly string[] ScavengerMachineIds =
        { "ruined_machine_small", "ruined_machine_medium", "ruined_machine_large" };

    private static readonly string[] StarterTools = { "screwdriver", "welder", "wire_cutter" };

    // Items registered in later 101-rev2 milestones (U25 recycler, U27 deconstructor, U24 compactors) activate automatically once registered.
    private static readonly string[] RetiredJunkerOptionalItems =
        { "recycler", "deconstructor", "scrap_compactor", "parts_organizer", "wire_spooler" };

    public static int GetRuinedMachineTier(ShopSession shop)
    {
        if (shop == null || !shop.TryGet<NetworkAccount>(out var account)) return 0;
        if (HasUpgrade(shop, account, Tier3)) return 3;
        if (HasUpgrade(shop, account, Tier2)) return 2;
        if (HasUpgrade(shop, account, Tier1)) return 1;
        return 0;
    }

    public static bool IsRuinedMachineUnlocked(ShopSession shop)
    {
        if (shop == null || !shop.TryGet<NetworkAccount>(out var account)) return false;
        return GetRuinedMachineTier(shop) >= 1 || HasUpgrade(shop, account, LegacyUnlock);
    }

    public static void GiveStarterKit(NetworkUpgradeRewards batch, bool withSign)
    {
        if (withSign) AddShabby(batch, RuinedMachinePartsContent.SignId);
        for (int i = 0; i < StarterTools.Length; i++)
            AddShabby(batch, StockItem.Item(StarterTools[i]));
    }

    public static IReadOnlyList<ResourceId> GetScavengerOfferIds(ShopSession shop)
    {
        int tier = Math.Clamp(GetRuinedMachineTier(shop), 1, ScavengerMachinesByTier.Length);
        int[] counts = ScavengerMachinesByTier[tier - 1];
        var result = new List<ResourceId>();
        for (int i = 0; i < counts.Length && i < ScavengerMachineIds.Length; i++)
            for (int c = 0; c < counts[i]; c++)
                result.Add(StockItem.Item(ScavengerMachineIds[i]));
        return result;
    }

    public static void StockRetiredJunker(ShopSession shop)
    {
        if (shop == null) return;
        var items = shop.Catalog.Results.Get(BuiltInFlows.Items);
        void TryOffer(string id)
        {
            var rid = StockItem.Item(id);
            if (!items.TryGet(rid, out _)) return;
            if (id is "recycler" or "deconstructor")
                shop.OfferCounterItem(rid, item => Machines.MachineInstructions.Install(shop.ItemFactory, item));
            else
                shop.OfferCounterItem(rid);
        }
        if (!PlayerOwnsItem(shop, StockItem.Item("toolbox"))) TryOffer("toolbox");
        TryOffer("screwdriver");
        TryOffer("welder");
        TryOffer("wire_cutter");
        TryOffer("module_extractor");
        for (int i = 0; i < RetiredJunkerOptionalItems.Length; i++)
            TryOffer(RetiredJunkerOptionalItems[i]);
        if (!PlayerOwnsItem(shop, RuinedMachinePartsContent.SignId))
            shop.OfferCounterItem(RuinedMachinePartsContent.SignId);
    }

    public static void Register(RegistrationPlan plan)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));

        plan.OnRegister(BuiltInFlows.NetworkUpgrades, static writer =>
        {
            var texts = writer.Texts.ForSource(ResourceId.VanillaSource);
            writer.Register(new NetworkUpgradeDefinition(
                Tier1,
                texts.Bind(Tier1, "title", "Ruined Machine Scrapping I"),
                Tier1Cost,
                rewards: static batch => GiveStarterKit(batch, withSign: true))
            {
                Group = SpecialistRules.JunkerGroup
            });
            writer.Register(new NetworkUpgradeDefinition(
                Tier2,
                texts.Bind(Tier2, "title", "Ruined Machine Scrapping II"),
                Tier2Cost,
                prerequisites: new[] { Tier1 })
            {
                Group = SpecialistRules.JunkerGroup
            });
            writer.Register(new NetworkUpgradeDefinition(
                Tier3,
                texts.Bind(Tier3, "title", "Ruined Machine Scrapping III"),
                Tier3Cost,
                prerequisites: new[] { Tier2 })
            {
                Group = SpecialistRules.JunkerGroup
            });
        });

        new StoryVisit(
            "salvage/rm_scav",
            RuinedMachinePartsContent.ScavengerCustomerId.Id,
            "Scavenger",
            due: null,
            build: static (shop, _, _) => new DialogueLine(
                StoryVisit.Name("name_scavenger"),
                StoryVisit.Text("dialog_scrap_seller_1"),
                null,
                () =>
                {
                    foreach (var id in GetScavengerOfferIds(shop))
                        shop.OfferCounterItem(id);
                }),
            trade: new CustomerTrade(),
            dismissable: true,
            recurring: true)
            .Register(plan, CustomerPortraits.Scavenger, revisitDays: ScavengerCooldownDays);

        new StoryVisit(
            "supplier/" + OutOfStockSign.Junker,
            OutOfStockSign.Junker,
            "Retired Junker",
            due: static (shop, _) => IsRuinedMachineUnlocked(shop) &&
                (shop.Get<NetworkAccount>().PurchasedYesterday(Tier1) ||
                 (shop.Day > 1 && shop.Day % 7 == RetiredJunkerWeekday && !OutOfStockSign.IsTurnedAway(shop, OutOfStockSign.Junker))),
            build: static (shop, _, node) => node == "line2"
                ? new DialogueLine(
                    StoryVisit.Name("name_" + OutOfStockSign.Junker),
                    StoryVisit.Text("dialog_retired_junker_2"),
                    null,
                    () => StockRetiredJunker(shop))
                : new DialogueLine(
                    StoryVisit.Name("name_" + OutOfStockSign.Junker),
                    StoryVisit.Text("dialog_retired_generic_1"),
                    "line2"),
            trade: new CustomerTrade(supplierMarkupPercent: static s => s.Difficulty?.RetiredSupplierMarkup ?? 15),
            dismissable: true,
            recurring: true,
            assemble: static visit => visit.Set<IWholesaleOffer>(new WholesaleOffer(15)))
            .Register(plan, CustomerPortraits.Scavenger);

        plan.OnPostRegister(BuiltInFlows.OutsideDestinations, static writer =>
        {
            if (!writer.TryGet(OutingEvents.Dump, out var route) || route is not ScavengingDestination dump) return;
            var tiers = writer.Results.Get(BuiltInFlows.RuinedMachineTiers);
            writer.Edit(dump.ToolDrops).RegAfter((ref FunctionCall<SearchFind, ValueTuple> call) =>
            {
                var find = call.Arguments;
                int tierLevel = GetRuinedMachineTier(find.Shop);
                if (tierLevel < 1 && IsRuinedMachineUnlocked(find.Shop)) tierLevel = 1;
                if (tierLevel < 1) return;
                foreach (var tier in tiers)
                {
                    if (tier.Size < 0 || tier.Size >= tierLevel || tier.FindChance <= 0f) continue;
                    if (find.Random.NextDouble() * 100.0 < tier.FindChance)
                        find.DropItem(tier.ItemId);
                }
            }, 400);
        });
    }

    private static bool HasUpgrade(ShopSession shop, NetworkAccount account, ResourceId id) =>
        shop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades).TryGet(id, out _) && account.HasNetworkUpgrade(id);

    private static void AddShabby(NetworkUpgradeRewards batch, ResourceId itemId) =>
        batch.Add(itemId, static item =>
        {
            if (item.TryGet<IItemCondition>(out var condition)) condition.SetShabby(true);
        });

    private static bool PlayerOwnsItem(ShopSession shop, ResourceId itemId) =>
        shop.Catalog.Results.Get(BuiltInFlows.Items).TryGet(itemId, out var def) &&
        shop.Player.HeldItems.Count(def) > 0;
}
