using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Scavenging;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Machines;

internal static class Rev2DifficultyParity
{
    internal static void Run(Action<bool, string> Assert)
    {
        using var bus = new EventBus(e => throw e);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        content.Load(new[] { new BaseGameContent() });
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        Assert(setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice")), "select network parity scenario");
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var run = GameRun.Create(setup.CreateRequest(), content);
        var shop = run.Shop;
        var policy = HiddenStashPolicyDefinition.Resolve(shop);
        void check(bool value) => Assert(value, "101-rev2 hidden-stash snapshot");
        check(Math.Abs(policy.ComputeDiscoveryChance.Value(shop) - 0.5) < 1e-6);
        shop.SetConsoleDay(6); // elapsed = 5 -> 0.5 + 1.0 = 1.5
        check(Math.Abs(policy.ComputeDiscoveryChance.Value(shop) - 1.5) < 1e-6);
        shop.Player.Properties.GetProperty(ShopPlayerProperties.Luck).SetBase(100);
        check(Math.Abs(policy.ComputeDiscoveryChance.Value(shop) - 3.0) < 1e-6);
        shop.Player.Properties.GetProperty(ShopPlayerProperties.Luck).SetBase(-200);
        check(policy.ComputeDiscoveryChance.Value(shop) == 0.0);
        shop.Player.Properties.GetProperty(ShopPlayerProperties.Luck).SetBase(0);

        // Fence scenario baseline = 2.5% on day 1.
        var fenceSetup = new NewGameSetup(content.NewGame, content.Perks, false);
        check(fenceSetup.TrySelectScenario(SpecialistRules.FenceScenario));
        fenceSetup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using (var fenceRun = GameRun.Create(fenceSetup.CreateRequest(), content))
            check(Math.Abs(policy.ComputeDiscoveryChance.Value(fenceRun.Shop) - 2.5) < 1e-6);

        var stashItem = content.ItemFactory.Create(HiddenStashContent.ItemId);
        using (stashItem)
        {
            var stash = stashItem.Get<HiddenStashContainer>();
            check(stash.RequiredRepairs.Value == 4);
            stash.Unlock();
            check(stash.EnsureLooted(shop));
            var lootItems = stash.ContainedItems.ToArray();
            check(lootItems.Any(i => i.Definition.Id.Id == "energy_credit" && i.Get<IItemPower>().Available == 24));
            check(lootItems.Any(i => i.Definition.Id.Id == "module_programmer" && i.Get<IItemCondition>().Shabby));
            check(lootItems.Any(i => i.Definition.Id.Id == "processed_meat"));
            check(lootItems.Any(i => i.Definition.Id.Id == "water_ration_small"));
            check(!stash.EnsureLooted(shop));

        }
        // Service cost scaling flags (exact 8 services)
        var scaledIds = content.Results.Get(BuiltInFlows.NightServices)
            .Where(s => s.ScalesWithDifficulty)
            .Select(s => s.Id.Id)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();
        var expectedScaled = new[]
        {
            "buyer_referral", "criminal_network", "insurance", "janitorial",
            "power", "security_informant", "seller_referral", "wild_fixer"
        };
        Assert(scaledIds.SequenceEqual(expectedScaled), "exact 8 services scale with ServiceCostMultiplier");
        var published = content.Results.Get(BuiltInFlows.NetworkUpgrades);
        var vanilla = NetworkUpgrade.GetDefinitionsInOrder();
        foreach (var original in vanilla.Where(upgrade => !upgrade.hidden))
        {
            var id = VanillaNetworkArtwork.UpgradeId(original.id);
            Assert(published.TryGet(id,out var restored),"missing " + original.id);
            Assert(restored.Price.Value == original.cost,"base price " + original.id);
            Assert(restored.Prerequisites.SequenceEqual(original.prerequisite.Select(VanillaNetworkArtwork.UpgradeId)), "prerequisites " + original.id);
        }
        void CheckLayout(bool purchased)
        {
            var offered = published.Where(u => u.IsVisible.Value(shop)).Select(u => u.Id).ToHashSet();
            var expected = NetworkUpgradeLayout.Build(vanilla.FindAll(u => !u.hidden &&
                u.id is not ("COUNTERFEIT_SPOTTING" or "UNDERGROUND_EXCHANGE_ACCESS") &&
                (purchased || u.tab != "Advanced")));
            var actual = VanillaNetworkArtwork.Layout(vanilla,offered);
            IEnumerable<string> Cells(List<NetworkUpgradeLayout.Tab> tabs) =>
                from tab in tabs from card in tab.cards from cell in card.cells
                select $"{tab.tab}/{card.subtitle}/{card.recommended}/{cell.id}/{cell.column}/{cell.row}/{cell.connectorToNext}";
            Assert(Cells(expected).SequenceEqual(Cells(actual)), "groups, order, recommended copies and connectors");
            foreach (var (group,count) in new[] { ("Favor",2),("Informant",5) })
                Assert(actual.SelectMany(t => t.cards).Single(c => !c.recommended && c.subtitle == group).cells.Count == count, group);
        }
        CheckLayout(false);
        var lease = shop.GetLease();
        Assert(lease.Buy(run.Player,lease.DueDay,0),"test shop acquires property");
        CheckLayout(true);
        var sections = content.Results.Get(BuiltInFlows.DifficultySections);
        var settings = content.Results.Get(BuiltInFlows.DifficultySettings);
        var upstreamSections = CustomDifficulty.Sections;
        var upstreamSettings = CustomDifficulty.Settings;
        Assert(sections.Count == upstreamSections.Count && sections.Count == 6, "expected 6 difficulty sections");
        for (int i = 0; i < upstreamSections.Count; i++)
            Assert(sections[i].Key == upstreamSections[i].id, "section mismatch at " + i + ": " + sections[i].Key);

        Assert(settings.Count == upstreamSettings.Count && settings.Count == 37, "expected 37 difficulty settings");
        for (int i = 0; i < upstreamSettings.Count; i++)
        {
            var actual = settings[i];
            var expected = upstreamSettings[i];
            Assert(actual.Key == expected.id, "setting id mismatch: " + actual.Key + " vs " + expected.id);
            Assert(actual.SectionKey == expected.section, "setting section mismatch on " + actual.Key);
            Assert((actual.Kind == DifficultySettingKind.Toggle) == (expected.kind == DifficultySetting.Kind.Toggle), "setting kind mismatch on " + actual.Key);
            Assert(Math.Abs(actual.Min - expected.min) < 1e-4f && Math.Abs(actual.Max - expected.max) < 1e-4f && Math.Abs(actual.Step - expected.step) < 1e-4f,
                "setting range mismatch on " + actual.Key);
            Assert((actual.Harder == DifficultyHarderDirection.Higher) == (expected.harder == DifficultySetting.Harder.Higher),
                "setting direction mismatch on " + actual.Key);
            Assert((actual.FloorSettingKey ?? "") == (expected.notBelow ?? ""), "setting floor mismatch on " + actual.Key);
        }

        var custom = content.NewGame.GetDifficulty(CustomDifficultyContent.CustomDifficultyId);
        Assert(custom.Order == 500 && custom.Unranked && custom.AchievementsDisabled && custom.HideEffectLines, "custom difficulty metadata");
        Assert(custom.RuleDescriptions != null && custom.RuleDescriptions.Count == 1, "custom difficulty note line");
        Assert(ProbablyOverhaul.Adapters.Vanilla.NativeItemTextFields.OpeningTable("difficulty_section", "difficulty_section_trade") == "MainMenu", "section loc table is MainMenu");
        Assert(ProbablyOverhaul.Adapters.Vanilla.NativeItemTextFields.OpeningTable("difficulty_setting", "difficulty_setting_retail_markup") == "MainMenu", "setting loc table is MainMenu");
    }

}
