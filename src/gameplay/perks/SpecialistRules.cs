using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Unity;

namespace ProbablyOverhaul.Perks;

/// <summary>Rule queries for the Specialist starting perk and profession-scoped network upgrades.</summary>
public static class SpecialistRules
{
    public const int FirstUnlockPricePercent = 200;
    public const int FirstUnlockPriceStepPercent = 100;
    public const int AppraisalJoinSurchargePercent = 300;
    public const int ExtraPerkSlots = 3;

    public const string VisualInspectionClientId = "mentor_visual_inspection";
    public const string ExchangeClientId = "janitorUEIntroduction";
    public const string ExchangeFenceClientId = "janitorUEIntroductionFence";

    public static ResourceId PerkId => NewGame.ShopOpenings.SpecialistPerkId;
    public static readonly ResourceId CounterfeitSpotting = ResourceId.Parse("ps::network_upgrade/counterfeit_spotting");
    public static readonly ResourceId UndergroundExchangeAccess = ResourceId.Parse("ps::network_upgrade/underground_exchange_access");
    public static readonly ResourceId FenceScenario = ResourceId.Parse("ps::scenario/fence");

    public static readonly ResourceId WaterGroup = Group("water");
    public static readonly ResourceId FarmerGroup = Group("farmer");
    public static readonly ResourceId GunsmithGroup = Group("gunsmith");
    public static readonly ResourceId ChemistGroup = Group("chemist");
    public static readonly ResourceId RancherGroup = Group("rancher");
    public static readonly ResourceId AquacultureGroup = Group("aquaculture");
    public static readonly ResourceId JunkerGroup = Group("junker");
    public static readonly ResourceId MarketplaceGroup = Group("marketplace");
    public static readonly ResourceId InspectionGroup = Group("inspection");
    public static readonly ResourceId UndergroundExchangeGroup = Group("underground_exchange");
    public static readonly ResourceId WinemakerGroup = Group("winemaker");

    private static ResourceId Group(string name) => new(ResourceId.VanillaSource, "specialist_group", name);

    public static bool IsActive(ShopSession shop) =>
        shop?.Player.Properties.GetOrDefault(ShopPlayerProperties.Specialist) == true;

    public static bool IsSawyerCrew(ShopSession shop) =>
        shop?.Player.Properties.GetOrDefault(ShopPlayerProperties.JanitorialMembership) == true;

    /// <summary>When both Specialist and Sawyer's Crew are taken on a non-Fence opening, silently grants Underground Exchange access and an Exchange Directive (101-rev4).</summary>
    public static bool GrantSawyerCrewExchangeIfEligible(ShopSession shop)
    {
        if (!IsActive(shop) || !IsSawyerCrew(shop) || shop.StartingScenarioId?.Equals(FenceScenario) == true)
            return false;
        if (!shop.TryGet<NetworkAccount>(out var account) || account.HasNetworkUpgrade(UndergroundExchangeAccess))
            return false;
        account.GrantNetworkAccess(UndergroundExchangeAccess);
        if (shop.TryGet<UndergroundExchange>(out var exchange))
            exchange.Unlocked = true;
        shop.AddStartingItem(Gameplay.StockItem.Item("exchange_directive"), ShopArea.Storage);
        return true;
    }

    public static SpecialistGroupDefinition FindGroup(ShopSession shop, ResourceId upgradeId)
    {
        if (shop == null) return null;
        var groups = shop.Catalog.Results.Get(BuiltInFlows.SpecialistGroups);
        var upgrades = shop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades);
        if (upgrades.TryGet(upgradeId, out var definition) && definition.Group is ResourceId explicitGroup &&
            groups.TryGet(explicitGroup, out var resolved))
            return resolved;
        foreach (var group in groups)
            if (group.Upgrades.Contains(upgradeId))
                return group;
        return null;
    }

    public static bool IsOwnGroup(ShopSession shop, ResourceId groupId)
    {
        if (shop?.StartingScenarioId is not ResourceId scenario) return false;
        var groups = shop.Catalog.Results.Get(BuiltInFlows.SpecialistGroups);
        return groups.TryGet(groupId, out var group) && group.OwnerScenarios.Contains(scenario);
    }

    public static bool IsGroupOpened(ShopSession shop, ResourceId groupId)
    {
        if (shop == null || !shop.TryGet<NetworkAccount>(out var account)) return false;
        var groups = shop.Catalog.Results.Get(BuiltInFlows.SpecialistGroups);
        if (!groups.TryGet(groupId, out var group)) return false;
        foreach (var upgradeId in group.Upgrades)
            if (account.HasNetworkUpgrade(upgradeId))
                return true;
        foreach (var upgrade in shop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades))
            if (upgrade.Group is ResourceId explicitGroup && explicitGroup.Equals(groupId) &&
                account.HasNetworkUpgrade(upgrade.Id))
                return true;
        return false;
    }

    public static int CountOutsideGroupsOpened(ShopSession shop)
    {
        if (shop == null) return 0;
        var opened = new HashSet<ResourceId>();
        var groups = shop.Catalog.Results.Get(BuiltInFlows.SpecialistGroups);
        bool sawyerCrew = IsSawyerCrew(shop);
        foreach (var group in groups)
        {
            if (!opened.Contains(group.Id) && !IsOwnGroup(shop, group.Id) &&
                !(sawyerCrew && group.Id.Equals(UndergroundExchangeGroup)) &&
                IsGroupOpened(shop, group.Id))
                opened.Add(group.Id);
        }
        return opened.Count;
    }

    public static int GetPricePercent(ShopSession shop, ResourceId upgradeId)
    {
        if (shop == null || !IsActive(shop)) return 100;
        var group = FindGroup(shop, upgradeId);
        if (group == null || IsOwnGroup(shop, group.Id) || IsGroupOpened(shop, group.Id))
            return 100;
        return checked(FirstUnlockPricePercent + FirstUnlockPriceStepPercent * CountOutsideGroupsOpened(shop));
    }

    public static bool IsUpgradeHidden(ShopSession shop, ResourceId upgradeId)
    {
        if (shop == null) return false;
        if (upgradeId.Equals(UndergroundExchangeAccess))
        {
            if (!IsActive(shop) || IsOwnGroup(shop, UndergroundExchangeGroup))
                return true;
            if (shop.Player.Get<StoryFlags>().Get<bool>("sawyer.dead"))
                return !shop.TryGet<NetworkAccount>(out var account) || !account.HasNetworkUpgrade(upgradeId);
            return false;
        }
        if (upgradeId.Equals(CounterfeitSpotting))
            return !IsActive(shop) || IsOwnGroup(shop, InspectionGroup);
        return false;
    }

    public static bool IsUpgradeVisible(ShopSession shop, ResourceId upgradeId) =>
        !IsUpgradeHidden(shop, upgradeId);

    public static bool IsInspectionBought(ShopSession shop) =>
        shop != null && shop.TryGet<NetworkAccount>(out var account) && account.HasNetworkUpgrade(CounterfeitSpotting);

    public static bool CanInspectVisually(ShopSession shop)
    {
        if (IsActive(shop) && !IsOwnGroup(shop, InspectionGroup))
            return IsInspectionBought(shop);
        return true;
    }

    public static bool CanUseExchange(ShopSession shop)
    {
        if (IsActive(shop) && !IsOwnGroup(shop, UndergroundExchangeGroup))
            return shop.TryGet<NetworkAccount>(out var account) && account.HasNetworkUpgrade(UndergroundExchangeAccess);
        return true;
    }

    public static bool CanGetBlackLamp(ShopSession shop) => CanUseExchange(shop);

    public static int GetAppraisalJoinPricePercent(ShopSession shop)
    {
        if (!IsActive(shop) || IsOwnGroup(shop, InspectionGroup))
            return 100;
        return AppraisalJoinSurchargePercent;
    }

    public static bool IsClientBlocked(ShopSession shop, string clientId)
    {
        if (string.IsNullOrEmpty(clientId) || !IsActive(shop)) return false;
        return clientId switch
        {
            VisualInspectionClientId => !IsOwnGroup(shop, InspectionGroup),
            ExchangeClientId or ExchangeFenceClientId => !IsOwnGroup(shop, UndergroundExchangeGroup),
            _ => false
        };
    }

    public static bool CanScheduleClient(ShopSession shop, string clientId) =>
        !IsClientBlocked(shop, clientId);

    public static string FormatPriceNote(ShopSession shop, ResourceId upgradeId)
    {
        int percent = GetPricePercent(shop, upgradeId);
        if (percent <= 100) return null;
        string perkName = shop.Texts.ForSource(ResourceId.VanillaSource).Bind(PerkId, "title", "Specialist").Value;
        return shop.Texts.ForSource(ResourceId.VanillaSource)
            .Bind(ShopWindows.Network, "specialist_price", "{0}: your first upgrade from another profession costs {1}% of its normal price.")
            .Format(perkName, percent);
    }
}
