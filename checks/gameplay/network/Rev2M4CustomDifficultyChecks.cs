using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Trading;

internal static class Rev2M4CustomDifficultyChecks
{
    private sealed class ExtraDifficultySettingMod : ContentMod
    {
        internal static readonly ResourceId SectionId = new("testmod", "difficulty_section", "extras");
        internal static readonly ResourceId SettingId = new("testmod", "difficulty_setting", "lou_demand");
        internal ExtraDifficultySettingMod() : base("testmod") { }

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.DifficultySections, w =>
                w.Register(new DifficultySectionDefinition(SectionId, "extras", w.Texts.ForSource("testmod").Bind(SectionId, "label", "Extras"), 900)));
            plan.OnRegister(BuiltInFlows.DifficultySettings, w =>
                w.Register(new DifficultySettingDefinition(SettingId, "lou_demand", "extras",
                    DifficultySettingKind.Slider, 100f, 3000f, 50f, DifficultyHarderDirection.Higher,
                    w.Texts.ForSource("testmod").Bind(SettingId, "label", "Lou demand"), null,
                    r => r.LouDemandValue,
                    (r, v) => r.LouDemandValue = (int)Math.Round(v, MidpointRounding.ToEven),
                    900)));
        }
    }

    internal static void Run(ContentRegistration content)
    {
        CheckMetadataParity(content);
        CheckSanitizeAndInputParsing(content);
        CheckCouplingFloorsAndTradeFavor(content);
        CheckRankMatchingAndCodec(content);
        CheckRunCreateCollapseAndPersistence(content);
        CheckRuntimeHooks(content);
        CheckModExtensibility();
    }

    private static void CheckMetadataParity(ContentRegistration content)
    {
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

    private static void CheckSanitizeAndInputParsing(ContentRegistration content)
    {
        var state = CustomDifficultyContent.CreateState(content.NewGame, content.Results);
        var price = state.Settings.Single(s => s.Key == "property_price");
        var supplier = state.Settings.Single(s => s.Key == "supplier_markup");
        var grace = state.Settings.Single(s => s.Key == "landlord_grace");

        Assert(price.Sanitize(float.NaN) == 6000f && price.Sanitize(float.PositiveInfinity) == 6000f, "NaN/Infinity sanitize to min");
        Assert(price.Sanitize(12500f) == 12000f && price.Sanitize(13500f) == 14000f, "midpoint-to-even snapping");
        Assert(grace.Sanitize(0.49f) == 0f && grace.Sanitize(0.5f) == 1f, "toggle sanitize threshold");

        foreach (string grouped in new[] { "12,000", "12.000", "12 000", "12\u00a0000" })
            Assert(price.TryParseInput(grouped, out float parsed) && parsed == 12000f, "grouped thousands parse: " + grouped);
        Assert(supplier.TryParseInput("1,25x", out float mult) && Math.Abs(mult - 1.25f) < 1e-4f, "decimal comma and x suffix");
        Assert(price.TryParseInput("15%", out float pct) && pct == 15f, "percent suffix parse");
        Assert(!supplier.TryParseInput("   ", out _), "blank input rejected");
    }

    private static void CheckCouplingFloorsAndTradeFavor(ContentRegistration content)
    {
        var state = CustomDifficultyContent.CreateState(content.NewGame, content.Results);
        state.ResetToPreset("normal");
        var unchanged = state.BuildDefinition();
        Assert(unchanged.MerchantPurchaseDiscount == 15 && unchanged.StreetDealerDiscount == 15, "normal discounts");

        state.SetValue("clearance_discount", 28f);
        var coupled = state.BuildDefinition();
        Assert(coupled.MerchantPurchaseDiscount == 28 && coupled.StreetDealerDiscount == 28, "clearance discount couples street dealer discount");

        state.ResetToPreset("hard");
        var hardUnchanged = state.BuildDefinition();
        Assert(hardUnchanged.MerchantPurchaseDiscount == 20 && hardUnchanged.StreetDealerDiscount == 15, "hard keeps default street dealer discount when untouched");

        state.SetValue("property_price", 50000f);
        Assert(state.GetValue("property_max_price") == 50000f, "property_max_price follows raised property_price floor");
        state.SetValue("property_max_price", 72000f);
        var builtProp = state.BuildDefinition();
        Assert(builtProp.PropertyBasePrice == 50000 && builtProp.PropertyIncreaseCap == 22000, "property cap computed from max minus base");

        state.ResetToPreset("cozy");
        Assert(state.BuildDefinition().TradeFavorRate == 0.10m, "cozy preserves 0.10 trade favor rate");
        state.SetValue("trade_favor", 0f);
        Assert(state.BuildDefinition().TradeFavorRate == 0m, "disabling trade_favor zeroes rate");
        state.ResetToPreset("hard");
        Assert(state.BuildDefinition().TradeFavorRate == 0m, "hard starts without trade favor");
        state.SetValue("trade_favor", 1f);
        Assert(state.BuildDefinition().TradeFavorRate == 0.05m, "enabling trade_favor from zero uses normal default 0.05");
    }

    private static void CheckRankMatchingAndCodec(ContentRegistration content)
    {
        var state = CustomDifficultyContent.CreateState(content.NewGame, content.Results);
        var catalog = content.NewGame;
        var hardId = new ResourceId("ps", "difficulty", "hard");
        var challengeId = new ResourceId("ps", "difficulty", "challenge");

        state.ResetToPreset("hard");
        Assert(state.IsExactMatch && state.MatchedPresetId.Equals(hardId), "exact hard match");

        state.SetValue("starting_rent", 350f);
        Assert(!state.IsExactMatch && state.MatchedPresetId.Equals(hardId), "harder than hard matches hard+");
        Assert(state.DisplayTitle.EndsWith("+", StringComparison.Ordinal), "non-exact match title appends +");
        var hardPlus = state.BuildDefinition();
        Assert(!hardPlus.AchievementsDisabledForRun, "ranked custom difficulty keeps achievements");
        Assert(hardPlus.IsAtLeast(catalog, hardId) && !hardPlus.IsAtLeast(catalog, challengeId), "IsAtLeast uses ranked preset");

        string exported = state.Export();
        Assert(exported.StartsWith("PSD1:hard;", StringComparison.Ordinal), "export prefix");
        var roundTrip = CustomDifficultyContent.CreateState(catalog, content.Results);
        Assert(roundTrip.TryImport(exported), "round-trip import succeeds");
        Assert(roundTrip.Export() == exported, "canonical export matches");

        Assert(!roundTrip.TryImport("bad-code"), "invalid prefix rejected");
        Assert(!roundTrip.TryImport("PSD1:   ;starting_rent=100"), "blank preset rejected");
        Assert(roundTrip.GetValue("starting_rent") == 350f, "failed import leaves state untouched");

        Assert(roundTrip.TryImport("psd1:unknown_preset;starting_rent=250;STARTING_RENT=900;badtoken;unknown_key=5;starting_rent=310"), "lenient PSD1 import");
        Assert(roundTrip.BasePreset == "normal", "unknown preset normalizes to normal");
        Assert(roundTrip.GetValue("starting_rent") == 310f, "ordinal case-sensitive duplicate last-wins");

        state.ResetToPreset("cozy");
        state.SetValue("starting_rent", 50f);
        Assert(!state.MatchedPresetId.HasValue && state.DisplayTitle == "House Rules", "softer than cozy is unranked House Rules");
        Assert(state.BuildDefinition().AchievementsDisabledForRun, "unranked custom difficulty disables achievements");
    }

    private static void CheckRunCreateCollapseAndPersistence(ContentRegistration content)
    {
        var hardState = CustomDifficultyContent.CreateState(content.NewGame, content.Results);
        hardState.ResetToPreset("hard");
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        Assert(setup.TrySelectScenario(new ResourceId("ps", "scenario", "apprentice")), "select apprentice");
        setup.SelectCustomDifficulty(CustomDifficultyContent.CustomDifficultyId, hardState.Export());
        using (var collapsed = GameRun.Create(setup.CreateRequest(), content))
        {
            Assert(collapsed.Difficulty.Id.Equals(new ResourceId("ps", "difficulty", "hard")), "exact match collapses to preset id");
            Assert(collapsed.CustomDifficultyCode == null, "exact match clears custom difficulty code");
        }

        var customState = CustomDifficultyContent.CreateState(content.NewGame, content.Results);
        customState.ResetToPreset("cozy");
        customState.SetValue("starting_rent", 420f);
        customState.SetValue("rent_increase", 12.5f);
        customState.SetValue("landlord_grace", 0f);
        customState.SetValue("property_increase_start_day", 15f);
        customState.SetValue("reputation_gain", 1.75f);
        setup.SelectCustomDifficulty(CustomDifficultyContent.CustomDifficultyId, customState.Export());

        JObject saved;
        using (var customRun = GameRun.Create(setup.CreateRequest(), content))
        {
            Assert(customRun.Difficulty.Id.Equals(CustomDifficultyContent.CustomDifficultyId), "custom id preserved");
            Assert(customRun.Difficulty.StartingRent == 420 && Math.Abs(customRun.Difficulty.RentIncreaseMultiplier - 1.125f) < 1e-4f, "rent properties applied");
            Assert(!customRun.Difficulty.LandlordGraceOwnedAtStart, "landlord grace cleared");
            Assert(customRun.Shop.GetLease().WeeklyRent == 420, "lease uses custom starting rent");
            Assert(!customRun.Shop.Get<NetworkAccount>().HasNetworkUpgrade(ProbablyOverhaul.Story.Content.LandlordVisit.Grace), "landlord grace not granted");
            Assert(content.NewGame.GetDifficulty(new ResourceId("ps", "difficulty", "cozy")).StartingRent == 200, "catalog preset unmutated");
            saved = customRun.SaveData();
            Assert(saved.Value<int>("version") == 3 && !string.IsNullOrEmpty(saved.Value<string>("customDifficultyCode")), "snapshot v3 carries customDifficultyCode");
        }

        using (var restored = GameRun.Restore(saved, content))
        {
            Assert(restored.Difficulty.Id.Equals(CustomDifficultyContent.CustomDifficultyId), "restored custom id");
            Assert(restored.Difficulty.StartingRent == 420 && restored.Difficulty.PropertyPriceIncreaseStartDay == 15, "restored custom rules");
            Assert(Math.Abs(restored.Difficulty.ReputationGainMultiplier - 1.75d) < 1e-4d, "restored reputation multiplier");
        }

        var corrupt = (JObject)saved.DeepClone();
        corrupt["customDifficultyCode"] = "CORRUPT";
        using (var fallback = GameRun.Restore(corrupt, content))
        {
            Assert(fallback.Difficulty.Id.Equals(CustomDifficultyContent.CustomDifficultyId), "corrupt custom save keeps custom id");
            Assert(fallback.Difficulty.StartingRent == 200 && fallback.Difficulty.RetailMarkupPercent == 15, "corrupt custom code falls back to normal rules");
            Assert(fallback.CustomDifficultyCode == "CORRUPT", "restore preserves raw customDifficultyCode");
        }

        var withModToken = (JObject)saved.DeepClone();
        string rawWithMod = withModToken.Value<string>("customDifficultyCode") + ";mod_extra=42";
        withModToken["customDifficultyCode"] = rawWithMod;
        using (var preserved = GameRun.Restore(withModToken, content))
            Assert(preserved.SaveData().Value<string>("customDifficultyCode") == rawWithMod, "restore/save retains unknown modded tokens");

        var presetWithStray = (JObject)saved.DeepClone();
        presetWithStray["difficulty"] = new ResourceId("ps", "difficulty", "hard").FullId;
        presetWithStray["customDifficultyCode"] = "CORRUPT";
        using (var stayedHard = GameRun.Restore(presetWithStray, content))
            Assert(stayedHard.Difficulty.Id.Equals(new ResourceId("ps", "difficulty", "hard")) && stayedHard.Difficulty.PropertyBasePrice == 24000,
                "non-custom preset ignores stray customDifficultyCode on restore");

        setup.SelectCustomDifficulty(new ResourceId("ps", "difficulty", "hard"), customState.Export());
        using (var createdHard = GameRun.Create(setup.CreateRequest(), content))
            Assert(createdHard.Difficulty.Id.Equals(new ResourceId("ps", "difficulty", "hard")) && createdHard.CustomDifficultyCode == null,
                "non-custom preset ignores stray customDifficultyCode on create");

        var badType = (JObject)saved.DeepClone();
        badType["customDifficultyCode"] = 12345;
        bool threw = false;
        try { using var _ = GameRun.Restore(badType, content); }
        catch (ArgumentException) { threw = true; }
        Assert(threw, "non-string customDifficultyCode must throw ArgumentException");
    }

    private static void CheckRuntimeHooks(ContentRegistration content)
    {
        var state = CustomDifficultyContent.CreateState(content.NewGame, content.Results);
        state.ResetToPreset("normal");
        state.SetValue("property_increase_start_day", 10f);
        state.SetValue("property_increase_per_day", 100f);
        state.SetValue("contraband_markup", 2f);
        state.SetValue("crime_gain", 2f);
        state.SetValue("evidence_gain", 2f);
        state.SetValue("permit_bribe", 2f);
        state.SetValue("inspector_bribe", 2f);
        state.SetValue("clearance_discount", 30f);
        state.SetValue("wild_favor_gain", 2f);
        state.SetValue("service_cost", 2f);
        state.SetValue("supplier_markup", 1.5f);

        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        Assert(setup.TrySelectScenario(new ResourceId("ps", "scenario", "apprentice")), "select apprentice");
        Assert(setup.TrySetSkipIntro(true, true), "skip intro");
        setup.SelectCustomDifficulty(CustomDifficultyContent.CustomDifficultyId, state.Export());
        using var run = GameRun.Create(setup.CreateRequest(), content);
        var shop = run.Shop;

        // Crime gain & evidence gain
        var investigation = shop.Get<ShopInvestigation>();
        investigation.Record(run.Player, new ResourceId("ps", "crime", "contraband"), 100);
        Assert(investigation.Outstanding == 200, "crime gain scaled by 2x");
        investigation.Advance(shop);
        Assert(investigation.Evidence == 4, "evidence gain scaled by 2x (base 2 -> 4)");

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
        var powerLine = shop.Get<ShopNightServices>().QuoteNightServices(true, out _)
            .Single(l => l.Service.Id.Id == "power");
        Assert(powerLine.Cost == 10, "power quote scaled 5 -> 10 on 2x ServiceCostMultiplier");

        // Wild favor scaling (service refund) on day 1 before rent is due
        var runtime = new ProbablyOverhaul.Runtime.ItemRuntimeContext(content.Events);
        run.Mount(runtime);
        shop.Mount(runtime);
        run.Player.AddCredits(1000);
        var buyerRef = content.Results.Get(BuiltInFlows.NightServices).Single(s => s.Id.Id == "buyer_referral");
        shop.IntroduceService(buyerRef.Id);
        shop.SetShutterOpen(true);
        shop.SetShutterOpen(false);
        Assert(shop.ClosedForDay, "shutter closed for night on day 1");
        Assert(shop.Get<ShopNightServices>().SelectNightService(buyerRef, true), "select buyer referral");
        long favorBefore = shop.Get<NetworkAccount>().NetworkFavor;
        shop.Get<ShopNightServices>().SettleServices();
        long favorAfter = shop.Get<NetworkAccount>().NetworkFavor;
        // buyer_referral cost = 10 * 2 = 20; normal refund 0.5 * wild_favor_gain 2 = 1.0 -> +20 favor
        Assert(favorAfter - favorBefore == 20, "service favor refund scaled by WildFavorGainMultiplier: got " + (favorAfter - favorBefore));

        // Property start day
        run.SetDay(15);
        Assert(shop.Get<ShopTenancy>().PropertyPrice == 12500, "custom property price start day");

        // Contraband markup (illegal + permitted + shadyMerchant visit data)
        Assert(TradeRestrictions.ContrabandMarkup(1, shop.Difficulty.ContrabandMarkupMultiplier) == 70, "scaled contraband level 1");
        Assert(TradeRestrictions.ContrabandMarkup(1, shop.Difficulty.ContrabandMarkupMultiplier) / 2 == 35, "scaled permitted level 1");
        using var visitRun = GameRun.Create(setup.CreateRequest(), content);
        var visitShop = visitRun.Shop;
        visitRun.Mount(runtime);
        visitShop.Mount(runtime);
        visitRun.Player.AddCredits(1000);
        visitRun.SetDay(15);
        visitShop.SetShutterOpen(true);
        var shady = content.Shop.Customers.Single(c => c.Id.Id == "shadyMerchant");
        var contrabandItem = content.ItemFactory.Create(StockItem.Item("dream_dust"));
        visitShop.RestoreItem(contrabandItem);
        var shadyVisit = new ShopVisit(shady.Id);
        visitShop.QueueCustomer(shadyVisit, next: true);
        Assert(visitShop.TryCallNextCustomer(), "shady merchant arrives");
        Assert(shady.BidAdjustmentPercent.Value(shadyVisit, contrabandItem) == -TradeRestrictions.ContrabandMarkup(contrabandItem.HeldRestriction(), 2m) / 2,
            "shadyMerchant uses scaled contraband markup");
        visitShop.Conversation.Close();
        Assert(visitShop.TryDismissCustomer(), "dismiss shady merchant");

        // Fractional supplier markup multiplier
        var supplier = content.Shop.Customers.Single(c => c.Id.Id == "supplier");
        Assert(supplier.Trade.SupplierMarkupPercent(visitShop) == 75, "supplier markup 50 * 1.5 = 75");

        // Street dealer discount hook via real arrival
        var dealer = content.Shop.Customers.Single(c => c.Id.Id == "street_dealer");
        var dealerVisit = new ShopVisit(dealer.Id);
        visitShop.QueueCustomer(dealerVisit, next: true);
        Assert(visitShop.TryCallNextCustomer(), "street dealer arrives");
        Assert(dealer.BidAdjustmentPercent.Value(dealerVisit, null) == -30, "street dealer discount wired to -30 via arrival");
        visitShop.Conversation.Close();
        Assert(visitShop.TryDismissCustomer(), "dismiss street dealer");

        // Inspector bribe scaling (day 15, sec rep 0 -> base 130 * 2 = 260)
        var inspectorId = new ResourceId("ps", "customer", "securityInspector");
        visitShop.QueueCustomer(new ShopVisit(inspectorId, new JObject { ["personality"] = 1, ["fromShowcase"] = false }), next: true);
        Assert(visitShop.TryCallNextCustomer(), "inspector arrives");
        var line = RoutineInspection.InspectionLine(visitShop, "choose");
        long creditsBefore = visitRun.Player.Credits;
        line.Choices[1].Select();
        Assert(creditsBefore - visitRun.Player.Credits == 260, "inspector bribe scaled 130 -> 260");

        // Permit bribe scaling on day 45 (45 % 7 == 3, base increment 25 + 6 * 10 = 85 -> scaled 170)
        using var permitRun = GameRun.Create(setup.CreateRequest(), content);
        var permitShop = permitRun.Shop;
        permitRun.Mount(runtime);
        permitShop.Mount(runtime);
        permitRun.SetDay(45);
        permitShop.SetShutterOpen(true);
        int permitBribe = permitRun.Player.Get<StoryFlags>().Get<int>(new ResourceId("ps", "story_flag", "business_permit_bribe").FullId);
        Assert(permitBribe == 170, "permit bribe increment scaled 85 -> 170: got " + permitBribe);
    }

    private static void CheckModExtensibility()
    {
        using var bus = new EventBus(e => throw e);
        var content = new ContentRegistration(new ItemRegistry(), bus);
        content.Load(new ContentMod[] { new BaseGameContent(), new ExtraDifficultySettingMod() });
        var state = CustomDifficultyContent.CreateState(content.NewGame, content.Results);
        Assert(state.Sections.Any(s => s.Key == "extras"), "mod section registered");
        Assert(state.Settings.Any(s => s.Key == "lou_demand"), "mod setting registered");
        state.SetValue("lou_demand", 1400f);
        string code = state.Export();
        Assert(code.Contains(";lou_demand=1400", StringComparison.Ordinal), "mod setting exported in PSD1");
        var imported = CustomDifficultyContent.CreateState(content.NewGame, content.Results);
        Assert(imported.TryImport(code) && imported.BuildDefinition().LouDemandValue == 1400, "mod setting round-trips and writes rule");
        content.NewGame.GetDifficulty(CustomDifficultyContent.NormalDifficultyId).TradeFavorRate = 0.08m;
        imported.ResetToPreset("hard");
        imported.SetValue("trade_favor", 1f);
        Assert(imported.BuildDefinition().TradeFavorRate == 0.08m, "enabling trade_favor reads normal preset TradeFavorRate dynamically");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception("Rev2M4CustomDifficultyChecks failed: " + message);
    }
}
