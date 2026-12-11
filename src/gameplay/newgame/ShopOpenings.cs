using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Upgrades;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;

namespace ProbablyOverhaul.NewGame;

public static class ShopOpenings
{
    public static readonly PlayerPropertyKey<bool> StandardStartingTapes = new("ps::player_property/standard_starting_tapes");
    public static readonly ResourceId SpecialistPerkId = ResourceId.Parse("ps::perk/specialist");
    private class PropertyPerk<T> : Perks.PerkDefinition
    {
        private readonly PlayerPropertyKey<T> key;
        private readonly T value;
        internal PropertyPerk(ResourceId id, PlayerPropertyKey<T> key, T value, Perks.StartingPerkOption option, Action<GameRun> start)
            : base(id, null, null, option, afterStartingItems: start)
        { this.key = key; this.value = value; }
        protected override void OnAttach(Player owner) => owner.Properties.SetModifier(key, this, value);
        protected override void OnDetach(Player owner) => owner.Properties.RemoveModifier(key, this);
    }

    private sealed class StandingPerk<T> : Perks.PerkDefinition
    {
        private readonly PlayerPropertyKey<T> key;
        private readonly T value;
        private readonly Action<Player,object,bool> additional;
        internal StandingPerk(ResourceId id, PlayerPropertyKey<T> key, T value, Perks.StartingPerkOption option,
            Action<Player,object,bool> additional, Action<Perks.PerkBinding> runtime = null, Action<GameRun> start = null)
            : base(id, runtime, null, option, afterStartingItems:start) { this.key=key; this.value=value; this.additional=additional; }
        protected override void OnAttach(Player owner) { owner.Properties.SetModifier(key,this,value); additional?.Invoke(owner,this,true); }
        protected override void OnDetach(Player owner) { owner.Properties.RemoveModifier(key,this); additional?.Invoke(owner,this,false); }
    }
    private sealed class SearchMobilityPerk : Perks.PerkDefinition
    {
        internal SearchMobilityPerk(ResourceId id, Perks.StartingPerkOption option)
            : base(id, null, null, option, afterStartingItems: run =>
            {
                var dressing = StockItem.Item("topical_bandage_item");
                run.Shop.AddStartingItem(dressing);
                run.Shop.AddStartingItem(dressing);
            }) { }
        protected override void OnAttach(Player player)
        {
            var rules = player.Get<Scavenging.ScavengingRisk>();
            rules.AdjustLimit.SetModifier(this, static (day, count) => (int)Math.Max(int.MinValue, (long)count - (day - 1) / 7));
            rules.CanSearch.SetModifier(this, static personalLimit => personalLimit >= 3);
        }
        protected override void OnDetach(Player player)
        {
            if (!player.TryGet<Scavenging.ScavengingRisk>(out var rules)) return;
            rules.CanSearch.RemoveModifier(this);
            rules.AdjustLimit.RemoveModifier(this);
        }
    }

    private class TreatablePerk : PropertyPerk<bool>, ITreatableAddiction
    {
        private readonly Func<Player, IDisposable> mount;
        internal TreatablePerk(ResourceId id, PlayerPropertyKey<bool> key, Perks.StartingPerkOption option, Action<GameRun> start,
            Func<Player, IDisposable> mount = null) : base(id, key, true, option, start) => this.mount = mount;
        protected override void OnAttach(Player owner) { base.OnAttach(owner); owner.Get<TreatableAddictions>().Register(this, mount); }
        protected override void OnDetach(Player owner)
        {
            if (owner.TryGet<TreatableAddictions>(out var addictions)) addictions.Unregister(this);
            base.OnDetach(owner);
        }
        public bool TryTreat(Player player) => player.TryRemovePerk(Id);
    }
    private sealed class DependencePerk : TreatablePerk
    {
        internal DependencePerk(ResourceId id, Perks.StartingPerkOption option, PlayerPropertyKey<bool> required,
            PlayerPropertyKey<int> days, string startingItem, ResourceId report, PlayerPropertyKey<int> relief) : base(id, required, option, run =>
            {
                run.Shop.AddStartingItem(StockItem.Item(startingItem), prepare: item =>
                {
                    if (item.TryGet<ICigaretteMarkings>(out var marks)) marks.SetMarks(1, 2, 0, 0, true);
                });
                run.Player.Properties.Set(days, 3);
            }, player => new WithdrawalEffect(player, id, report, days, relief)) { }
    }
    internal static void Configure(RegistrationPlan plan, Func<ResourceId, string, string, string, TextRef> bind)
    {
        ShopTenancy.Configure(plan);
        Perks.NightEatingState.Register(plan);
        TextRef Label(ContentContext writer, ResourceId id, string field, string key, string fallback) =>
            bind?.Invoke(id, field, key, fallback) ?? writer.Texts.ForSource(id.Source).Bind(id, field, fallback);
        plan.OnRegister(BuiltInFlows.PlayerProperties, w =>
        {
            w.Define(ShopPlayerProperties.ReportRewardMultiplier, 1m, (a,b) => checked(a * b),
                new Settings.SettingCodec<decimal>(Settings.SettingCodecs.Decimal.Write, Settings.SettingCodecs.Decimal.TryRead, value => value >= 0));
            w.Define(LocalPower.OffGrid, false, (a,b) => a || b);
            w.Define(UpgradeMaterial.RetentionPercent, 0, (a,b) => checked(a + b));
            w.Define(ShopPlayerProperties.Alert, false, (a,b) => a || b);
            w.Define(ShopPlayerProperties.NetworkPricePercent, 100, (a,b) => a*b/100);
            w.Define(ShopPlayerProperties.NetworkFavor, 0, (a,b) => checked(a+b));
            w.Define(ShopPlayerProperties.InsurancePricePercent, 100, (a,b) => a*b/100);
            w.Define(ShopHostProperties.StartingStorageWidth, 24, Math.Min);
            w.Define(ShopPlayerProperties.UpperBudgetBonus, 0, (a,b) => a+b);
            w.Define(ShopPlayerProperties.TradeReputationBonus, 0, (a,b) => a+b);
            w.Define(ShopPlayerProperties.EvidencePercent, 100, (a,b) => (int)Math.Round(a*b/100.0));
            w.Define(ShopPlayerProperties.AllowsNegotiation, true, (a,b) => a && b);
            w.Define(ShopPlayerProperties.CartelAccess, false, (a,b) => a || b);
            w.Define(StandardStartingTapes, true, (a,b) => a && b);
            w.Define(ShopPlayerProperties.NewspaperDelivery,true,(a,b) => a && b);
            w.Define(ShopHostProperties.OutingRestNights, 0, Math.Max);
            w.Define(ShopPlayerProperties.CommissaryAccess, true, (a,b) => a && b);
            w.Define(ShopPlayerProperties.PostedFugitivesVisit, true, (a,b) => a && b);
            w.Define(ShopPlayerProperties.JanitorialMembership, false, (a,b) => a || b);
            w.Define(ShopPlayerProperties.Sentinel,false,(a,b) => a || b);
            w.Define(ShopPlayerProperties.DaysSinceInjection,0);
            w.Define(ShopPlayerProperties.SentinelDamage,0);
            w.Define(ShopPlayerProperties.VisitorAdjustment, 0, (a,b) => checked(a + b));
            w.Define(ShopPlayerProperties.BaseAttractivenessAdjustment, 0, (a,b) => checked(a + b));
            w.Define(ShopPlayerProperties.SupplierDeliveryDaysOffset, 0, (a,b) => checked(a + b));
            w.OnShopCreated(shop =>
            {
                var property = shop.Player.Properties.GetProperty(ShopPlayerProperties.BaseAttractivenessAdjustment);
                var source = new object();
                var weakShop = new WeakReference<ShopSession>(shop);
                void Sync(ShopSession target, int value)
                {
                    if (value == 0) target.AttractionBase.RemoveModifier(source);
                    else target.AttractionBase.SetModifier(source, value);
                }
                void OnChanged(int _, int next)
                {
                    if (weakShop.TryGetTarget(out var target)) Sync(target, next);
                    else property.Changed -= OnChanged;
                }
                Sync(shop, property.Value);
                property.Changed += OnChanged;
            });
            w.Define(ShopPlayerProperties.WaiveOutingPenalty, false, (a,b) => a || b);
            w.Define(ShopPlayerProperties.Specialist, false, (a,b) => a || b);
            w.Define(ShopPlayerProperties.AppraisalJoinPricePercent, 100, (a,b) => a * b / 100);
        });
        plan.OnRegister(BuiltInFlows.Perks, w =>
        {
            var side = ResourceId.Parse("ps::perk/side_street");
            var prime = ResourceId.Parse("ps::perk/prime_real_estate");
            Perks.StartingPerkOption Property<T>(ResourceId id, int cost, PlayerPropertyKey<T> key, T value, ResourceId[] excludes, Action<GameRun> initialize = null, params object[] descriptionArguments)
            {
                var option = Option(id, cost, excludes).WithDescriptionArguments(descriptionArguments);
                w.Register(new PropertyPerk<T>(id, key, value, option, initialize));
                return option;
            }
            Property(side, -1, ShopPlayerProperties.BaseAttractivenessAdjustment, -50, new[] { prime }, null, 50);
            Property(prime, 0, ShopPlayerProperties.VisitorAdjustment, 1, new[] { side }, run => run.Shop.GetLease()?.AdjustWeeklyRent(75), 75);
            ResourceId Perk(string name) => new("ps", "perk", name);
            Perks.StartingPerkOption Option(ResourceId id, int cost, ResourceId[] excludes, bool mindEditable = false) =>
                new(cost, title: w.Texts.Bind(id, "title"), description: w.Texts.Bind(id, "description"), incompatible: excludes)
                    { MindEditable = mindEditable };
            Property(Perk("banned_commissary"), -1, ShopPlayerProperties.CommissaryAccess, false, new[] { Perk("welfare_program") });
            Perks.StartingPerkOption Start(string name, int cost, Action<GameRun> apply, string excluded = null, params object[] args)
            {
                var id = Perk(name);
                var option = Option(id, cost, excluded == null ? Array.Empty<ResourceId>() : new[] { Perk(excluded) }).WithDescriptionArguments(args);
                w.Register(new Perks.PerkDefinition(id, null, null, option, afterStartingItems: apply));
                return option;
            }
            var reactorPerk = Perk("makeshift_reactor");
            var handyPerk = Perk("handy");
            Perks.StartingPerkOption EquipmentOption(ResourceId id) => new(1, title: w.Texts.Bind(id,"title"), description: w.Texts.Bind(id,"description"));
            var reactorOption = EquipmentOption(reactorPerk);
            reactorOption.Disposition = Perks.PerkDisposition.Neutral;
            w.Register(new PropertyPerk<bool>(reactorPerk, LocalPower.OffGrid, true, reactorOption,
                run => run.Shop.AddStartingItem(LocalPower.Reactor)));
            w.Register(new Perks.PerkDefinition(handyPerk,null,null,EquipmentOption(handyPerk),
                afterStartingItems:run => Toolbox.GrantStartingKit(run.Shop)));
            Start("aug_menace",1,run =>
            {
                var flags = run.Player.Get<StoryFlags>();
                flags.Set(Story.Content.ShopStoryContent.AugIntroduced, true);
                flags.Set(Story.Content.ShopStoryContent.SidearmUnlocked, true);
                flags.Set(Story.Content.ShopStoryContent.AugIntroducedDay, 1);
                flags.Set(AugVisitors.NextVisit, 1 + GameplayRandom.Current.Next(2,5));
                run.Shop.AddStartingItem(StockItem.Item("aug_id_guide"));
                Story.Content.ShopStoryContent.GiveMentorPage(run.Shop, "shotgun");
            }, null, 25).Disposition = Perks.PerkDisposition.Neutral;
            Start("working_pipes",2,run =>
            {
                var account = run.Shop.Get<NetworkAccount>();
                account.GrantNetworkAccess(ShopWaterSupply.Gutter);
                account.GrantNetworkAccess(ShopWaterSupply.Rust);
                ShopWaterSupply.Install(run.Shop);
            }, "specialist");
            Start("vending",2,run =>
            {
                RetailFacilityContent.Install(run.Shop,false,50);
                run.Shop.Get<NetworkAccount>().GrantNetworkAccess(RetailFacilityContent.VendorAccess);
            });
            var hoarder = Perk("hoarder");
            w.Register(new Perks.PerkDefinition(hoarder,null,null,Option(hoarder,0,Array.Empty<ResourceId>()),
                beforeStartingItems:run => run.Shop.PlaceHoarderPiles()));
            Start("saving",1,run => run.Player.AddCredits(150), null,150);
            Start("bad_lease",-1,run => run.Shop.GetLease().AdjustWeeklyRent(40), null,40);
            Property(Perk("convict"), -1, ShopPlayerProperties.ReportRewardMultiplier, .75m, new[] { Perk("model_citizen") },
                run => run.Player.Reputation.ForFaction(FactionRanks.Security).ChangeRaw(-30), -30, 25);
            Property(Perk("model_citizen"), 1, ShopPlayerProperties.ReportRewardMultiplier, 1.5m, new[] { Perk("convict") },
                run => run.Player.Reputation.ForFaction(FactionRanks.Security).ChangeRaw(30), 30, 50);
            Property(Perk("revolution_sympathizer"), 1, ShopReputationProperties.ExtraRevolutionRequests, true,
                Array.Empty<ResourceId>(), run => run.Player.Reputation.ForFaction(FactionRanks.Revolution).ChangeRaw(25), 25);
            void ChangeAll(GameRun run, int delta)
            {
                foreach (var faction in run.Shop.Catalog.Factions)
                    if (faction.Visible.Value(run.Shop)) run.Player.Reputation.ForFaction(faction.Id).ChangeRaw(delta);
            }
            Start("well_connected",2,run => ChangeAll(run,15),"public_enemy",15);
            Start("public_enemy",-2,run => ChangeAll(run,-15),"well_connected",-15);
            void Wild(string name, int cost, string exclusion, int network, int insurance)
            {
                var id = Perk(name);
                w.Register(new StandingPerk<int>(id, ShopPlayerProperties.NetworkPricePercent, network,
                    Option(id, cost, new[] { Perk(exclusion) }).WithDescriptionArguments(Math.Abs(network - 100), Math.Abs(insurance - 100)), (player, source, add) =>
                    {
                        if (add) player.Properties.SetModifier(ShopPlayerProperties.InsurancePricePercent, source, insurance);
                        else player.Properties.RemoveModifier(ShopPlayerProperties.InsurancePricePercent, source);
                    }));
            }
            Wild("wild_favorite", 1, "wild_bad_side", 90, 50);
            Wild("wild_bad_side", -1, "wild_favorite", 110, 150);
            w.Register(new PropertyPerk<bool>(Perk("unsubscribed"), ShopPlayerProperties.NewspaperDelivery, false, null, null));
            var colorful = Perk("colorful_character");
            var extraSlots = new Perks.StartingPerkOption(1, extraSlots: 3, title: w.Texts.Bind(colorful, "title"),
                description: w.Texts.Bind(colorful, "description")) { Disposition = Perks.PerkDisposition.Neutral };
            w.Register(new Perks.PerkDefinition(colorful, null, null, extraSlots.WithDescriptionArguments(extraSlots.ExtraSlots)));
            Property(Perk("alert"),2,ShopPlayerProperties.Alert,true,Array.Empty<ResourceId>()).MindEditable = true;
            Property(Perk("minimalist"), -2, ShopHostProperties.StartingStorageWidth, 20, new[] { Perk("ascetic") }).MindEditable = true;
            Property(Perk("ascetic"), -4, ShopHostProperties.StartingStorageWidth, 16, new[] { Perk("minimalist") }, null, 16).MindEditable = true;
            Property(Perk("diplomatic"), 2, ShopPlayerProperties.TradeReputationBonus, 33, Array.Empty<ResourceId>(), null, 33).MindEditable = true;
            Property(Perk("intimidating"), 2, ShopPlayerProperties.EvidencePercent, 67, Array.Empty<ResourceId>(), null, 33).MindEditable = true;
            var awful = Perk("awful_negotiator");
            w.Register(new StandingPerk<bool>(awful, ShopPlayerProperties.AllowsNegotiation, false, Option(awful,-3,Array.Empty<ResourceId>(), mindEditable: true).WithDescriptionArguments(5),
                (player, source, add) => {
                    var reason = Trading.TradePriceReasons.PoorNegotiator;
                    if (add) player.Properties.SetModifier(ShopPlayerProperties.TradePenaltyPercent,reason,5);
                    else player.Properties.RemoveModifier(ShopPlayerProperties.TradePenaltyPercent,reason);
                }));
            var sycophant = Perk("sycophant");
            w.Register(new StandingPerk<int>(sycophant, ShopPlayerProperties.UpperBudgetBonus, 10,
                Option(sycophant,1,Array.Empty<ResourceId>()).WithDescriptionArguments(15,25,10), null,
                b => b.Own(b.Player.Reputation.ForFaction(FactionRanks.Upper).AddGainMultiplier(1.25)),
                run => run.Player.Reputation.ForFaction(FactionRanks.Upper).ChangeRaw(15)));
            var talk = Perk("blabbermouth");
            w.Register(new StandingPerk<int>(talk, ShopPlayerProperties.EvidencePercent,133,Option(talk,-2,Array.Empty<ResourceId>(), mindEditable: true).WithDescriptionArguments(33),null,b => {
                b.Own(b.Player.Reputation.ForFaction(FactionRanks.Market).AddGainMultiplier(.5));
                b.Own(b.Player.Reputation.ForFaction(FactionRanks.Revolution).AddGainMultiplier(.5));
            }));
            var excludesMaimed = new[] { Perk("maimed") };
            Property(Perk("proficient_scavenger"),1,Scavenging.ScavengingRisk.Attempts,2,excludesMaimed,null,2).MindEditable = true;
            Property(Perk("agoraphobia"),-1,ShopHostProperties.OutingRestNights,2,new[] { Perk("speedy") },null,2).MindEditable = true;
            var careful = Perk("careful_scavenger");
            w.Register(new StandingPerk<int>(careful, Scavenging.ScavengingRisk.Attempts, -2,
                Option(careful, 0, excludesMaimed, mindEditable: true).WithDescriptionArguments(2),
                (player, source, add) =>
                {
                    var risk = player.Get<Scavenging.ScavengingRisk>().RiskMultiplier;
                    if (add) risk.SetModifier(source, 0m);
                    else risk.RemoveModifier(source);
                }));
            var arthritis = Perk("degenerative_osteoarthritis");
            w.Register(new SearchMobilityPerk(arthritis, Option(arthritis, -1, excludesMaimed).WithDescriptionArguments(3, 5, 2)));
            Property(Perk("tinkerer"), 1, UpgradeMaterial.RetentionPercent, 20, Array.Empty<ResourceId>(), null, 20);
            Property(Perk("lucky"),1,ShopPlayerProperties.Luck,15,new[] { Perk("unlucky") },null,15);
            Property(Perk("unlucky"),-1,ShopPlayerProperties.Luck,-15,new[] { Perk("lucky") },null,15);
            Property(Perk("maimed"), -2, ShopPlayerProperties.CanScavenge, false,
                new[] { Perk("proficient_scavenger"), Perk("degenerative_osteoarthritis"), Perk("careful_scavenger") });
            Property(Perk("sawyer_crew"), 1, ShopPlayerProperties.JanitorialMembership, true, Array.Empty<ResourceId>(),
                run => Perks.SpecialistRules.GrantSawyerCrewExchangeIfEligible(run.Shop));
            Property(Perk("known_snitch"), -2, ShopPlayerProperties.PostedFugitivesVisit, false, Array.Empty<ResourceId>(), run =>
            {
                run.Player.Reputation.ForFaction(ResourceId.Parse("ps::faction/revolution")).ChangeRaw(-10);
                run.Player.Reputation.ForFaction(ResourceId.Parse("ps::faction/black_market")).ChangeRaw(-10);
            }, -10);
            void Dependence(string id, PlayerPropertyKey<bool> required, PlayerPropertyKey<int> days, string item, string report, PlayerPropertyKey<int> relief = null)
            {
                var perk = Perk(id);
                w.Register(new DependencePerk(perk, Option(perk,-1,Array.Empty<ResourceId>(), mindEditable: true).WithDescriptionArguments(8),required,days,item,new ResourceId("ps","night_report",report),relief));
            }
            Dependence("alcohol_addiction", ShopPlayerProperties.AlcoholDependence, ShopPlayerProperties.DaysSinceAlcoholUse, "nudka", "alcohol");
            Dependence("nicotine_addiction", ShopPlayerProperties.NicotineDependence, ShopPlayerProperties.DaysSinceNicotineUse, "packet_red_cigarette", "nicotine");
            Dependence("narcotic_addiction", ShopPlayerProperties.NarcoticDependence, ShopPlayerProperties.DaysSinceNarcoticUse, "pink_injector", "narcotic", ShopPlayerProperties.DaysSinceNarcoticRelief);
            Property(Perk("sentinel"), -3, ShopPlayerProperties.Sentinel, true, Array.Empty<ResourceId>(), run =>
            {
                run.Shop.AddStartingItem(StockItem.Item("large_purple_injector"));
                run.Shop.AddStartingItem(Story.Content.ShopStoryContent.Paper, prepare: page => Story.Content.MentorPages.Print(page, "scd"));
            });
            var gambling = Perk("gambling_addiction");
            w.Register(new TreatablePerk(gambling, WeeklyLotteryContent.EarlyAccess, Option(gambling, -1, Array.Empty<ResourceId>(), mindEditable: true), run =>
            {
                run.Shop.AddStartingItem(WeeklyLotteryContent.Coin);
                run.Player.Properties.Set(WeeklyLotteryContent.CoinGranted,true);
            }));
            var tapehead = Perk("tapehead");
            var tapeGrant = new object();
            w.Register(new Perks.PerkDefinition(tapehead, null, null, Option(tapehead, 1, Array.Empty<ResourceId>()),
                beforeStartingItems: run =>
                {
                    run.Player.Properties.SetModifier(StandardStartingTapes, tapeGrant, false);
                    for (int i = 1; i <= 7; i++) run.Shop.AddStartingItem(StockItem.Item("cassette" + i), ShopArea.CassetteStorage, Shabby);
                }, afterStartingItems: run => run.Player.Properties.RemoveModifier(StandardStartingTapes, tapeGrant)));
            Property(ResourceId.Parse("ps::perk/short_sleeper"), 1, ShopPlayerProperties.WaiveOutingPenalty, true, Array.Empty<ResourceId>()).MindEditable = true;
            var specialist = Perks.SpecialistRules.PerkId;
            var specialistOption = new Perks.StartingPerkOption(0, extraSlots: Perks.SpecialistRules.ExtraPerkSlots,
                title: w.Texts.ForSource(ResourceId.VanillaSource).Bind(specialist, "title", "Specialist"),
                description: w.Texts.ForSource(ResourceId.VanillaSource).Bind(specialist, "description"),
                incompatible: new[] { Perk("working_pipes") })
            {
                Disposition = Perks.PerkDisposition.Neutral
            }.WithDescriptionArguments(
                Perks.SpecialistRules.ExtraPerkSlots,
                Perks.SpecialistRules.FirstUnlockPricePercent,
                Perks.SpecialistRules.FirstUnlockPricePercent + Perks.SpecialistRules.FirstUnlockPriceStepPercent,
                Perks.SpecialistRules.FirstUnlockPricePercent + Perks.SpecialistRules.FirstUnlockPriceStepPercent * 2,
                Perks.SpecialistRules.AppraisalJoinSurchargePercent);
            w.Register(new PropertyPerk<bool>(specialist, ShopPlayerProperties.Specialist, true, specialistOption,
                run =>
                {
                    run.Shop.AddStartingItem(OutOfStockSign.ItemId, prepare: Shabby);
                    Perks.SpecialistRules.GrantSawyerCrewExchangeIfEligible(run.Shop);
                }));
            var vanillaTexts = w.Texts.ForSource(ResourceId.VanillaSource);
            var secretStash = Perk("secret_stash");
            w.Register(new Perks.PerkDefinition(secretStash, null, null,
                new Perks.StartingPerkOption(1,
                    title: vanillaTexts.Bind(secretStash, "title", "Secret Stash"),
                    description: vanillaTexts.Bind(secretStash, "description", "Start with a Mini Smuggler's Bay.")),
                afterStartingItems: run => run.Shop.AddStartingItem(StockItem.Item("smuggler_bay_mini"), prepare: Shabby)));
            var supplierConnection = Perk("supplier_connection");
            w.Register(new PropertyPerk<int>(supplierConnection, ShopPlayerProperties.SupplierDeliveryDaysOffset, -1,
                new Perks.StartingPerkOption(2,
                    title: vanillaTexts.Bind(supplierConnection, "title", "Supplier Connection"),
                    description: vanillaTexts.Bind(supplierConnection, "description", "Start with every supplier from Joe Wild already unlocked, without free samples. Orders arrive 1 day sooner. A next day order only arrives the same day if it is placed before you open the Shutter Door.")),
                run => SupplierContacts.IntroduceAllWithoutSamples(run.Shop)));
            var nightEating = Perk("night_eating");
            w.Register(new PropertyPerk<bool>(nightEating, Perks.NightEatingState.ActiveProperty, true,
                new Perks.StartingPerkOption(-1,
                    title: vanillaTexts.Bind(nightEating, "title", "Indiscriminate Night Eating Disorder"),
                    description: vanillaTexts.Bind(nightEating, "description", "Occasionally, you will eat a random item that has a calorie value during the night. Taking a ZeroChew Tab helps curb your appetite."))
                { MindEditable = true },
                null));
        });
        plan.OnRegister(BuiltInFlows.Difficulties, w =>
        {
            void Mode(string key, string name, string subtitle, int markup, float rent, double gain, double loss,
                int price, int step, int cap, decimal upgrade, int power, int insurance, int startPower, int startCleaning, int startInsurance, bool grace, int appraisalFee, decimal appraisalGain, decimal appraisalLoss, int inventor, int retired, int firstPurchaseDiscount, int permitFee, int augKill, int augEscape, decimal downShare, int weeks, int interest, int merchantDiscount, int introFavor, decimal tradeFavorRate, decimal serviceRefund)
            {
                bool assisted = key is "cozy" or "normal";
                int order = key switch { "cozy" => 100, "normal" => 200, "hard" => 300, "challenge" => 400, _ => 0 };
                var id = new ResourceId("ps","difficulty",key);
                w.Register(new DifficultyDefinition(id, b => b.Own(b.Run.Player.Reputation.BindDifficultyMultipliers(
                    b.Run.Difficulty.ReputationGainMultiplier, b.Run.Difficulty.ReputationLossMultiplier)),
                    Label(w,id,"title","difficulty_"+key+"_title",name), Label(w,id,"description","difficulty_"+key+"_subtitle",subtitle),
                    run => {
                        run.Shop.Get<ShopTenancy>().StartLease(new ShopLease(run.Difficulty.StartingRent,7,run.Difficulty.RentIncreaseMultiplier));
                        if (run.Difficulty.LandlordGraceOwnedAtStart) run.Shop.Get<NetworkAccount>().GrantNetworkAccess(Story.Content.LandlordVisit.Grace);
                    },markup) { Order=order, RentIncreaseMultiplier=rent, LandlordGraceOwnedAtStart=grace,
                    ReputationGainMultiplier=gain, ReputationLossMultiplier=loss,
                    ImpostorTell=assisted, AugWarning=assisted, AugGameOverAtFullPresence=!assisted,
                    WildBailout=assisted, WildReminders=assisted, DisplayCaseTip=assisted, EventEndCountdown=assisted,
                    MortgageDownShare=downShare, MortgageWeeks=weeks, MortgageInterest=interest, PropertyBasePrice=price, PropertyDailyStep=step, PropertyIncreaseCap=cap, UpgradePriceMultiplier=upgrade,
                    PowerMultiplier=power, InitialPowerBonus=startPower, InitialJanitorialBonus=startCleaning, InitialInsuranceBonus=startInsurance, InsuranceMultiplier=insurance, AppraisalFeeMultiplier=appraisalFee, MerchantPurchaseDiscount=merchantDiscount, NetworkIntroFavor=introFavor, TradeFavorRate=tradeFavorRate, ServiceFavorRefund=serviceRefund,
                    AppraisalProgressGain=appraisalGain, AppraisalProgressLoss=appraisalLoss, InventorMarkup=inventor, RetiredSupplierMarkup=retired,
                    SupplierMarkupMultiplier=key switch { "hard" => 2m, "challenge" => 3m, _ => 1m },
                    ScalperMarkupBase=key switch { "cozy" => 0, "hard" or "challenge" => 25, _ => 15 },
                    ScalperMarkupPerDay=key switch { "cozy" => 0.5f, "hard" => 2f, "challenge" => 3f, _ => 1f },
                    LouDemandValue = key switch { "cozy" => 500, "hard" => 1000, "challenge" => 1500, _ => 750 },
                    BusinessPermitFee=permitFee, AugKillPresenceDrop=augKill, AugEscapePresenceRise=augEscape, FirstPurchaseDiscountPercent=firstPurchaseDiscount });
            }
            Mode("cozy","Price Gouge","Cozy Mode",20,1.025f,1.5,.5,12000,25,3000,1,1,1,0,0,0,true,1,1.25m,.5m,0,0,75,500,25,10,.2m,8,25,10,300,.10m,.75m);
            Mode("normal","Mark Up","Normal Mode",15,1.05f,1,1,12000,50,5000,1,1,1,0,0,0,true,1,1,1,15,15,75,1500,25,10,.15m,12,50,15,200,.05m,.5m);
            Mode("hard","Thin Margins","Hard Mode",0,1.1f,.75,1.25,24000,50,10000,1.5m,2,2,3,3,4,false,2,1,1.5m,50,30,35,2000,10,15,.125m,16,75,20,100,0m,.25m);
            Mode("challenge","Red Ink","Challenge Mode",0,1.1f,.5,2,36000,100,20000,2,2,3,3,3,5,false,3,.75m,2,100,45,10,3000,8,16,.2m,16,100,25,0,0m,.15m);
        });
        plan.OnRegister(BuiltInFlows.StartingScenarios, w =>
        {
            var factory = w.Registration.ItemFactory;
            w.OnStartingRun(run =>
            {
                if (run.SkipIntro)
                {
                    var flags = run.Player.Get<StoryFlags>();
                    flags.Set("tutorial.afterhoursIntroduced", true);
                    flags.Set("tutorial.displayCaseIntroduced", true);
                    flags.Set("tutorial.stolenIntroduced", true);
                    flags.Set(Story.Content.ShopStoryContent.JacksonIntroduced, true);
                    flags.Set("tutorial.contrabandIntroduced", true);
                    flags.Set("tutorial.visualInspectionIntroduced", Perks.SpecialistRules.CanInspectVisually(run.Shop));
                    flags.Set(InspectionSupplies.InjectorsIntroduced, true);
                    if (run.Player.Properties.Get(ShopPlayerProperties.CommissaryAccess))
                        flags.Set(Story.Content.ShopStoryContent.StampsIntroduced, true);
                }
                GrantStandardOpeningKit(run, factory, run.Scenario.IncludeStandardDossier, run.Scenario.IncludeStandardSupplies);
            });
            Scenario("apprentice", "generalist", "Apprentice", "Start with a storage bay, food and household goods.", Apprentice);
            Scenario("rancher", "rancher", "Rancher", "Raise livestock.", run => FarmConnections.StartRanch(run,factory));
            Scenario("aquafarmer", "aquafarmer", "Aquafarmer", "Breed fish in recirculating aquaculture systems.", run => FarmConnections.StartAquaculture(run,factory));
            Scenario("water_merchant", "water_merchant", "Water Merchant", "Test, purify and bottle water for sale.", run => WaterMerchant(run, factory));
            Scenario("hydroponic_farmer", "hydroponic_farmer", "Hydroponic Farmer", "Grow crops in two equipped hydroponic systems.",
                run => FarmConnections.StartHydroponics(run, factory));
            Scenario("rock_bottom", "rock_bottom", "Rock Bottom", "Start without cash or supplies.", run => run.Player.SetCredits(0), true);
            Scenario("fence", "fence", "Fence", "Start with black-market stock and connections.", run =>
            {
                run.Shop.GetLease().AdjustWeeklyRent(50);
                run.Player.AddCredits(-150);
                run.Player.Reputation.ForFaction(FactionRanks.Market).ChangeRaw(30);
                run.Player.Reputation.ForFaction(FactionRanks.Security).ChangeRaw(-30);
                run.Shop.AddStartingItem(StockItem.Item("smuggler_bay"), prepare: Shabby);
                run.Shop.AddStartingItem(StockItem.Item("heavy_handmade_pistol"), prepare: it => it.Get<IEquipmentGrade>().Grade = EquipmentGrade.Fair);
                foreach (var id in new[] { "dream_dust", "dream_dust", "heavy_pistol_ammo", "heavy_pistol_ammo", "med_keycard", "eng_keycard", "sec_keycard" })
                    run.Shop.AddStartingItem(StockItem.Item(id));
                for (int i = 0; i < 2; i++) run.Shop.AddStartingItem(StockItem.Item("black_lamp"), prepare: Shabby);
                run.Shop.Get<UndergroundExchange>().Unlocked = true;
            }, true);
            Scenario("chemist", "chemist", "Chemist", "Start with chemistry equipment and cartel protection.", run =>
            {
                run.Player.Properties.Set(ShopPlayerProperties.CartelAccess, true);
                run.Player.Reputation.ForFaction(FactionRanks.Security).ChangeRaw(-15);
                run.Player.AddCredits(-300);
                FarmConnections.ChemistryStock(factory,(id, prepare) => run.Shop.AddStartingItem(StockItem.Item(id), prepare: prepare), true);
                run.Shop.Get<NetworkAccount>().GrantNetworkAccess(FarmConnections.Chemist);
            }, true);
            Scenario("gunsmith", "gunsmith", "Gunsmith", "Start with an equipped printer and workshop stock.", run =>
            {
                run.Shop.Get<NetworkAccount>().GrantNetworkAccess(FirearmLicensing.Gunsmith);
                run.Shop.Get<FirearmLicensing>().GrantStartingPermit();
                run.Player.AddCredits(-450);
                run.Shop.GetLease().AdjustWeeklyRent(50);
                run.Player.Reputation.ForFaction(FactionRanks.Security).ChangeRaw(25);
                run.Shop.AddStartingItem(StockItem.Item("printer"), prepare: it =>
                {
                    Shabby(it);
                    MachineInstructions.Install(factory,it);
                    var trays = it.Get<IWorkstationAccess>();
                    StockItem.Fill(factory, trays, "energy_credit", 1);
                    StockItem.Fill(factory, trays, "printer_chip_pistol", 1);
                    StockItem.Fill(factory, trays, "system_module_eco", 1, m => m.Get<IModuleFastening>().Stuck = true);
                    StockItem.Fill(factory, trays, "system_module_corrupt", 1, m =>
                    {
                        m.Get<IConfigurableModuleStats>().SetBaseStats(new ModuleStats(15, -15, 0));
                        m.Get<IModuleFastening>().Stuck = true;
                    });
                });
                run.Shop.AddStartingItem(StockItem.Item("storage_bay_gun"), prepare: Shabby);
                foreach (var (id, n) in new[] { ("sign_firearm",1), ("printer_plastic",4), ("small_pistol_ammo_nl",6), ("small_pistol_ammo",5),
                    ("silencer",1), ("rds",1), ("mag_22",2), ("mag_22_high",1), ("laser_toy",1), ("silencer_makeshift",1), ("laser",1),
                    ("internal_springs_improved",1), ("screwdriver",1), ("gun_part",1) })
                    for (int i = 0; i < n; i++) run.Shop.AddStartingItem(StockItem.Item(id));
                foreach (var (id, grade) in new[] { ("handmade_pistol",EquipmentGrade.Poor), ("handmade_pistol",EquipmentGrade.Good),
                    ("printed_gun",EquipmentGrade.Poor), ("printed_gun",EquipmentGrade.New) })
                    run.Shop.AddStartingItem(StockItem.Item(id), prepare: it => it.Get<IEquipmentGrade>().Grade = grade);
            }, true);
            void Scenario(string key, string textKey, string title, string description, Action<GameRun> start, bool skipIntro = false)
            {
                var id = new ResourceId("ps", "scenario", key);
                w.Register(new StartingScenarioDefinition(id, Label(w, id, "title", textKey, title),
                    Label(w, id, "description", textKey + "_body", description), forceSkipIntro: skipIntro, confirmOnFirstRun: key != "apprentice", initializeNew: start)
                {
                    IncludeStandardSupplies = key != "rock_bottom"
                });
            }
        });
    }

    /// <summary>Grants the standard base-game opening dossier documents, starter tools/guides, and cassettes for a new run.</summary>
    public static void GrantStandardOpeningKit(GameRun run, IItemFactory factory, bool includeDossier = true, bool includeSupplies = true)
    {
        if (run == null) throw new ArgumentNullException(nameof(run));
        if (factory == null) throw new ArgumentNullException(nameof(factory));
        if (includeDossier)
            run.Shop.AddStartingItem(StockItem.Item("mentor_contract"), ShopArea.Dossier);
        if (run.SkipIntro)
        {
            void Dossier(string id) => run.Shop.AddStartingItem(StockItem.Item(id), ShopArea.Dossier);
            if (includeDossier)
            {
                Dossier("joe_card");
                Dossier("intel_sec");
                if (run.Player.Properties.Get(ShopPlayerProperties.PostedFugitivesVisit)) Dossier("wanted_paper");
            }
            if (includeSupplies)
            {
                foreach (string id in new[] { "magnifier", "labeler", "topical_bandage_item" })
                    run.Shop.AddStartingItem(StockItem.Item(id));
                run.Shop.AddStartingItem(StockItem.Item("fanny_pack"));
                Dossier("cigarette_guide");
                Dossier("cigarette_color");
            }
            if (includeSupplies && !run.Player.Properties.Get(ShopPlayerProperties.Sentinel))
                run.Shop.AddStartingItem(StockItem.Item("injector_guide"), ShopArea.Dossier);
            if (includeSupplies && run.Player.Properties.Get(ShopPlayerProperties.CommissaryAccess))
            {
                Dossier("stamp_guide");
                Dossier("logo_checker");
            }
            if (includeDossier)
                run.Shop.AddStartingItem(StockItem.Item("tutorial_book"), ShopArea.Dossier, book =>
                {
                    var storage = book.Get<IItemStorageAccess>();
                    bool banned = !run.Player.Properties.Get(ShopPlayerProperties.CommissaryAccess);
                    foreach (string topic in Story.Content.MentorPages.HandbookTopics)
                    {
                        if (banned && topic is "commissary" or "stamp") continue;
                        StockItem.Fill(factory, storage, "tutorial_page", 1, page => Story.Content.MentorPages.Print(page, topic));
                    }
                });
        }
        if (includeSupplies && run.Player.Properties.Get(StandardStartingTapes))
            foreach (var tape in new[] { "cassette3d", "cassette4d", "cassette5d", "cassette6d" })
                run.Shop.AddStartingItem(StockItem.Item(tape), ShopArea.CassetteStorage);
    }

    private static void Apprentice(GameRun run)
    {
        run.Player.AddCredits(-50);
        run.Shop.AddStartingItem(StockItem.Item("storage_bay"), prepare: Shabby);
        foreach (var id in new[] { "processed_meat", "processed_meat", "processed_juice", "toothpaste", "toothpaste", "toilet_paper", "toilet_paper" })
            run.Shop.AddStartingItem(StockItem.Item(id));
        if (!run.SkipIntro) return;
        run.Shop.AddStartingItem(StockItem.Item("sign_food"));
        run.Shop.AddStartingItem(StockItem.Item("sign_household"));
    }

    private static void WaterMerchant(GameRun run, IItemFactory factory)
    {
        void Give(string id, Action<IGameItem> prepare = null) => run.Shop.AddStartingItem(StockItem.Item(id), prepare: prepare);
        Give("water_guide");
        Give("water_test_container", box => StockItem.Fill(factory, box.Get<IItemStorageAccess>(), "water_test_strip", 10));
        Give("water_tablet_container", box => StockItem.Fill(factory, box.Get<IItemStorageAccess>(), "water_tablet", 9));
        Give("large_bottled_water", item => FillWater(item, false));
        Give("water_jug", item => FillWater(item, true));
        foreach (var id in new[] { "large_bottled_water", "bottled_water", "small_bottled_water", "water_pitcher", "water_filter" }) Give(id);
        if (run.SkipIntro) Give("sign_water");
        Give("portable_water_purifier", item => { Shabby(item); item.Get<IPortablePurifier>().SetRemaining(75); });
        Give("bottle_printer", item =>
        {
            Shabby(item);
            StockItem.Fill(factory, item.Get<IWorkstationAccess>(), "energy_credit", 1, cell =>
            {
                if (!cell.Get<IItemPower>().TrySupply(75)) throw new InvalidOperationException("Cannot prepare the starting energy credit.");
            });
        });
        run.Player.AddCredits(-200);
        run.Shop.Get<NetworkAccount>().GrantNetworkAccess(FarmConnections.Water);
    }

    private static void Shabby(IGameItem item) => item.Get<IItemCondition>().SetShabby(true);
    private static void FillWater(IGameItem item, bool rust) => WaterStock.Fill(item, rust ? 4 : 3, startingRust: rust);
}
