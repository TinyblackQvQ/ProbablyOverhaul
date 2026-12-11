using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Trading;
using static ProbablyOverhaul.Shop.EquipmentOrderContent;
using static ProbablyOverhaul.Shop.EquipmentOrderDefinition;

namespace ProbablyOverhaul.Shop;

public interface IEquipmentOrder : ICounterCommission, IServiceSaleMaterials
{
    bool IsItemReward => false;
    bool IsRewardPickOpen => false;
    long RewardAllowance => 0;
    bool IsFactionOrder => false;
    ResourceId? FactionId => null;
    bool IsFactionDealAccepted => false;
    IReadOnlyList<ResourceId> FollowUpModCalibers => Array.Empty<ResourceId>();
    long? Bid(IGameItem item);
    long? Payment(IGameItem item);
    long? CreditReward(IGameItem item) => Payment(item);
    long GetItemRewardAllowance(IGameItem item) => 0;
    int GetFactionReputationReward(IGameItem item) => 0;
    void SetFactionDeal(bool accepted) { }
    bool TryTakeRewardItems(IReadOnlyList<IGameItem> items) => false;
    void Delivered(IGameItem item);
    void Cancel();
}

// The host and presentation ask for specialized contracts. Resolve the current order on every action.
internal sealed class EquipmentOrderCounter : ICounterCommission, IServiceSaleMaterials, ICounterDismissal, ITradeConversation, IConversation
{
    private readonly ShopVisit visit;
    internal EquipmentOrderCounter(ShopVisit visit) => this.visit = visit;
    private IEquipmentOrder Active => visit.Get<IEquipmentOrder>();
    private IConversation Greeting => Active as IConversation;
    public string FirstLine => Greeting?.FirstLine;
    public string Cursor { get => Greeting?.Cursor; set { if (Greeting is { } model) model.Cursor = value; } }
    public bool Finished { get => Greeting?.Finished ?? true; set { if (Greeting is { } model) model.Finished = value; } }
    public bool AllowsDismiss => Greeting?.AllowsDismiss ?? true;
    public DialogueLine Build(string key) => Greeting?.Build(key) ?? new DialogueLine(null, null);
    public bool Pending => Active.Pending;
    public IGameItem Candidate => Active.Candidate;
    public string SubmitLabel => Active.SubmitLabel;
    public string PaymentLabel => Active.PaymentLabel;
    public long BasePayment => Active.BasePayment;
    public long? Quote(IGameItem item) => Active.Quote(item);
    public void Describe(IGameItem candidate, Action<string,string> addRow, Func<long,string> credits) =>
        Active.Describe(candidate, addRow, credits);
    public bool TrySubmit(IGameItem item, long expectedPrice) => Active.TrySubmit(item, expectedPrice);
    public bool AllowsWork(IGameItem item, IGameItem supply) => Active.AllowsWork(item, supply);
    public Action PrepareWork(IGameItem item, IGameItem supply) => Active.PrepareWork(item, supply);
    public bool VisitServiceParts(IGameItem delivered, Action<IGameItem,long> accept) => Active.VisitServiceParts(delivered, accept);
    public bool Intercept(ShopSession shop, ShopVisit visitor) => Active is ICounterDismissal dismissal && dismissal.Intercept(shop, visitor);
    public void Accepted(ShopSession shop, TradeDirection direction) => (Active as ITradeConversation)?.Accepted(shop, direction);
    public void Resume(ShopSession shop) => (Active as ITradeConversation)?.Resume(shop);
}

public class EquipmentCommission : IEquipmentOrder, ICounterDismissal, ITradeConversation, IConversation
{
    public const string StateSlotKey = "probablystolen::component/equipment_order";
    private const int NonServiceRerollAttempts = 30;
    private static readonly ResourceId Launcher = new("ps", "cartridge_family", "launcher");
    private static readonly ResourceId Shotgun = StockItem.Item("shotgun");
    private static readonly ResourceId weapon = StockItem.Category("weapon"), firearm = StockItem.Category("firearm");
    private static readonly ResourceId ammo = StockItem.Category("ammunition"), melee = StockItem.Category("melee_weapon"),
        munition = StockItem.Category("munition"), junk = StockItem.Category("junk"), tool = StockItem.Category("tool"),
        household = StockItem.Category("household_good");

    private readonly ShopSession shop;
    private readonly ShopVisit visit;
    private readonly OrderText text;
    private readonly TextRef name;
    private readonly int tier;
    private readonly TextRef request;
    private readonly ItemDefinition model;
    private readonly bool service, best, itemReward;
    private readonly ResourceId? family, factionId;
    private readonly long basePay;
    private readonly List<Requirement> criteria = new();

    private JObject State { get; }
    public bool Pending => !State.Value<bool>("complete");
    public bool IsItemReward => itemReward;
    public bool IsRewardPickOpen => itemReward && State.Value<bool>("rewardPickOpen");
    public long RewardAllowance => IsRewardPickOpen ? Math.Max(0, State.Value<long>("rewardAllowance")) : 0;
    public bool IsFactionOrder => factionId.HasValue;
    public ResourceId? FactionId => factionId;
    public bool IsFactionDealAccepted => factionId.HasValue && State.Value<bool>("factionDeal");
    public string SubmitLabel => text.Accept.Value;
    public string PaymentLabel => text.Fee.Value;
    public long BasePayment => itemReward ? GunOrderItemReward.ToItemReward(Reward(basePay)) : ApplyDeal(Reward(basePay));
    public IReadOnlyList<ResourceId> FollowUpModCalibers
    {
        get
        {
            if (State["modAmmo"] is not JArray arr || arr.Count == 0) return Array.Empty<ResourceId>();
            var list = new ResourceId[arr.Count];
            for (int i = 0; i < arr.Count; i++) list[i] = ResourceId.Parse((string)arr[i]);
            return list;
        }
    }

    internal EquipmentCommission(ShopSession shop, ShopVisit visit, int tier, EquipmentOrderDefinition[] specs, IReadOnlyDictionary<ResourceId, EquipmentOrderDefinition> legacyOrders, ItemDefinition[] fallbackModels, TextRef speaker, OrderText text)
    {
        this.shop = shop; this.visit = visit; this.tier = tier; this.text = text;
        var (tierGuns, servicePool) = ResolveTierGuns(shop, tier, fallbackModels);
        if (visit.Data[StateSlotKey] == null)
        {
            var random = GameplayRandom.Current;
            var state = RollOrderCore(shop, tier, specs, tierGuns, servicePool, text, random, allowService: true);
            if (!visit.Data.Value<bool>("noOrderVariant"))
            {
                var rolledFaction = GunOrderItemReward.RollOrderFaction(shop);
                if (rolledFaction.HasValue)
                {
                    state["faction"] = rolledFaction.Value.FullId;
                }
                else if (random.Next(100) < GunOrderItemReward.ItemRewardChance)
                {
                    if (state["model"] != null)
                        state = RollOrderWithoutService(shop, tier, specs, tierGuns, servicePool, text, random);
                    state["itemReward"] = true;
                }
            }
            visit.Data[StateSlotKey] = state;
        }
        State = (JObject)visit.Data[StateSlotKey];
        if (State.Value<string>("faction") is { Length: > 0 } rawFaction)
        {
            factionId = ResourceId.Parse(rawFaction);
            if (State.Value<bool>("itemReward")) State["itemReward"] = false;
            name = speaker;
            ApplyFactionIdentity(shop, visit, factionId.Value);
        }
        else
        {
            name = speaker;
        }
        itemReward = !factionId.HasValue && State.Value<bool>("itemReward");
        if (State.Value<string>("spec") is { } specId)
        {
            var id = ResourceId.Parse(specId);
            if (State["terms"] is not JObject terms)
            {
                if (!legacyOrders.TryGetValue(id, out var original)) throw new ArgumentException("Unknown legacy equipment order " + id);
                terms = CaptureTerms(original);
                State["terms"] = terms;
            }
            var key = (string)terms["request"];
            var split = key.LastIndexOf(':');
            var requestId = ResourceId.Parse(key.Substring(0, split));
            request = shop.Texts.ForSource(requestId.Source).Bind(requestId, key.Substring(split + 1), (string)terms["fallback"]);
            if (terms.Value<string>("cartridge") is { } cartridge) family = ResourceId.Parse(cartridge);
            foreach (JArray row in (JArray)terms["criteria"])
                criteria.Add(new Requirement((Metric)(int)row[0], (int)row[1], (int)row[2]));
            basePay = (long)terms["pay"];
        }
        if (State.Value<string>("model") is { } modelId)
        {
            var id = ResourceId.Parse(modelId);
            var items = shop.Catalog.Results.Get(BuiltInFlows.Items);
            if (!items.TryGet(id, out model))
                model = Array.Find(fallbackModels, m => m.Id.Equals(id)) ?? throw new ArgumentException("Unknown commission model " + id);
            service = true;
            if (State["criteria"] is JArray rows)
                foreach (JArray row in rows) criteria.Add(new Requirement((Metric)(int)row[0], (int)row[1], (int)row[2]));
        }
        best = State.Value<bool>("best");
        if (best) family = tier == 1 ? Light : Heavy;
        else
        {
            if (service) basePay = tier == 1 ? 30 : tier == 2 ? 60 : 100;
            basePay += State.Value<int>("extraPay");
        }
    }

    private static (List<ItemDefinition> TierGuns, List<(ItemDefinition Def, int Weight)> ServicePool) ResolveTierGuns(
        ShopSession shop, int tier, ItemDefinition[] fallbackModels)
    {
        var tierGuns = new List<ItemDefinition>();
        var servicePool = new List<(ItemDefinition Def, int Weight)>();
        var items = shop.Catalog.Results.Get(BuiltInFlows.Items);
        var registered = shop.Catalog.Results.Get(BuiltInFlows.GunOrderRegisteredGuns);
        foreach (var entry in registered)
        {
            if (entry.Tier != tier || !items.TryGet(entry.GunItemId, out var def)) continue;
            tierGuns.Add(def);
            if (entry.ServiceWeight > 0) servicePool.Add((def, entry.ServiceWeight));
        }
        if (tierGuns.Count == 0 && fallbackModels != null) tierGuns.AddRange(fallbackModels);
        if (servicePool.Count == 0 && fallbackModels != null && fallbackModels.Length >= 2)
        {
            servicePool.Add((fallbackModels[0], tier == 1 ? 70 : 60));
            servicePool.Add((fallbackModels[1], tier == 1 ? 30 : 40));
        }
        return (tierGuns, servicePool);
    }
    private static JObject CaptureTerms(EquipmentOrderDefinition definition)
    {
        var criteria = new JArray();
        foreach (var rule in definition.Rules) criteria.Add(new JArray((int)rule.Metric, rule.Threshold, rule.Bonus));
        return new JObject { ["request"] = definition.Request.FullKey, ["fallback"] = definition.Request.Value,
            ["pay"] = definition.Reward, ["cartridge"] = definition.Cartridge?.FullId, ["criteria"] = criteria };
    }


    private static JObject RollOrderCore(ShopSession shop, int tier, EquipmentOrderDefinition[] specs, List<ItemDefinition> tierGuns,
        List<(ItemDefinition Def, int Weight)> servicePool, OrderText text, Random random, bool allowService)
    {
        bool hasTierGun = false;
        for (int i = 0; i < tierGuns.Count; i++)
            if (shop.Player.HeldItems.Count(tierGuns[i]) > 0) { hasTierGun = true; break; }
        bool favorService = allowService && servicePool.Count > 0 && !hasTierGun && random.Next(100) < 50;
        int range = allowService && servicePool.Count > 0 ? specs.Length + 2 : specs.Length + 1;
        int pick = favorService ? specs.Length + 1 : random.Next(range);
        var state = new JObject { ["greeting"] = random.Next(text.Greetings.Length), ["extraPay"] = random.Next(11) };
        if (pick < specs.Length)
        {
            state["spec"] = specs[pick].Id.FullId;
            state["terms"] = CaptureTerms(specs[pick]);
        }
        else if (pick == specs.Length) state["best"] = true;
        else
        {
            var chosen = PickWeightedServiceGun(servicePool, random);
            int grade = random.Next(100);
            state["model"] = chosen.Id.FullId;
            state["grade"] = (int)(grade < 40 ? EquipmentGrade.Poor : grade < 80 ? EquipmentGrade.Fair : EquipmentGrade.Good);
        }
        return state;
    }

    private static JObject RollOrderWithoutService(ShopSession shop, int tier, EquipmentOrderDefinition[] specs, List<ItemDefinition> tierGuns,
        List<(ItemDefinition Def, int Weight)> servicePool, OrderText text, Random random)
    {
        for (int i = 0; i < NonServiceRerollAttempts; i++)
        {
            var candidate = RollOrderCore(shop, tier, specs, tierGuns, servicePool, text, random, allowService: true);
            if (candidate["model"] == null) return candidate;
        }
        string fallbackSuffix = tier <= 1 ? "basic_general" : tier == 2 ? "mid_general" : "high_general";
        if (specs.Length == 0) return RollOrderCore(shop, tier, specs, tierGuns, servicePool, text, random, allowService: false);
        var general = Array.Find(specs, s => string.Equals(s.Id.Id, fallbackSuffix, StringComparison.Ordinal)) ?? specs[0];
        return new JObject { ["greeting"] = random.Next(text.Greetings.Length), ["extraPay"] = random.Next(11), ["spec"] = general.Id.FullId, ["terms"] = CaptureTerms(general) };
    }

    private static ItemDefinition PickWeightedServiceGun(List<(ItemDefinition Def, int Weight)> pool, Random random)
    {
        long total = 0;
        for (int i = 0; i < pool.Count; i++) total += pool[i].Weight;
        long roll = total <= int.MaxValue ? random.Next((int)Math.Max(1L, total)) : (long)(random.NextDouble() * total);
        long acc = 0;
        for (int i = 0; i < pool.Count; i++)
        {
            acc += pool[i].Weight;
            if (roll < acc) return pool[i].Def;
        }
        return pool[pool.Count - 1].Def;
    }

    private sealed class FactionOfficerIdentity : ICustomerIdentity
    {
        public bool IsSecurityOfficer => true;
        public bool IsAug => false;
    }

    internal static void RegisterOrderFactions(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.GunOrderFactions, w =>
        {
            void Add(ResourceId faction, string key, string fallback, Action<ShopVisit> portrait) =>
                w.Register(new GunOrderFactionDefinition(faction, (shop, visit) =>
                {
                    string localized = shop.Text("ClientName", key);
                    visit.DisplayName = !string.IsNullOrEmpty(localized) && !string.Equals(localized, key, StringComparison.Ordinal)
                        ? new DialogueText("ClientName", key)
                        : new DialogueText(faction, "order_speaker", fallback);
                    portrait(visit);
                }));
            Add(FactionRanks.Market, "name_black_market_thug", "Black Market Thug", CustomerPortraits.BlackMarket);
            Add(FactionRanks.Revolution, "name_revolutionary_fighter", "Revolutionary Fighter", CustomerPortraits.Revolution);
            Add(FactionRanks.Security, "name_security_officer", "Security Officer", visit =>
            {
                CustomerPortraits.Security(visit);
                visit.Set<ICustomerIdentity>(new FactionOfficerIdentity());
            });
        });
    }

    private string CurrentSpeakerName() => factionId.HasValue ? visit.DisplayName?.ResolveIn(shop.Texts, shop.Text) ?? name.Value : name.Value;

    private static void ApplyFactionIdentity(ShopSession shop, ShopVisit visit, ResourceId faction)
    {
        if (shop.Catalog.Results.Get(BuiltInFlows.GunOrderFactions).TryGet(faction, out var entry))
            entry.ApplyIdentity.Value(shop, visit);
        var standing = new FactionTradeReputation(faction, 1.0);
        visit.Set<ICustomerFaction>(standing);
        visit.Set<ITradeReputation>(standing);
        visit.Set<ITradeStandingForecast>(standing);
    }

    private string FactionDisplayName(ResourceId faction) =>
        shop.Texts?.ForSource(faction.Source).Bind(faction, "name", faction.Id.Replace('_', ' ')).Value ?? faction.Id;

    public string FirstLine => "hello";
    public string Cursor { get; set; }
    public bool Finished { get; set; }
    public bool AllowsDismiss => true;
    public DialogueLine Build(string line)
    {
        string speakerName = CurrentSpeakerName();
        if (line == "hello")
            return new DialogueLine(speakerName, text.Greetings[State.Value<int>("greeting")], "request");
        if (line == "request")
        {
            string body = service
                ? string.Format(text.Service.Value, shop.Texts.ForSource(model.Id.Source).Bind(model.Id, "name", model.DefaultName).Value)
                : best
                    ? string.Format((itemReward ? text.BestGoods : text.Best).Value, FamilyName(family.Value))
                    : request.Value;
            if (itemReward) return new DialogueLine(speakerName, body, "item_offer");
            if (factionId.HasValue) return new DialogueLine(speakerName, body, "faction_1");
            return new DialogueLine(speakerName, body, null, Issue);
        }
        if (line == "item_offer")
            return new DialogueLine(speakerName, text.ItemRewardOffer.Value, null, Issue);
        if (line == "faction_1")
            return new DialogueLine(speakerName, text.FactionOffer1.Format(GunOrderItemReward.FactionDiscountPercent), "faction_2");
        return new DialogueLine(speakerName, text.FactionOffer2.Format(FactionDisplayName(factionId.Value)), null, Issue);
    }

    private string FamilyName(ResourceId id)
    {
        if (id.Equals(Light)) return text.LightName.Value;
        if (id.Equals(Heavy)) return text.HeavyName.Value;
        if (id.Equals(Launcher))
        {
            string raw = shop.Text("Mechanic", "mech_caliber_25mm");
            return string.IsNullOrEmpty(raw) || string.Equals(raw, "mech_caliber_25mm", StringComparison.Ordinal) ? "25mm" : raw;
        }
        return shop.Texts?.Bind(id, "name").Value ?? id.Id;
    }

    private void Issue()
    {
        if (!ReferenceEquals(visit.Get<IEquipmentOrder>(), this)) return;
        if (service && Pending && State["criteria"] == null)
        {
            var item = shop.ItemFactory.Create(model);
            try
            {
                item.Get<IEquipmentGrade>().Grade = (EquipmentGrade)State.Value<int>("grade");
                if (!shop.PlaceCommissionWorkpiece(item)) throw new InvalidOperationException("Customer property could not be placed.");
                var choices = new List<Metric> { Metric.Firepower, Metric.Style, Metric.Reliability, Metric.Recoil, Metric.Ergonomics, Metric.Accuracy };
                if (model.Id.Equals(Shotgun)) choices.Remove(Metric.Firepower);
                int main = tier == 1 ? 1 : 2, side = tier == 3 ? 3 : 2, step = 6 + tier * 2;
                var ratings = item.Get<IEquipmentRatings>();
                for (int i = 0; i < main + side; i++)
                {
                    int pick = GameplayRandom.Current.Next(choices.Count);
                    var metric = choices[pick]; choices.RemoveAt(pick);
                    int threshold = Requirement.Value(item, ratings, metric) + step - 1;
                    if (i < main)
                    {
                        criteria.Add(new Requirement(metric, threshold));
                        criteria.Add(new Requirement(metric, threshold + step, tier == 1 ? 15 : tier == 2 ? 25 : 40));
                    }
                    else criteria.Add(new Requirement(metric, threshold, tier == 1 ? 12 : tier == 2 ? 20 : 32));
                }
                var rows = new JArray();
                foreach (var rule in criteria) rows.Add(new JArray((int)rule.Metric, rule.Threshold, rule.Bonus));
                State["criteria"] = rows;
            }
            catch { item.Destroy(); throw; }
        }
        if (itemReward && Pending && !State.Value<bool>("rewardStockPlaced"))
        {
            State["rewardStockPlaced"] = true;
            GunOrderItemReward.LayOutStock(shop, tier, best, Reward(basePay));
        }
    }

    private IGameItem Workpiece => service && Pending ? shop.CommissionWorkpiece : null;
    public IGameItem Candidate
    {
        get
        {
            if (!Pending) return null;
            if (service) return Workpiece;
            IGameItem first = null;
            foreach (var placement in shop.Counter.Placed)
                if (!shop.IsCustomerStock(placement.Item) && placement.Item.TryGet<IEquipmentRatings>(out _))
                {
                    first ??= placement.Item;
                    if (Quote(placement.Item).HasValue) return placement.Item;
                }
            return first;
        }
    }

    public void SetFactionDeal(bool accepted)
    {
        if (!factionId.HasValue || !Pending) return;
        State["factionDeal"] = accepted;
    }

    private long ApplyDeal(long amount) => GunOrderItemReward.ApplyFactionDiscount(amount, IsFactionDealAccepted);

    public bool AllowsWork(IGameItem item, IGameItem supply) => item != null && ReferenceEquals(item, Workpiece) &&
        (supply == null || supply.TryGet<IAssemblyPart>(out _) || supply.TryGet<IEquipmentAttachment>(out _));

    public Action PrepareWork(IGameItem item, IGameItem supply)
    {
        if (!shop.Player.HeldItems.Contains(supply)) return null;
        item.TryGet<IEquipmentGrade>(out var equipment);
        item.TryGet<IItemSockets>(out var mounts);
        bool repair = equipment != null && supply.TryGet<IAssemblyPart>(out _);
        bool attachment = mounts != null && supply.TryGet<IEquipmentAttachment>(out _);
        if (!repair && !attachment) return null;
        var grade = equipment?.Grade;
        long value = repair ? MarketPrice(supply) : 0;
        var definition = supply.Definition.Id;
        return () =>
        {
            if (repair && supply.Lifecycle == ItemLifecycle.Destroyed)
            {
                ((JArray)(State["consumed"] ??= new JArray())).Add(definition.FullId);
                if (equipment.Grade > grade) State["repair"] = (long)Math.Min(long.MaxValue, (decimal)State.Value<long>("repair") + value);
            }
            else if (attachment)
            {
                foreach (var socket in mounts.Sockets)
                    if (ReferenceEquals(socket.Installed, supply))
                    {
                        ItemPossession.Transfer(supply, shop.Player.HeldItems);
                        break;
                    }
            }
        };
    }

    private string UiText(string key, string fallback, params object[] args)
    {
        string raw = shop.Text("UI", key);
        string template = string.IsNullOrEmpty(raw) || string.Equals(raw, key, StringComparison.Ordinal) ? fallback : raw;
        return args.Length == 0 ? template : string.Format(template, args);
    }

    public void Describe(IGameItem candidate, Action<string, string> row, Func<long, string> credits)
    {
        if (itemReward)
            row(UiText("ui_nego_gun_item_reward_header", "Paid in goods: {0}% of the reward", GunOrderItemReward.ItemRewardPercent), "");
        if (IsFactionOrder)
            row(UiText("ui_nego_gun_faction_deal", "{0} offer: {1}% off for reputation", FactionDisplayName(factionId.Value), GunOrderItemReward.FactionDiscountPercent), "");
        row(text.Mandatory.Value, "");
        if (family.HasValue) row(text.Caliber.Value, FamilyName(family.Value));
        IEquipmentRatings ratings = null;
        candidate?.TryGet(out ratings);
        bool bonusHeading = false;
        foreach (var rule in criteria)
        {
            if (rule.Bonus > 0 && !bonusHeading) { row(text.Bonus.Value, ""); bonusHeading = true; }
            string stat = text.Stats[(int)rule.Metric].Value;
            string value = ratings == null ? "" : Requirement.Value(candidate, ratings, rule.Metric).ToString() + " ";
            long fullBonus = Reward(rule.Bonus);
            long bonusDisplay = itemReward ? fullBonus : ApplyDeal(fullBonus);
            string repSuffix = IsFactionDealAccepted && rule.Bonus > 0
                ? " " + UiText("ui_nego_gun_rep_share", "+{0} rep", Math.Max(0, (int)Math.Round(fullBonus / 100.0, MidpointRounding.ToEven)))
                : "";
            row(stat + " > " + rule.Threshold, value + (rule.Bonus > 0 ? "(+" + credits(bonusDisplay) + repSuffix + ")" : ""));
        }
        if (best)
        {
            row(text.Bonus.Value, "");
            long? price = candidate != null && CreditReward(candidate).HasValue ? MarketPrice(candidate) : null;
            long? shownPrice = price.HasValue ? (itemReward ? price.Value : ApplyDeal(price.Value)) : null;
            long? shownPremium = price.HasValue ? (itemReward ? (long)decimal.Round(price.Value / 2m) : ApplyDeal((long)decimal.Round(price.Value / 2m))) : null;
            row(text.MarketPrice.Value, shownPrice.HasValue ? "+" + credits(shownPrice.Value) : "");
            row(text.Premium.Format(50), shownPremium.HasValue ? "+" + credits(shownPremium.Value) : "");
        }
        if (service) row(text.Parts.Value, "+" + credits(Parts(candidate)));
        if (IsFactionDealAccepted)
            row(UiText("ui_nego_gun_faction_rep", "Reputation"), UiText("ui_nego_gun_rep_share", "+{0} rep", GetFactionReputationReward(candidate)));
        if (shop.GetMarketPrices() is { } prices)
        {
            bool heading = false;
            void Show(TradePriceLine line)
            {
                if (!heading) { row(text.Market.Value, ""); heading = true; }
                row(line.Label.ResolveIn(shop.Texts, shop.Text), line.Amount.ToString("+0;-0") + "%");
            }
            prices.CategoryPricePercent(weapon, Show);
            prices.CategoryPricePercent(firearm, Show);
        }
    }
    private long OrderMarketPercent => (long)(shop.GetMarketPrices()?.CategoryPricePercent(weapon) ?? 0) + (shop.GetMarketPrices()?.CategoryPricePercent(firearm) ?? 0);
    private long Reward(long basis) => (long)Math.Clamp(decimal.Round(basis * Math.Max(0, 100m + OrderMarketPercent + shop.RetailMarkupPercent) / 100m), 0, long.MaxValue);
    private long MarketPrice(IGameItem item, bool includeContents = true)
    {
        decimal rate = Math.Max(0,100m + (shop.GetMarketPrices()?.PricePercent(item) ?? 0) + shop.RetailMarkupPercent);
        decimal value = decimal.Round(item.UnitValue * rate / 100m);
        if (includeContents && item.TryGet<ITradeContents>(out var contents))
            foreach (var child in contents.ContainedItems) value += MarketPrice(child);
        return (long)Math.Clamp(value, 0, long.MaxValue);
    }

    public bool VisitServiceParts(IGameItem delivered, Action<IGameItem, long> accept)
    {
        if (!service || !Pending) return false;
        if (delivered?.TryGet<IItemSockets>(out var mounts) == true)
            foreach (var socket in mounts.Sockets)
                if (socket.Installed is { } part && shop.Player.HeldItems.Contains(part))
                    accept(part, MarketPrice(part, includeContents: false));
        return true;
    }

    private long Parts(IGameItem item)
    {
        decimal total = State.Value<long>("repair");
        VisitServiceParts(item, (_, value) => total += value);
        return (long)Math.Min(long.MaxValue, total);
    }

    private long FullRewardLines(IGameItem item, IEquipmentRatings ratings)
    {
        if (best)
        {
            long price = MarketPrice(item);
            return (long)Math.Min(long.MaxValue, (decimal)price + decimal.Round(price / 2m));
        }
        decimal full = Reward(basePay);
        foreach (var rule in criteria)
            if (rule.Bonus > 0 && rule.Met(item, ratings))
                full += Reward(rule.Bonus);
        return (long)Math.Min(long.MaxValue, full);
    }

    public long? CreditReward(IGameItem item)
    {
        if (!Pending || item == null || service && !ReferenceEquals(item, Workpiece) || !item.TryGet<IEquipmentRatings>(out var ratings) ||
            family.HasValue && (!item.TryGet<ICartridgeFamily>(out var chamber) || !family.Value.Equals(chamber.Family))) return null;
        if (best)
        {
            long price = MarketPrice(item);
            long premium = (long)decimal.Round(price / 2m);
            return (long)Math.Min(long.MaxValue, (decimal)ApplyDeal(price) + ApplyDeal(premium));
        }
        decimal pay = ApplyDeal(Reward(basePay));
        foreach (var rule in criteria)
            if (rule.Met(item, ratings)) pay += ApplyDeal(Reward(rule.Bonus));
            else if (rule.Bonus == 0) return null;
        return (long)Math.Min(long.MaxValue, pay + (service ? Parts(item) : 0));
    }

    public long? Payment(IGameItem item)
    {
        var credits = CreditReward(item);
        if (!credits.HasValue) return null;
        return itemReward ? 0L : credits.Value;
    }

    public long GetItemRewardAllowance(IGameItem item)
    {
        if (!itemReward) return 0;
        var credits = CreditReward(item);
        return credits.HasValue ? GunOrderItemReward.ToItemReward(credits.Value) : 0;
    }

    public int GetFactionReputationReward(IGameItem item)
    {
        if (!IsFactionDealAccepted) return 0;
        long lines = item != null && item.TryGet<IEquipmentRatings>(out var ratings)
            ? FullRewardLines(item, ratings)
            : (best ? 0 : Reward(basePay));
        return GunOrderItemReward.ComputeFactionReputation(lines, accepted: true);
    }

    public bool TryTakeRewardItems(IReadOnlyList<IGameItem> items)
    {
        if (!IsRewardPickOpen || items == null || items.Count == 0 || shop.CurrentVisit != visit) return false;
        long allowance = RewardAllowance;
        var unique = new List<IGameItem>(items.Count);
        var seen = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        var values = new List<long>(items.Count);
        decimal total = 0;
        for (int i = 0; i < items.Count; i++)
        {
            var entry = items[i];
            if (entry == null || entry.Lifecycle != ItemLifecycle.Alive || !seen.Add(entry)) return false;
            if (!OrderRewardStock.For(visit).Contains(entry) || !shop.IsCustomerStock(entry) || shop.IsPricedCustomerStock(entry) || ReferenceEquals(entry, shop.CommissionWorkpiece)) return false;
            long val = GunOrderItemReward.GetGoodsValue(entry);
            total += val;
            if (total > allowance) return false;
            unique.Add(entry);
            values.Add(val);
        }
        long spent = 0;
        int claimed = 0;
        for (int i = unique.Count - 1; i >= 0; i--)
        {
            if (shop.TryClaimCustomerProperty(unique[i], values[i]))
            {
                OrderRewardStock.For(visit).Release(unique[i]);
                spent += values[i];
                claimed++;
            }
        }
        if (claimed == 0) return false;
        State["rewardAllowance"] = Math.Max(0, allowance - spent);
        return true;
    }

    public long? Bid(IGameItem item)
    {
        if (Pending || IsRewardPickOpen) return null;
        bool allowed = State.Value<bool>("wantsMelee") && item.Categories.Contains(melee) &&
            (tier < 2 || !item.Categories.Contains(junk)) && (tier < 3 || !item.Categories.Contains(tool) && !item.Categories.Contains(household));
        allowed |= State.Value<bool>("wantsMunition") && item.Categories.Contains(munition);
        if (!allowed && item.Categories.Contains(ammo) && item.TryGet<ICartridgeFamily>(out var rounds))
        {
            string familyFull = rounds.Family.FullId;
            allowed = string.Equals(familyFull, State.Value<string>("ammo"), StringComparison.Ordinal);
            if (!allowed && State["modAmmo"] is JArray modList)
            {
                for (int i = 0; i < modList.Count; i++)
                    if (string.Equals(familyFull, (string)modList[i], StringComparison.Ordinal))
                    { allowed = true; break; }
            }
        }
        return allowed ? TradeValue.Of(item) : null;
    }

    public long? Quote(IGameItem item)
    {
        if (!Pending || !shop.CanDiscussTrade || item == null) return null;
        return shop.TryQuoteTrade(item, out var direction, out long pay) && direction == TradeDirection.PlayerSells ? pay : null;
    }

    public bool TrySubmit(IGameItem item, long expectedPrice) =>
        Pending && shop.CurrentVisit == visit && item != null && shop.TryTradeAt(item, TradeDirection.PlayerSells, expectedPrice);

    private JObject RollFollowUp(IGameItem item, IEquipmentRatings ratings)
    {
        int bonus = 0;
        foreach (var rule in criteria) if (rule.Bonus > 0 && rule.Met(item, ratings)) bonus += 5;
        var random = GameplayRandom.Current;
        bool wantsAmmo = random.Next(100) < 50 + bonus && item.TryGet<ICartridgeFamily>(out _);
        bool wantsMelee = random.Next(100) < 40 + bonus;
        bool wantsMunition = tier >= 2 && random.Next(100) < 30 + bonus;
        if (!wantsAmmo && !wantsMelee && !wantsMunition) return null;
        decimal budget = (wantsMelee ? MeleeBudget : 0) + (wantsMunition ? tier == 2 ? 150 : 350 : 0);
        var data = new JObject { ["wantsMelee"] = wantsMelee, ["wantsMunition"] = wantsMunition };
        if (wantsAmmo)
        {
            data["ammo"] = item.Get<ICartridgeFamily>().Family.FullId;
            var modCalibers = GunOrderItemReward.GetModCalibers(shop, item);
            if (modCalibers.Count > 0)
            {
                var arr = new JArray();
                for (int i = 0; i < modCalibers.Count; i++) arr.Add(modCalibers[i].FullId);
                data["modAmmo"] = arr;
            }
            long value = TradeValue.Of(item);
            budget += decimal.Round((shop.GetMarketPrices()?.Value(item,value) ?? value) * .33m);
        }
        data["budget"] = (long)Math.Min(long.MaxValue, budget);
        return data;
    }

    private bool ApplyFollowUp(JObject followUp)
    {
        if (followUp == null) return false;
        if (followUp.Value<string>("ammo") is { } primaryAmmo) State["ammo"] = primaryAmmo;
        if (followUp["modAmmo"] is JArray modAmmo && modAmmo.Count > 0) State["modAmmo"] = modAmmo.DeepClone();
        State["wantsMelee"] = followUp.Value<bool>("wantsMelee");
        State["wantsMunition"] = followUp.Value<bool>("wantsMunition");
        visit.Budget = FactionRanks.Budget(shop, visit, followUp.Value<long>("budget"));
        return State["ammo"] != null || State.Value<bool>("wantsMelee") || State.Value<bool>("wantsMunition");
    }

    public void Delivered(IGameItem item)
    {
        if (!Pending || !item.TryGet<IEquipmentRatings>(out var ratings)) return;
        long allowance = itemReward ? GetItemRewardAllowance(item) : 0;
        int repReward = !itemReward ? GetFactionReputationReward(item) : 0;
        State["complete"] = true;
        if (repReward > 0 && factionId.HasValue && GunOrderItemReward.HasFaction(shop, factionId.Value))
            shop.Player.Reputation.ForFaction(factionId.Value).Change(repReward);
        var followUp = RollFollowUp(item, ratings);
        if (itemReward)
        {
            State["rewardAllowance"] = allowance;
            State["rewardPickOpen"] = true;
            if (followUp != null) State["pendingFollowUp"] = followUp;
            GunOrderItemReward.TopUpBulkForPick(shop, allowance);
            State["reply"] = "reward_pick";
            Resume(shop);
            return;
        }
        if (!ApplyFollowUp(followUp)) return;
        State["reply"] = "requests";
        Resume(shop);
    }

    public void Accepted(ShopSession session, TradeDirection direction) => Resume(session);

    public void Resume(ShopSession session)
    {
        if (session.CurrentVisit != visit || session.Conversation.IsActive || State.Value<string>("reply") is not { } reply) return;
        var lines = new List<string>();
        if (reply == "stay") lines.Add(text.Stay.Format(visit.Budget));
        else if (reply == "reward_pick") lines.Add(text.ItemRewardPick.Format(RewardAllowance));
        else
        {
            if (State.Value<string>("ammo") is { } familyId)
            {
                lines.Add(text.FollowAmmo.Format(FamilyName(ResourceId.Parse(familyId))));
                if (State["modAmmo"] is JArray modList)
                    for (int i = 0; i < modList.Count; i++)
                        lines.Add(text.FollowLauncherAmmo.Format(FamilyName(ResourceId.Parse((string)modList[i]))));
            }
            if (State.Value<bool>("wantsMelee")) lines.Add(text.FollowMelee.Value);
            if (State.Value<bool>("wantsMunition")) lines.Add(text.FollowMunition.Format(text.Munition.Value));
            lines.Add(text.More.Format(visit.Budget));
        }
        session.Conversation.Open(new Conversation("reply", _ => new DialogueLine(CurrentSpeakerName(), string.Join(" ", lines), null,
            () => State.Remove("reply")), true));
    }

    private int MeleeBudget => tier == 1 ? 60 : tier == 2 ? 120 : 250;

    public void Cancel()
    {
        if (itemReward && shop.CurrentVisit == visit)
            OrderRewardStock.For(visit).Withdraw(shop);
        if (Workpiece == null || !shop.TryReleaseCommissionWorkpiece(out var item)) return;
        if (item.TryGet<IItemSockets>(out var mounts))
            foreach (var socket in mounts.Sockets)
                if (shop.Player.HeldItems.Contains(socket.Installed) && socket.TryRemove(out var part)) shop.RestoreItem(part);
        if (State["consumed"] is JArray used)
            foreach (string id in used) shop.RestoreItem(shop.ItemFactory.Create(ResourceId.Parse(id)));
        State.Remove("consumed");
        item.Destroy();
    }

    public bool Intercept(ShopSession session, ShopVisit visitor)
    {
        if (IsRewardPickOpen)
        {
            session.Conversation.Close();
            State["rewardPickOpen"] = false;
            State["rewardAllowance"] = 0L;
            if (session.CurrentVisit == visit) OrderRewardStock.For(visit).Withdraw(session);
            var pending = State["pendingFollowUp"] as JObject;
            State.Remove("pendingFollowUp");
            if (!ApplyFollowUp(pending)) return false;
            State["reply"] = "requests";
            Resume(shop);
            return true;
        }
        if (!Pending) return false;
        if (visit.TryGet<IConversation>(out var greeting)) greeting.Finished = true;
        session.Conversation.Close();
        Cancel();
        State["complete"] = true; State["wantsMelee"] = true; visit.Budget = FactionRanks.Budget(shop, visit, MeleeBudget);
        State["reply"] = "stay";
        Resume(shop);
        return true;
    }
}
