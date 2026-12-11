using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.NewGame;

/// <summary>Registers the vanilla custom difficulty entry, its six sections, and all 37 upstream settings.</summary>
public static class CustomDifficultyContent
{
    public static ResourceId CustomDifficultyId { get; } = new(ResourceId.VanillaSource, "difficulty", "custom");
    public static ResourceId NormalDifficultyId { get; } = new(ResourceId.VanillaSource, "difficulty", "normal");

    public static IReadOnlyList<ResourceId> DefaultPresetIds { get; } = Array.AsReadOnly(new[]
    {
        new ResourceId(ResourceId.VanillaSource, "difficulty", "cozy"),
        new ResourceId(ResourceId.VanillaSource, "difficulty", "normal"),
        new ResourceId(ResourceId.VanillaSource, "difficulty", "hard"),
        new ResourceId(ResourceId.VanillaSource, "difficulty", "challenge")
    });

    public static string SectionTrade => "trade";
    public static string SectionRent => "rent";
    public static string SectionProperty => "property";
    public static string SectionReputation => "reputation";
    public static string SectionSecurity => "security";
    public static string SectionAssistance => "assistance";

    private const decimal DefaultTradeFavorRate = 0.05m;

    public static CustomDifficultyState CreateState(NewGameCatalog catalog, FlowResults results,
        IReadOnlyList<ResourceId> presets = null)
    {
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));
        if (results == null) throw new ArgumentNullException(nameof(results));
        return new CustomDifficultyState(
            catalog,
            results.Get(BuiltInFlows.DifficultySections),
            results.Get(BuiltInFlows.DifficultySettings),
            presets);
    }

    internal static void Configure(RegistrationPlan plan, Func<ResourceId, string, string, string, TextRef> bind)
    {
        TextRef Label(ContentContext writer, ResourceId id, string field, string key, string english) =>
            bind?.Invoke(id, field, key, english) ?? writer.Texts.ForSource(id.Source).Bind(id, field, english);

        plan.OnRegister(BuiltInFlows.DifficultySections, w =>
        {
            void Section(string key, int order, string locKey, string english)
            {
                var id = new ResourceId(ResourceId.VanillaSource, "difficulty_section", key);
                w.Register(new DifficultySectionDefinition(id, key, Label(w, id, "label", locKey, english), order));
            }
            Section(SectionTrade, 100, "difficulty_section_trade", "Trade");
            Section(SectionRent, 200, "difficulty_section_rent", "Rent and Services");
            Section(SectionProperty, 300, "difficulty_section_property", "Property");
            Section(SectionReputation, 400, "difficulty_section_reputation", "Reputation and Favor");
            Section(SectionSecurity, 500, "difficulty_section_security", "Security");
            Section(SectionAssistance, 600, "difficulty_section_assistance", "Assistance");
        });

        plan.OnRegister(BuiltInFlows.DifficultySettings, w =>
        {
            var catalog = w.NewGame;
            int nextOrder = 10;
            void Slider(string key, string section, float min, float max, float step, DifficultyHarderDirection harder,
                string locKey, string english, string tipKey, string tipEnglish,
                Func<DifficultyDefinition, float> read, Action<DifficultyDefinition, float> write,
                string floorKey = null)
            {
                var id = new ResourceId(ResourceId.VanillaSource, "difficulty_setting", key);
                var label = Label(w, id, "label", locKey, english);
                var tip = tipKey != null ? Label(w, id, "tooltip", tipKey, tipEnglish) : null;
                w.Register(new DifficultySettingDefinition(id, key, section, DifficultySettingKind.Slider,
                    min, max, step, harder, label, tip, read, write, nextOrder, floorKey));
                nextOrder += 10;
            }
            void Toggle(string key, string section, DifficultyHarderDirection harder,
                string locKey, string english, string tipKey, string tipEnglish,
                Func<DifficultyDefinition, bool> read, Action<DifficultyDefinition, bool> write)
            {
                var id = new ResourceId(ResourceId.VanillaSource, "difficulty_setting", key);
                var label = Label(w, id, "label", locKey, english);
                var tip = tipKey != null ? Label(w, id, "tooltip", tipKey, tipEnglish) : null;
                w.Register(new DifficultySettingDefinition(id, key, section, DifficultySettingKind.Toggle,
                    0f, 1f, 1f, harder, label, tip,
                    r => read(r) ? 1f : 0f,
                    (r, v) => write(r, v >= 0.5f),
                    nextOrder));
                nextOrder += 10;
            }

            const DifficultyHarderDirection Higher = DifficultyHarderDirection.Higher;
            const DifficultyHarderDirection Lower = DifficultyHarderDirection.Lower;

            // Trade
            Slider("retail_markup", SectionTrade, 0f, 30f, 1f, Lower,
                "difficulty_setting_retail_markup", "Retail markup (%)", null, null,
                r => r.RetailMarkupPercent, (r, v) => r.RetailMarkupPercent = Whole(v));
            Slider("supplier_markup", SectionTrade, 0.5f, 4f, 0.25f, Higher,
                "difficulty_setting_supplier_markup", "Supplier markup (multiplier)", null, null,
                r => (float)r.SupplierMarkupMultiplier, (r, v) => r.SupplierMarkupMultiplier = Dec(v));
            Slider("retired_supplier_markup", SectionTrade, 0f, 60f, 5f, Higher,
                "difficulty_setting_retired_supplier_markup", "Retired merchants' markup (%)", null, null,
                r => r.RetiredSupplierMarkup, (r, v) => r.RetiredSupplierMarkup = Whole(v));
            Slider("clearance_discount", SectionTrade, 0f, 40f, 1f, Higher,
                "difficulty_setting_clearance_discount", "Clearance discount (%)", null, null,
                r => r.MerchantPurchaseDiscount, (r, v) =>
                {
                    int discount = Whole(v);
                    if (discount != r.MerchantPurchaseDiscount) r.StreetDealerDiscount = discount;
                    r.MerchantPurchaseDiscount = discount;
                });
            Slider("contraband_markup", SectionTrade, 0.5f, 2f, 0.05f, Lower,
                "difficulty_setting_contraband_markup", "Contraband markups (multiplier)", null, null,
                r => (float)r.ContrabandMarkupMultiplier, (r, v) => r.ContrabandMarkupMultiplier = Dec(v));
            Slider("inventor_markup", SectionTrade, 0f, 150f, 5f, Higher,
                "difficulty_setting_inventor_markup", "Dr. Jackson's markup (%)", null, null,
                r => r.InventorMarkup, (r, v) => r.InventorMarkup = Whole(v));
            Slider("upgrade_prices", SectionTrade, 0.5f, 3f, 0.05f, Higher,
                "difficulty_setting_upgrade_prices", "Wild's Network prices (multiplier)", null, null,
                r => (float)r.UpgradePriceMultiplier, (r, v) => r.UpgradePriceMultiplier = Dec(v));

            // Rent and Services
            Slider("starting_rent", SectionRent, 50f, 1000f, 10f, Higher,
                "difficulty_setting_starting_rent", "Starting rent",
                "difficulty_setting_starting_rent_tip", "The weekly rent at the start of the run. Some specializations add their own modifier.",
                r => r.StartingRent, (r, v) => r.StartingRent = Whole(v));
            Slider("rent_increase", SectionRent, 0f, 20f, 0.5f, Higher,
                "difficulty_setting_rent_increase", "Rent increase (%)", null, null,
                r => GrowthPercent(r.RentIncreaseMultiplier), (r, v) => r.RentIncreaseMultiplier = Growth(v));
            Toggle("landlord_grace", SectionRent, Lower,
                "difficulty_setting_landlord_grace", "Start with Rent Grace",
                "difficulty_setting_landlord_grace_tip", "Allows you to miss one rent payment and pay it together with the next.",
                r => r.LandlordGraceOwnedAtStart, (r, v) => r.LandlordGraceOwnedAtStart = v);
            Slider("service_cost", SectionRent, 0.5f, 3f, 0.05f, Higher,
                "difficulty_setting_service_cost", "Nightly service fees (multiplier)", null, null,
                r => (float)r.ServiceCostMultiplier, (r, v) => r.ServiceCostMultiplier = Dec(v));
            Slider("vendor_permit_fee", SectionRent, 0f, 10000f, 100f, Higher,
                "difficulty_setting_vendor_permit_fee", "Vendor permit price", null, null,
                r => r.BusinessPermitFee, (r, v) => r.BusinessPermitFee = Whole(v));
            Slider("permit_bribe", SectionRent, 0.5f, 3f, 0.25f, Higher,
                "difficulty_setting_permit_bribe", "Permit official's bribe (multiplier)", null, null,
                r => (float)r.PermitBribeMultiplier, (r, v) => r.PermitBribeMultiplier = Dec(v));

            // Property
            Slider("property_price", SectionProperty, 6000f, 100000f, 1000f, Higher,
                "difficulty_setting_property_price", "Property price", null, null,
                r => r.PropertyBasePrice, (r, v) => r.PropertyBasePrice = Whole(v));
            Slider("property_increase_start_day", SectionProperty, 10f, 150f, 5f, Lower,
                "difficulty_setting_property_increase_start_day", "Day the property price starts rising", null, null,
                r => r.PropertyPriceIncreaseStartDay, (r, v) => r.PropertyPriceIncreaseStartDay = Whole(v));
            Slider("property_increase_per_day", SectionProperty, 0f, 400f, 5f, Higher,
                "difficulty_setting_property_increase_per_day", "Property price rise per day", null, null,
                r => r.PropertyDailyStep, (r, v) => r.PropertyDailyStep = Whole(v));
            Slider("property_max_price", SectionProperty, 6000f, 200000f, 1000f, Higher,
                "difficulty_setting_property_max_price", "Maximum property price", null, null,
                r => r.PropertyBasePrice + r.PropertyIncreaseCap,
                (r, v) => r.PropertyIncreaseCap = Math.Max(0, Whole(v) - r.PropertyBasePrice),
                floorKey: "property_price");
            Slider("mortgage_interest", SectionProperty, 0f, 200f, 5f, Higher,
                "difficulty_setting_mortgage_interest", "Mortgage interest (%)",
                "difficulty_setting_mortgage_interest_tip", "The annual interest rate on the loan shark's mortgage for the store.",
                r => r.MortgageInterest, (r, v) => r.MortgageInterest = Whole(v));
            Slider("mortgage_weeks", SectionProperty, 4f, 24f, 1f, Lower,
                "difficulty_setting_mortgage_weeks", "Mortgage length (weeks)", null, null,
                r => r.MortgageWeeks, (r, v) => r.MortgageWeeks = Whole(v));
            Slider("mortgage_down_payment", SectionProperty, 5f, 50f, 2.5f, Higher,
                "difficulty_setting_mortgage_down_payment", "Mortgage down payment (%)",
                "difficulty_setting_mortgage_down_payment_tip", "The share of the property price paid up front. The mortgage is offered once you hold twice that amount.",
                r => Percent(r.MortgageDownShare), (r, v) => r.MortgageDownShare = Rate(v));

            // Reputation and Favor
            Slider("reputation_gain", SectionReputation, 0.25f, 2f, 0.05f, Lower,
                "difficulty_setting_reputation_gain", "Reputation gains (multiplier)", null, null,
                r => (float)r.ReputationGainMultiplier, (r, v) => r.ReputationGainMultiplier = Math.Round(v, 3, MidpointRounding.ToEven));
            Slider("reputation_loss", SectionReputation, 0.25f, 3f, 0.05f, Higher,
                "difficulty_setting_reputation_loss", "Reputation losses (multiplier)", null, null,
                r => (float)r.ReputationLossMultiplier, (r, v) => r.ReputationLossMultiplier = Math.Round(v, 3, MidpointRounding.ToEven));
            Slider("appraisal_gain", SectionReputation, 0.25f, 2f, 0.05f, Lower,
                "difficulty_setting_appraisal_gain", "Appraiser Board progress gains (multiplier)", null, null,
                r => (float)r.AppraisalProgressGain, (r, v) => r.AppraisalProgressGain = Dec(v));
            Slider("appraisal_loss", SectionReputation, 0.25f, 3f, 0.05f, Higher,
                "difficulty_setting_appraisal_loss", "Appraiser Board progress losses (multiplier)", null, null,
                r => (float)r.AppraisalProgressLoss, (r, v) => r.AppraisalProgressLoss = Dec(v));
            Slider("wild_favor_gain", SectionReputation, 0f, 3f, 0.05f, Lower,
                "difficulty_setting_wild_favor_gain", "Wild's favor gains (multiplier)",
                "difficulty_setting_wild_favor_gain_tip", "Scales the favor earned from trades and from the fees of Wild's services.",
                r => (float)r.WildFavorGainMultiplier, (r, v) => r.WildFavorGainMultiplier = Dec(v));
            Toggle("trade_favor", SectionReputation, Lower,
                "difficulty_setting_trade_favor", "Earn Wild's favor from trading", null, null,
                r => r.TradeFavorRate > 0m, (r, v) =>
                {
                    if (!v) r.TradeFavorRate = 0m;
                    else if (r.TradeFavorRate <= 0m)
                        r.TradeFavorRate = catalog.TryGetDifficulty(NormalDifficultyId, out var normal)
                            ? normal.TradeFavorRate
                            : DefaultTradeFavorRate;
                });

            // Security
            Slider("crime_gain", SectionSecurity, 0.25f, 3f, 0.05f, Higher,
                "difficulty_setting_crime_gain", "Suspected crime gained (multiplier)", null, null,
                r => (float)r.CrimeGainMultiplier, (r, v) => r.CrimeGainMultiplier = Dec(v));
            Slider("evidence_gain", SectionSecurity, 0.25f, 3f, 0.05f, Higher,
                "difficulty_setting_evidence_gain", "Investigation speed (multiplier)", null, null,
                r => (float)r.EvidenceGainMultiplier, (r, v) => r.EvidenceGainMultiplier = Dec(v));
            Slider("inspector_bribe", SectionSecurity, 0.5f, 3f, 0.25f, Higher,
                "difficulty_setting_inspector_bribe", "Inspector's bribe cost (multiplier)", null, null,
                r => (float)r.InspectorBribeMultiplier, (r, v) => r.InspectorBribeMultiplier = Dec(v));
            Slider("aug_kill_presence_drop", SectionSecurity, 0f, 40f, 1f, Lower,
                "difficulty_setting_aug_kill_presence_drop", "Aug population removed per Aug shot", null, null,
                r => r.AugKillPresenceDrop, (r, v) => r.AugKillPresenceDrop = Whole(v));
            Slider("aug_left_alive_presence_rise", SectionSecurity, 0f, 30f, 1f, Higher,
                "difficulty_setting_aug_left_alive_presence_rise", "Aug population added per Aug that gets away", null, null,
                r => r.AugEscapePresenceRise, (r, v) => r.AugEscapePresenceRise = Whole(v));
            Toggle("aug_warning", SectionSecurity, Lower,
                "difficulty_setting_aug_warning", "Warning the night before an Aug visit", null, null,
                r => r.AugWarning, (r, v) => r.AugWarning = v);
            Toggle("aug_game_over", SectionSecurity, Higher,
                "difficulty_setting_aug_game_over", "Game over when the Aug population reaches 100", null, null,
                r => r.AugGameOverAtFullPresence, (r, v) => r.AugGameOverAtFullPresence = v);

            // Assistance
            Toggle("wild_bailout", SectionAssistance, Lower,
                "difficulty_setting_wild_bailout", "Wild's bailout",
                "difficulty_setting_wild_bailout_tip", "Wild sends help, one time only, if your wealth keeps falling.",
                r => r.WildBailout, (r, v) => r.WildBailout = v);
            Toggle("wild_reminders", SectionAssistance, Lower,
                "difficulty_setting_wild_reminders", "Joe Wild's reminder visits", null, null,
                r => r.WildReminders, (r, v) => r.WildReminders = v);
            Toggle("display_case_tip", SectionAssistance, Lower,
                "difficulty_setting_display_case_tip", "Display case timing tip", null, null,
                r => r.DisplayCaseTip, (r, v) => r.DisplayCaseTip = v);
            Toggle("event_end_countdown", SectionAssistance, Lower,
                "difficulty_setting_event_end_countdown", "Show when news events end", null, null,
                r => r.EventEndCountdown, (r, v) => r.EventEndCountdown = v);
        });

        plan.OnRegister(BuiltInFlows.Difficulties, (w, results) =>
        {
            var sections = results.Get(BuiltInFlows.DifficultySections);
            var settings = results.Get(BuiltInFlows.DifficultySettings);
            var id = CustomDifficultyId;
            var note = Label(w, id, "note_rules", "difficulty_custom_note_rules", "Set your own difficulty");
            var custom = new DifficultyDefinition(id,
                b => b.Own(b.Run.Player.Reputation.BindDifficultyMultipliers(
                    b.Run.Difficulty.ReputationGainMultiplier, b.Run.Difficulty.ReputationLossMultiplier)),
                Label(w, id, "title", "difficulty_custom_title", "House Rules"),
                Label(w, id, "description", "difficulty_custom_subtitle", "Custom Mode"),
                run =>
                {
                    run.Shop.Get<ShopTenancy>().StartLease(new ShopLease(
                        run.Difficulty.StartingRent, 7, run.Difficulty.RentIncreaseMultiplier));
                    if (run.Difficulty.LandlordGraceOwnedAtStart)
                        run.Shop.Get<NetworkAccount>().GrantNetworkAccess(Story.Content.LandlordVisit.Grace);
                },
                retailMarkupPercent: 15)
            {
                Order = 500,
                Unranked = true,
                AchievementsDisabled = true,
                HideEffectLines = true,
                RuleDescriptions = new[] { note }
            };
            w.Register(custom);
            w.SetCustomDifficultyResolver(custom.Id, (code, catalog, collapseExactMatch) =>
            {
                var state = new CustomDifficultyState(catalog, sections, settings);
                state.TryImport(code);
                if (collapseExactMatch)
                {
                    if (state.ExactMatchId is { } exactId && catalog.TryGetDifficulty(exactId, out var matched))
                        return (matched, null);
                    return (state.BuildDefinition(), state.ExportForRun());
                }
                return (state.BuildDefinition(), code);
            });
        });
    }

    private static int Whole(float value) => DifficultySettingDefinition.RoundToInt(value);
    private static decimal Dec(float value) => Math.Round((decimal)value, 3, MidpointRounding.ToEven);
    private static decimal Rate(float percent) => Math.Round((decimal)percent, 3, MidpointRounding.ToEven) / 100m;
    private static float Growth(float percent) => (float)(1.0 + Math.Round(percent, 3, MidpointRounding.ToEven) / 100.0);
    private static float Percent(decimal rate) => (float)Math.Round(rate * 100m, 3, MidpointRounding.ToEven);
    private static float GrowthPercent(float factor) => (float)Math.Round((factor - 1.0) * 100.0, 3, MidpointRounding.ToEven);
}
