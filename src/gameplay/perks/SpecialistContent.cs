using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Perks;

/// <summary>Registers the Specialist perk profession groups and the two Specialist-scoped network upgrades.</summary>
public static class SpecialistContent
{
    private static readonly object PriceModifierSource = new();
    private static readonly object StatusNoteSource = new();

    public static void Register(RegistrationPlan plan)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));

        plan.OnRegister(BuiltInFlows.SpecialistGroups, writer =>
        {
            static ResourceId[] Scenarios(params string[] ids) =>
                ids.Select(static id => new ResourceId(ResourceId.VanillaSource, "scenario", id)).ToArray();
            static ResourceId[] Upgrades(params string[] ids) =>
                ids.Select(static id => new ResourceId(ResourceId.VanillaSource, "network_upgrade", id)).ToArray();

            var apprentice = Scenarios("apprentice", "rock_bottom");
            void Group(ResourceId id, ResourceId[] owners, params string[] upgrades) =>
                writer.Register(new SpecialistGroupDefinition(id, owners, Upgrades(upgrades)));

            Group(SpecialistRules.WaterGroup, Scenarios("water_merchant", "chemist", "hydroponic_farmer", "aquafarmer"),
                "water_trader", "gutterflow_tap", "rustwater_tap");
            Group(SpecialistRules.FarmerGroup, Scenarios("hydroponic_farmer"),
                "retired_farmer", "plant_dna");
            Group(SpecialistRules.GunsmithGroup, Scenarios("gunsmith"),
                "retired_gunsmith", "gun_permit_i", "gun_permit_ii", "gun_permit_iii", "ammo_reloading");
            Group(SpecialistRules.ChemistGroup, Scenarios("chemist"),
                "retired_chemist");
            Group(SpecialistRules.RancherGroup, Scenarios("rancher"),
                "retired_rancher");
            Group(SpecialistRules.AquacultureGroup, Scenarios("aquafarmer"),
                "aquaculture", "aquaculture_ii");
            Group(SpecialistRules.JunkerGroup, Scenarios("junker"),
                "ruined_machine_unlock", "ruined_machine1", "ruined_machine2", "ruined_machine3");
            Group(SpecialistRules.MarketplaceGroup, apprentice,
                "marketplace_requests");
            Group(SpecialistRules.InspectionGroup, apprentice,
                "counterfeit_spotting");
            Group(SpecialistRules.UndergroundExchangeGroup, Scenarios("fence"),
                "underground_exchange_access");
            Group(SpecialistRules.WinemakerGroup, Array.Empty<ResourceId>(),
                "winemaker");
        });

        plan.OnRegister(BuiltInFlows.NetworkUpgrades, writer =>
        {
            writer.OnShopCreated(static shop =>
            {
                var account = shop.Get<NetworkAccount>();
                account.SetPriceModifier(PriceModifierSource, (upgrade, factor) =>
                    factor * SpecialistRules.GetPricePercent(shop, upgrade.Id) / 100m);
                account.SetStatusNote(StatusNoteSource, upgrade =>
                    SpecialistRules.FormatPriceNote(shop, upgrade.Id));
            });

            var counterfeit = new NetworkUpgradeDefinition(
                SpecialistRules.CounterfeitSpotting,
                writer.Texts.ForSource(ResourceId.VanillaSource).Bind(SpecialistRules.CounterfeitSpotting, "title", "Counterfeit Spotting"),
                350,
                rewards: static batch =>
                {
                    var shop = batch.Shop;
                    var flags = shop.Player.Get<StoryFlags>();
                    batch.Add(ShopStoryContent.Paper, static page => MentorPages.Print(page, "visual_inspection"));
                    batch.Add(StockItem.Item("cigarette_guide"));
                    batch.Add(StockItem.Item("cigarette_color"));
                    batch.Add(StockItem.Item("magnifier"));
                    if (!flags.Get<bool>(ShopStoryContent.StampsIntroduced) &&
                        shop.Player.Properties.Get(ShopPlayerProperties.CommissaryAccess))
                    {
                        batch.Add(ShopStoryContent.Paper, static page => MentorPages.Print(page, "stamp"));
                        batch.Add(ShopStoryContent.Paper, static page => MentorPages.Print(page, "commissary"));
                        batch.Add(StockItem.Item("stamp_guide"));
                        batch.Add(StockItem.Item("logo_checker"));
                    }
                    if (!flags.Get<bool>(InspectionSupplies.InjectorsIntroduced))
                        batch.Add(StockItem.Item("injector_guide"));
                },
                applyToShop: static shop =>
                {
                    var flags = shop.Player.Get<StoryFlags>();
                    flags.Set("tutorial.visualInspectionIntroduced", true);
                    if (!flags.Get<bool>(ShopStoryContent.StampsIntroduced) &&
                        shop.Player.Properties.Get(ShopPlayerProperties.CommissaryAccess))
                        flags.Set(ShopStoryContent.StampsIntroduced, true);
                    if (!flags.Get<bool>(InspectionSupplies.InjectorsIntroduced))
                        flags.Set(InspectionSupplies.InjectorsIntroduced, true);
                },
                isVisible: static shop => SpecialistRules.IsUpgradeVisible(shop, SpecialistRules.CounterfeitSpotting))
            {
                Group = SpecialistRules.InspectionGroup
            };
            writer.Register(counterfeit);

            var exchange = new NetworkUpgradeDefinition(
                SpecialistRules.UndergroundExchangeAccess,
                writer.Texts.ForSource(ResourceId.VanillaSource).Bind(SpecialistRules.UndergroundExchangeAccess, "title", "Underground Exchange Access"),
                300,
                rewards: static batch => batch.Add(StockItem.Item("exchange_directive")),
                applyToShop: static shop => shop.Get<UndergroundExchange>().Unlocked = true,
                isVisible: static shop => SpecialistRules.IsUpgradeVisible(shop, SpecialistRules.UndergroundExchangeAccess))
            {
                Group = SpecialistRules.UndergroundExchangeGroup
            };
            writer.Register(exchange);
        });
    }
}
