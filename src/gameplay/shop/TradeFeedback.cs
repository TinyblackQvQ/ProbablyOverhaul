using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

/// <summary>Expected effect checked by buyers when evaluating chemical and liquid purchases.</summary>
public enum TradeChemicalIntent
{
    None = 0,
    Hydration = 1,
    Nutrition = 2,
    Narcotic = 3,
    Medical = 4,
    Poison = 5,
    BirthControl = 6,
    Synaprest = 7
}

/// <summary>Per-visit feedback behavior authored during customer assembly.</summary>
public interface ITradeCustomerFeedbackProfile : IComponent
{
    bool IsPersonalUse { get; }
    bool CanReturn { get; }
    bool CanReturnAsBuyer { get; }
    bool AlwaysFeedback { get; }
}

/// <summary>Mutable default implementation of <see cref="ITradeCustomerFeedbackProfile"/>.</summary>
public sealed class TradeCustomerFeedbackProfile : ITradeCustomerFeedbackProfile
{
    public bool IsPersonalUse { get; set; } = true;
    public bool CanReturn { get; set; } = true;
    public bool CanReturnAsBuyer { get; set; } = true;
    public bool AlwaysFeedback { get; set; }
}

/// <summary>Snapshot of the counter buyer captured when a sale settles for next-day follow-up.</summary>
public sealed class TradeBuyerSnapshot
{
    public int Day { get; }
    public ResourceId Customer { get; }
    public string DisplayName { get; set; }
    public string PortraitSprite { get; set; }
    public bool Female { get; set; }
    public ResourceId Faction { get; set; }
    public bool IsTourist { get; set; }
    public bool IsPersonalUse { get; set; } = true;
    public bool CanReturn { get; set; } = true;
    public bool CanReturnAsBuyer { get; set; } = true;
    public bool AlwaysFeedback { get; set; }
    public bool RecordsSaleEvidence { get; set; } = true;
    public long VisitKey { get; }

    public TradeBuyerSnapshot(int day, ResourceId customer, string displayName, string portraitSprite, bool female,
        ResourceId faction, bool isTourist, bool canReturn, bool isPersonalUse = true,
        bool canReturnAsBuyer = true, bool alwaysFeedback = false, bool recordsSaleEvidence = true, long visitKey = 0)
    {
        Day = day;
        Customer = customer;
        DisplayName = displayName ?? "";
        PortraitSprite = portraitSprite ?? "";
        Female = female;
        Faction = faction;
        IsTourist = isTourist;
        IsPersonalUse = isPersonalUse;
        CanReturn = canReturn;
        CanReturnAsBuyer = canReturnAsBuyer;
        AlwaysFeedback = alwaysFeedback;
        RecordsSaleEvidence = recordsSaleEvidence;
        VisitKey = visitKey;
    }

    internal JObject Save()
    {
        var obj = new JObject
        {
            ["day"] = Day,
            ["customer"] = Customer.FullId,
            ["name"] = DisplayName,
            ["portrait"] = PortraitSprite,
            ["female"] = Female,
            ["faction"] = Faction.Source != null ? Faction.FullId : "",
            ["tourist"] = IsTourist,
            ["personal"] = IsPersonalUse,
            ["canReturn"] = CanReturn,
            ["canReturnBuyer"] = CanReturnAsBuyer,
            ["always"] = AlwaysFeedback,
            ["evidence"] = RecordsSaleEvidence
        };
        if (VisitKey > 0) obj["visitKey"] = VisitKey;
        return obj;
    }

    internal static TradeBuyerSnapshot Load(JObject data)
    {
        if (data == null) throw new ArgumentException("Invalid buyer snapshot.", nameof(data));
        var day = data.Value<int>("day");
        if (day < 1) throw new ArgumentException("Buyer snapshot day must be positive.", nameof(data));
        string customerText = data.Value<string>("customer");
        if (string.IsNullOrEmpty(customerText)) throw new ArgumentException("Buyer snapshot customer is required.", nameof(data));
        var customer = ResourceId.Parse(customerText);
        if (customer.Kind != "customer") throw new ArgumentException("Expected a customer ID.", nameof(data));
        string factionText = data.Value<string>("faction");
        var faction = string.IsNullOrEmpty(factionText) ? default : ResourceId.Parse(factionText);
        long visitKey = data.Value<long?>("visitKey") ?? 0;
        if (visitKey < 0) throw new ArgumentException("Buyer snapshot visitKey cannot be negative.", nameof(data));
        return new TradeBuyerSnapshot(
            day, customer,
            data.Value<string>("name"),
            data.Value<string>("portrait"),
            data.Value<bool>("female"),
            faction,
            data.Value<bool>("tourist"),
            data.Value<bool>("canReturn"),
            data.Value<bool?>("personal") ?? true,
            data.Value<bool?>("canReturnBuyer") ?? true,
            data.Value<bool?>("always") ?? false,
            data.Value<bool?>("evidence") ?? true,
            visitKey);
    }
}

/// <summary>Context passed immediately when a customer purchase completes at the counter.</summary>
public readonly struct TradeImmediateSaleContext
{
    public ShopSession Shop { get; }
    public ShopVisit Visit { get; }
    public TradeReceipt Receipt { get; }
    public TradeBuyerSnapshot Buyer { get; }
    public TradeFeedbackPolicyDefinition Policy { get; }
    public TradeFeedbackLedger Ledger { get; }

    internal TradeImmediateSaleContext(ShopSession shop, ShopVisit visit, TradeReceipt receipt, TradeBuyerSnapshot buyer,
        TradeFeedbackPolicyDefinition policy, TradeFeedbackLedger ledger)
    {
        Shop = shop;
        Visit = visit;
        Receipt = receipt;
        Buyer = buyer;
        Policy = policy;
        Ledger = ledger;
    }
}

/// <summary>Context passed on the morning after a sale to inspect what the customer actually consumed or tested.</summary>
public readonly struct TradeFeedbackReviewContext
{
    public ShopSession Shop { get; }
    public CustomerPurchases Batch { get; }
    public ShopSale Sale { get; }
    public TradeBuyerSnapshot Buyer { get; }
    public TradeFeedbackPolicyDefinition Policy { get; }

    internal TradeFeedbackReviewContext(ShopSession shop, CustomerPurchases batch, ShopSale sale,
        TradeBuyerSnapshot buyer, TradeFeedbackPolicyDefinition policy)
    {
        Shop = shop;
        Batch = batch;
        Sale = sale;
        Buyer = buyer;
        Policy = policy;
    }
}

/// <summary>Result of evaluating a sold chemical-intent item on the morning after purchase.</summary>
public sealed class TradeFeedbackAssessment
{
    public bool HasIntent { get; set; }
    public bool HasComplaints => Lines.Count > 0;
    public bool AllowInPersonVisit { get; set; } = true;
    public bool AllowReturningBuyer { get; set; } = true;
    public bool AskingCompensation { get; set; }
    public int ReputationChange { get; set; }
    public int FeedbackLevel { get; set; }
    public int EuphoriaLevel { get; set; }
    public long FraudCrimeValue { get; set; }
    public long EndangermentCrimeValue { get; set; }
    public IList<string> Lines { get; } = new List<string>();
}

/// <summary>Context passed when dispatching notes or returning visitors for a buyer.</summary>
public readonly struct TradeFeedbackDispatchContext
{
    public ShopSession Shop { get; }
    public TradeBuyerSnapshot Buyer { get; }
    public ShopSale PrimarySale { get; }
    public TradeFeedbackAssessment PrimaryAssessment { get; }
    public IReadOnlyList<(ShopSale Sale, TradeFeedbackAssessment Assessment)> RelatedAssessments { get; }
    public TradeFeedbackPolicyDefinition Policy { get; }
    public TradeFeedbackLedger Ledger { get; }

    internal TradeFeedbackDispatchContext(ShopSession shop, TradeBuyerSnapshot buyer, ShopSale primarySale,
        TradeFeedbackAssessment primaryAssessment, IReadOnlyList<(ShopSale, TradeFeedbackAssessment)> relatedAssessments,
        TradeFeedbackPolicyDefinition policy, TradeFeedbackLedger ledger)
    {
        Shop = shop;
        Buyer = buyer;
        PrimarySale = primarySale;
        PrimaryAssessment = primaryAssessment;
        RelatedAssessments = relatedAssessments;
        Policy = policy;
        Ledger = ledger;
    }
}

/// <summary>Open ruleset governing post-sale customer reactions, threat notes, returning buyers, and fraud/endangerment tracking.</summary>
public sealed class TradeFeedbackPolicyDefinition : FunctionDefinition
{
    public static readonly ResourceId DefaultId = ResourceId.Parse("ps::trade_feedback_policy/default");

    private readonly Dictionary<ResourceId, TradeChemicalIntent> itemIntents = new();
    private readonly HashSet<ResourceId> endangermentItems = new();
    private readonly HashSet<ResourceId> nonPersonalCustomers = new();
    private readonly HashSet<ResourceId> alwaysFeedbackCustomers = new();
    private readonly List<ResourceId> threatNoteKeys = new()
    {
        new("ps", "note", "note_ghostwater_threat_1"),
        new("ps", "note", "note_ghostwater_threat_2"),
        new("ps", "note", "note_ghostwater_threat_3"),
        new("ps", "note", "note_ghostwater_threat_4"),
        new("ps", "note", "note_ghostwater_threat_5"),
        new("ps", "note", "note_ghostwater_threat_6")
    };

    public double LethalityThreshold { get; set; } = 1000.0;
    public double ToxicityThreshold { get; set; } = 750.0;
    public double ExtremeEuphoriaThreshold { get; set; } = 2200.0;
    public double StrongEuphoriaThreshold { get; set; } = 1600.0;
    public double MildEuphoriaThreshold { get; set; } = 1000.0;
    public double WeakEuphoriaThreshold { get; set; } = 750.0;
    public int BirthControlThreshold { get; set; } = 50;
    public int SynaprestThreshold { get; set; } = 1000;
    public int GhostwaterNoteThresholdMl { get; set; } = 2500;
    public int MislabeledWaterCrimeThresholdMl { get; set; } = 2500;
    public int WaterSettlementChunkMl { get; set; } = 500;
    public int WaterCrimePerChunk { get; set; } = 20;
    public int DailyWaterTrackerDecayMl { get; set; } = 5;
    public int BadChemCrimeThreshold { get; set; } = 300;
    public int EndangermentCrimeThreshold { get; set; } = 300;
    public double MedicalWeakPurityPercent { get; set; } = 45.0;
    public int FeedbackChancePerLevelPercent { get; set; } = 8;
    public int HandnoteChancePercent { get; set; } = 50;
    public ResourceId ContraceptiveChemicalId { get; set; } = new("ps", "chemical", "contraceptive");
    public ResourceId SynaprestChemicalId { get; set; } = new("ps", "chemical", "synaprest");
    public ResourceId WaterChemicalId { get; set; } = new("ps", "chemical", "water");
    public IReadOnlyList<ResourceId> ThreatNoteKeys => threatNoteKeys;

    public HandlerSlot<Action<TradeImmediateSaleContext>> ImmediateSaleHandler { get; }
    public HandlerSlot<Func<TradeFeedbackReviewContext, TradeFeedbackAssessment>> ReviewItemHandler { get; }
    public HandlerSlot<Action<TradeFeedbackDispatchContext>> DispatchReactionHandler { get; }
    public HandlerSlot<Func<IGameItem, bool>> EndangermentItemCheck { get; }

    public TradeFeedbackPolicyDefinition(ResourceId id) : base(id)
    {
        ImmediateSaleHandler = DefineFunction<Action<TradeImmediateSaleContext>>(
            static ctx => TradeFeedback.DefaultImmediateSale(ctx), "trade_feedback/immediate_sale");
        ReviewItemHandler = DefineFunction<Func<TradeFeedbackReviewContext, TradeFeedbackAssessment>>(
            static ctx => TradeFeedback.DefaultReviewItem(ctx), "trade_feedback/review_item");
        DispatchReactionHandler = DefineFunction<Action<TradeFeedbackDispatchContext>>(
            static ctx => TradeFeedback.DefaultDispatchReaction(ctx), "trade_feedback/dispatch_reaction");
        EndangermentItemCheck = DefineFunction<Func<IGameItem, bool>>(
            item => IsDeclaredEndangermentItem(item), "trade_feedback/is_endangerment_item");
    }

    public void SetItemIntent(ResourceId itemId, TradeChemicalIntent intent)
    {
        if (itemId.Kind != "item") throw new ArgumentException("Expected an item ID.", nameof(itemId));
        if (intent == TradeChemicalIntent.None) itemIntents.Remove(itemId);
        else itemIntents[itemId] = intent;
    }

    public TradeChemicalIntent GetItemIntent(IGameItem item)
    {
        if (item == null) return TradeChemicalIntent.None;
        if (itemIntents.TryGetValue(item.Definition.Id, out var explicitIntent)) return explicitIntent;
        if (item.TryGet<ILiquidContainer>(out _) && item.TryGet<IWaterQualityLabel>(out _))
            return TradeChemicalIntent.Hydration;
        return TradeChemicalIntent.None;
    }

    public void SetEndangermentItem(ResourceId itemId, bool enabled = true)
    {
        if (itemId.Kind != "item") throw new ArgumentException("Expected an item ID.", nameof(itemId));
        if (enabled) endangermentItems.Add(itemId);
        else endangermentItems.Remove(itemId);
    }

    public void SetPersonalUse(ResourceId customerId, bool isPersonalUse)
    {
        if (customerId.Kind != "customer") throw new ArgumentException("Expected a customer ID.", nameof(customerId));
        if (isPersonalUse) nonPersonalCustomers.Remove(customerId);
        else nonPersonalCustomers.Add(customerId);
    }

    public void SetAlwaysFeedback(ResourceId customerId, bool alwaysFeedback)
    {
        if (customerId.Kind != "customer") throw new ArgumentException("Expected a customer ID.", nameof(customerId));
        if (alwaysFeedback) alwaysFeedbackCustomers.Add(customerId);
        else alwaysFeedbackCustomers.Remove(customerId);
    }

    internal bool DefaultIsPersonalUse(ResourceId customerId) => !nonPersonalCustomers.Contains(customerId);
    internal bool DefaultAlwaysFeedback(ResourceId customerId) => alwaysFeedbackCustomers.Contains(customerId);

    internal bool IsDeclaredEndangermentItem(IGameItem item)
    {
        if (item == null) return false;
        if (endangermentItems.Contains(item.Definition.Id)) return true;
        return item.TryGet<IWineBottle>(out var wine) && wine.Stage == WineStage.Finished && wine.IsCounterfeit;
    }

    internal void ClearThreatNotes() => threatNoteKeys.Clear();
    internal void AddThreatNoteKey(string mechanicKey) => threatNoteKeys.Add(new ResourceId("ps", "note", mechanicKey));
}

/// <summary>Persists buyer snapshots, accumulated fraud/harm counters, queued notes, and returning visitors across days.</summary>
public sealed class TradeFeedbackLedger : IHostStateComponent, IHostComponentLifetime
{
    private static readonly ResourceId SnapshotId = new("ps", "component", "trade_feedback");
    ResourceId IHostStateComponent.StateId => SnapshotId;

    private readonly ShopSession shop;
    private readonly TradeFeedbackPolicyDefinition policy;
    private readonly List<TradeBuyerSnapshot> recordedBuyers = new();
    private readonly List<PendingNote> pendingNotes = new();
    private readonly List<PendingVisit> pendingVisits = new();

    private static readonly HashSet<string> FemaleUniqueSprites = new(StringComparer.OrdinalIgnoreCase)
    {
        "eleanor1", "eleanor2", "eleanor3", "eleanor_scav", "eleanor_rev", "nellis", "admin", "scavElder"
    };

    private long dirtyWaterTrackerMl;
    private long mislabeledWaterTrackerMl;
    private long badChemFraudTracker;
    private long badChemEndangermentTracker;
    private long endangermentItemTracker;
    private int lastSettledDay;
    private long nextVisitKey = 1;

    private static bool IsFemalePortrait(string portrait)
    {
        if (string.IsNullOrEmpty(portrait)) return false;
        if (portrait.Contains("female", StringComparison.OrdinalIgnoreCase)) return true;
        int slash = portrait.LastIndexOf('/');
        string spriteName = slash >= 0 ? portrait.Substring(slash + 1) : portrait;
        return FemaleUniqueSprites.Contains(spriteName);
    }

    internal static long SaturatingAdd(long a, long b)
    {
        if (b > 0 && a > long.MaxValue - b) return long.MaxValue;
        if (b < 0 && a < long.MinValue - b) return long.MinValue;
        return a + b;
    }

    internal static long SaturatingMultiply(long a, long b)
    {
        if (a == 0 || b == 0) return 0;
        try { return checked(a * b); }
        catch (OverflowException) { return (a > 0) == (b > 0) ? long.MaxValue : long.MinValue; }
    }

    private readonly struct PendingNote
    {
        public string Body { get; }
        public ResourceId Faction { get; }
        public int ReputationDelta { get; }
        public PendingNote(string body, ResourceId faction, int reputationDelta)
        { Body = body; Faction = faction; ReputationDelta = reputationDelta; }
    }

    private readonly struct PendingVisit
    {
        public ResourceId CustomerId { get; }
        public JObject Data { get; }
        public PendingVisit(ResourceId customerId, JObject data)
        { CustomerId = customerId; Data = data; }
    }

    internal TradeFeedbackLedger(ShopSession shop, TradeFeedbackPolicyDefinition policy)
    {
        this.shop = shop;
        this.policy = policy;
    }

    public void OnRemoved() { }

    internal TradeBuyerSnapshot RecordBuyerSale(ShopVisit visit)
    {
        if (visit == null) return null;
        string name = visit.DisplayName?.ResolveIn(shop.Texts, shop.Text)
            ?? (shop.Catalog.TryGetCustomer(visit.Customer, out var def)
                ? def.LocalizedName?.ResolveIn(shop.Texts, shop.Text) ?? def.Name
                : visit.Customer.Id);
        string portrait = visit.TryGet<ICustomerPortrait>(out var art) ? art.Art.Id.FullId : "";
        bool female = IsFemalePortrait(portrait);
        bool tourist = false;
        ResourceId faction = default;
        if (visit.TryGet<ICustomerFaction>(out var side))
        {
            faction = side.Faction;
            tourist = string.Equals(faction.Id, "tourist", StringComparison.Ordinal);
        }

        visit.TryGet<ICustomerIdentity>(out var identity);
        bool aug = identity?.IsAug == true;
        bool shot = visit.Data.Value<bool>("arrest.shot");
        visit.TryGet<ITradeCustomerFeedbackProfile>(out var profile);

        bool isPersonalUse = profile?.IsPersonalUse ?? policy.DefaultIsPersonalUse(visit.Customer);
        bool alwaysFeedback = profile?.AlwaysFeedback ?? policy.DefaultAlwaysFeedback(visit.Customer);
        bool canReturn = !shot && !aug && (profile?.CanReturn ?? true);
        bool canReturnAsBuyer = !shot && !aug && !visit.Customer.Equals(TradeFeedback.FeedbackBuyerCustomerId) &&
                                (profile?.CanReturnAsBuyer ?? true);
        bool recordsEvidence = shop.Catalog.TryGetCustomer(visit.Customer, out var custDef) && custDef.Trade != null
            ? custDef.Trade.RecordsSaleEvidence
            : true;

        long visitKey = visit.Data.Value<long?>("feedback.batch") ?? 0;
        if (visitKey <= 0)
        {
            visitKey = nextVisitKey++;
            visit.Data["feedback.batch"] = visitKey;
        }
        else if (visitKey >= nextVisitKey)
        {
            nextVisitKey = visitKey < long.MaxValue ? visitKey + 1 : long.MaxValue;
        }

        for (int i = recordedBuyers.Count - 1; i >= 0; i--)
        {
            var existing = recordedBuyers[i];
            if (existing.Day == shop.Day && existing.Customer.Equals(visit.Customer) && existing.VisitKey == visitKey)
            {
                existing.DisplayName = name;
                if (!string.IsNullOrEmpty(portrait)) existing.PortraitSprite = portrait;
                existing.Female = female;
                existing.Faction = faction;
                existing.IsTourist = tourist;
                existing.IsPersonalUse = existing.IsPersonalUse && isPersonalUse;
                existing.CanReturn = existing.CanReturn && canReturn;
                existing.CanReturnAsBuyer = existing.CanReturnAsBuyer && canReturnAsBuyer;
                existing.AlwaysFeedback = existing.AlwaysFeedback || alwaysFeedback;
                existing.RecordsSaleEvidence = existing.RecordsSaleEvidence && recordsEvidence;
                return existing;
            }
        }
        var snapshot = new TradeBuyerSnapshot(shop.Day, visit.Customer, name, portrait, female, faction, tourist,
            canReturn, isPersonalUse, canReturnAsBuyer, alwaysFeedback, recordsEvidence, visitKey);
        recordedBuyers.Add(snapshot);
        return snapshot;
    }

    internal void MarkDepartedShot(ShopVisit visit)
    {
        if (visit == null || !visit.Data.Value<bool>("arrest.shot")) return;
        long visitKey = visit.Data.Value<long?>("feedback.batch") ?? 0;
        for (int i = recordedBuyers.Count - 1; i >= 0; i--)
        {
            var entry = recordedBuyers[i];
            bool matches = visitKey > 0 && entry.VisitKey > 0
                ? entry.VisitKey == visitKey
                : entry.Day == shop.Day && entry.Customer.Equals(visit.Customer);
            if (matches)
            {
                entry.CanReturn = false;
                entry.CanReturnAsBuyer = false;
            }
        }
        for (int i = pendingVisits.Count - 1; i >= 0; i--)
        {
            var payload = pendingVisits[i].Data;
            long sourceBatch = payload.Value<long?>("sourceBatch") ?? 0;
            bool matches = visitKey > 0 && sourceBatch > 0
                ? sourceBatch == visitKey
                : string.Equals(payload.Value<string>("sourceCustomer"), visit.Customer.FullId, StringComparison.Ordinal);
            if (matches) pendingVisits.RemoveAt(i);
        }
    }

    internal void PruneSnapshotsBefore(int day)
    {
        for (int i = recordedBuyers.Count - 1; i >= 0; i--)
            if (recordedBuyers[i].Day < day) recordedBuyers.RemoveAt(i);
    }

    internal TradeBuyerSnapshot TakeBuyerSnapshot(int day, ResourceId customer)
    {
        for (int i = 0; i < recordedBuyers.Count; i++)
        {
            var entry = recordedBuyers[i];
            if (entry.Day == day && entry.Customer.Equals(customer))
            {
                recordedBuyers.RemoveAt(i);
                return entry;
            }
        }
        bool hasDef = shop.Catalog.TryGetCustomer(customer, out var def);
        string name = hasDef ? (def.LocalizedName?.ResolveIn(shop.Texts, shop.Text) ?? def.Name) : customer.Id;
        return new TradeBuyerSnapshot(day, customer, name, "", false, default, false, false, false, false);
    }

    public void QueueNote(string body, ResourceId faction = default, int reputationDelta = 0)
    {
        if (string.IsNullOrWhiteSpace(body)) return;
        pendingNotes.Add(new PendingNote(body, faction, reputationDelta));
    }

    public void QueueFeedbackCustomer(TradeBuyerSnapshot buyer, IList<string> reactionLines, long refundAmount,
        bool askingCompensation, int reputationLoss)
    {
        if (buyer == null) return;
        var payload = new JObject
        {
            ["sourceCustomer"] = buyer.Customer.FullId,
            ["sourceBatch"] = buyer.VisitKey,
            ["buyerName"] = buyer.DisplayName ?? "",
            ["portrait"] = buyer.PortraitSprite ?? "",
            ["female"] = buyer.Female,
            ["faction"] = buyer.Faction.Source != null ? buyer.Faction.FullId : "",
            ["refund"] = Math.Max(0, refundAmount),
            ["compensation"] = askingCompensation,
            ["repLoss"] = reputationLoss,
            ["lines"] = new JArray(reactionLines ?? Array.Empty<string>())
        };
        pendingVisits.Add(new PendingVisit(TradeFeedback.FeedbackCustomerId, payload));
    }

    public void QueueReturningBuyer(TradeBuyerSnapshot buyer, IGameItem item, long paidPrice, int euphoriaLevel)
    {
        if (buyer == null || item == null) return;
        int dayCap = shop.Day / 5;
        long tripled = SaturatingMultiply(Math.Max(0L, paidPrice), 3L);
        long budget = Math.Max(50L + dayCap, tripled);
        bool isSubstance = item.Categories.Contains(StockItem.Category("substance"));
        bool wantsWater = item.TryGet<ILiquidContainer>(out _);
        var payload = new JObject
        {
            ["sourceCustomer"] = buyer.Customer.FullId,
            ["sourceBatch"] = buyer.VisitKey,
            ["buyerName"] = buyer.DisplayName ?? "",
            ["portrait"] = buyer.PortraitSprite ?? "",
            ["female"] = buyer.Female,
            ["faction"] = buyer.Faction.Source != null ? buyer.Faction.FullId : "",
            ["budget"] = budget,
            ["wantedItem"] = item.Definition.Id.FullId,
            ["itemName"] = item.DisplayName ?? item.Definition.DefaultName ?? item.Definition.Id.Id,
            ["substance"] = isSubstance,
            ["wantsWater"] = wantsWater,
            ["euphoria"] = euphoriaLevel
        };
        pendingVisits.Add(new PendingVisit(TradeFeedback.FeedbackBuyerCustomerId, payload));
    }

    public void AddWaterViolations(int dirtyWaterMl, int mislabeledWaterMl) =>
        AddWaterViolations((long)dirtyWaterMl, (long)mislabeledWaterMl);

    internal void AddWaterViolations(long dirtyWaterMl, long mislabeledWaterMl)
    {
        if (dirtyWaterMl > 0) dirtyWaterTrackerMl = SaturatingAdd(dirtyWaterTrackerMl, dirtyWaterMl);
        if (mislabeledWaterMl > 0) mislabeledWaterTrackerMl = SaturatingAdd(mislabeledWaterTrackerMl, mislabeledWaterMl);
    }

    public void AddChemCrime(long fraudValue, long endangermentValue, bool isEndangermentItem = false)
    {
        if (fraudValue > 0) badChemFraudTracker = SaturatingAdd(badChemFraudTracker, fraudValue);
        if (endangermentValue > 0)
        {
            if (isEndangermentItem) endangermentItemTracker = SaturatingAdd(endangermentItemTracker, endangermentValue);
            else badChemEndangermentTracker = SaturatingAdd(badChemEndangermentTracker, endangermentValue);
        }
    }

    internal void SettleTrackersIfDue(int day)
    {
        if (lastSettledDay >= day) return;
        lastSettledDay = day;
        SettleTrackers();
    }

    internal void SettleTrackers()
    {
        int decay = Math.Max(0, policy.DailyWaterTrackerDecayMl);
        dirtyWaterTrackerMl = Math.Max(0, dirtyWaterTrackerMl - decay);
        mislabeledWaterTrackerMl = Math.Max(0, mislabeledWaterTrackerMl - decay);
        var investigation = shop.Get<ShopInvestigation>();

        int chunkMl = Math.Max(1, policy.WaterSettlementChunkMl);
        int crimePerChunk = Math.Max(0, policy.WaterCrimePerChunk);
        int ghostThreshold = Math.Max(1, policy.GhostwaterNoteThresholdMl);
        if (dirtyWaterTrackerMl >= ghostThreshold)
        {
            long count = dirtyWaterTrackerMl / chunkMl;
            dirtyWaterTrackerMl %= chunkMl;
            if (count > 0 && crimePerChunk > 0)
                investigation.Record(shop.Player, RetailSalesLedger.Endangerment, SaturatingMultiply(count, crimePerChunk));
            var threatKeys = policy.ThreatNoteKeys;
            if (threatKeys.Count > 0)
            {
                string key = threatKeys[GameplayRandom.Current.Next(threatKeys.Count)].Id;
                QueueNote(shop.Text("Mechanic", key));
            }
        }

        int mislabeledWaterThreshold = Math.Max(1, policy.MislabeledWaterCrimeThresholdMl);
        if (mislabeledWaterTrackerMl >= mislabeledWaterThreshold)
        {
            long count = mislabeledWaterTrackerMl / chunkMl;
            mislabeledWaterTrackerMl %= chunkMl;
            if (count > 0 && crimePerChunk > 0)
                investigation.Record(shop.Player, RetailSalesLedger.Fraud, SaturatingMultiply(count, crimePerChunk));
        }

        int chemFraudThreshold = Math.Max(1, policy.BadChemCrimeThreshold);
        if (badChemFraudTracker >= chemFraudThreshold)
        {
            long amount = (badChemFraudTracker / chemFraudThreshold) * chemFraudThreshold;
            badChemFraudTracker %= chemFraudThreshold;
            investigation.Record(shop.Player, RetailSalesLedger.Fraud, amount);
        }

        int chemHarmThreshold = Math.Max(1, policy.EndangermentCrimeThreshold);
        if (badChemEndangermentTracker >= chemHarmThreshold)
        {
            long amount = (badChemEndangermentTracker / chemHarmThreshold) * chemHarmThreshold;
            badChemEndangermentTracker %= chemHarmThreshold;
            investigation.Record(shop.Player, RetailSalesLedger.Endangerment, amount);
        }

        if (endangermentItemTracker >= chemHarmThreshold)
        {
            long amount = (endangermentItemTracker / chemHarmThreshold) * chemHarmThreshold;
            endangermentItemTracker %= chemHarmThreshold;
            investigation.Record(shop.Player, RetailSalesLedger.Endangerment, amount);
        }
    }

    internal void FlushNotes()
    {
        if (pendingNotes.Count == 0) return;
        for (int i = 0; i < pendingNotes.Count; )
        {
            var note = pendingNotes[i];
            if (!shop.GiveCounterItem(ShopStoryContent.PaperNote, ShopArea.FrontCounter,
                item => item.Get<HandwrittenNote>().Write("", note.Body, "")))
            {
                i++;
                continue;
            }
            if (note.Faction.Source != null && note.ReputationDelta != 0)
                shop.Player.Get<PlayerReputation>().ForFaction(note.Faction).Change(note.ReputationDelta);
            pendingNotes.RemoveAt(i);
        }
    }

    internal void FlushReturningVisitors(GenerateShopCustomers queue)
    {
        if (pendingVisits.Count == 0) return;
        var rng = GameplayRandom.Current;
        foreach (var entry in pendingVisits)
        {
            var visit = new ShopVisit(entry.CustomerId, (JObject)entry.Data.DeepClone());
            int index = rng.Next(queue.PendingCount + 1);
            if (!queue.TryInsert(index, visit)) visit.Dispose();
        }
        pendingVisits.Clear();
    }

    public JObject SaveState(IItemFactory factory) => new()
    {
        ["dirtyWater"] = dirtyWaterTrackerMl,
        ["mislabeledWater"] = mislabeledWaterTrackerMl,
        ["chemFraud"] = badChemFraudTracker,
        ["chemHarm"] = badChemEndangermentTracker,
        ["itemHarm"] = endangermentItemTracker,
        ["lastSettledDay"] = lastSettledDay,
        ["nextVisitKey"] = nextVisitKey,
        ["buyers"] = new JArray(recordedBuyers.Select(b => b.Save())),
        ["notes"] = new JArray(pendingNotes.Select(n => new JObject
        {
            ["body"] = n.Body,
            ["faction"] = n.Faction.Source != null ? n.Faction.FullId : "",
            ["rep"] = n.ReputationDelta
        })),
        ["visitors"] = new JArray(pendingVisits.Select(v => new JObject
        {
            ["customer"] = v.CustomerId.FullId,
            ["data"] = (JObject)v.Data.DeepClone()
        }))
    };

    public void RestoreState(JObject data, IItemFactory factory)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        static long ReadNonNegative(JObject obj, string key)
        {
            long value = obj.Value<long>(key);
            if (value < 0) throw new ArgumentException($"Tracker '{key}' cannot be negative.", nameof(data));
            return value;
        }
        dirtyWaterTrackerMl = ReadNonNegative(data, "dirtyWater");
        mislabeledWaterTrackerMl = ReadNonNegative(data, "mislabeledWater");
        badChemFraudTracker = ReadNonNegative(data, "chemFraud");
        badChemEndangermentTracker = ReadNonNegative(data, "chemHarm");
        endangermentItemTracker = ReadNonNegative(data, "itemHarm");
        int restoredSettledDay = data.Value<int?>("lastSettledDay") ?? 0;
        if (restoredSettledDay < 0) throw new ArgumentException("lastSettledDay cannot be negative.", nameof(data));
        lastSettledDay = restoredSettledDay;
        long restoredNextKey = data.Value<long?>("nextVisitKey") ?? 1;
        if (restoredNextKey < 1) throw new ArgumentException("nextVisitKey must be positive.", nameof(data));
        nextVisitKey = restoredNextKey;

        recordedBuyers.Clear();
        if (data["buyers"] is JArray buyers)
            foreach (JToken token in buyers)
            {
                if (token is not JObject entry) throw new ArgumentException("Invalid buyer snapshot entry.", nameof(data));
                var snapshot = TradeBuyerSnapshot.Load(entry);
                if (snapshot.VisitKey >= nextVisitKey)
                    nextVisitKey = snapshot.VisitKey < long.MaxValue ? snapshot.VisitKey + 1 : long.MaxValue;
                recordedBuyers.Add(snapshot);
            }

        pendingNotes.Clear();
        if (data["notes"] is JArray notes)
            foreach (JToken token in notes)
            {
                if (token is not JObject note) throw new ArgumentException("Invalid note entry.", nameof(data));
                string f = note.Value<string>("faction");
                pendingNotes.Add(new PendingNote(
                    note.Value<string>("body") ?? "",
                    string.IsNullOrEmpty(f) ? default : ResourceId.Parse(f),
                    note.Value<int>("rep")));
            }

        pendingVisits.Clear();
        if (data["visitors"] is JArray visitors)
            foreach (JToken token in visitors)
            {
                if (token is not JObject v) throw new ArgumentException("Invalid visitor entry.", nameof(data));
                if (v["customer"]?.Type == JTokenType.String && v["data"] is JObject payload)
                {
                    string customerText = v.Value<string>("customer");
                    if (string.IsNullOrEmpty(customerText)) throw new ArgumentException("Visitor customer is required.", nameof(data));
                    var customerId = ResourceId.Parse(customerText);
                    if (customerId.Kind != "customer") throw new ArgumentException("Expected a customer ID.", nameof(data));
                    pendingVisits.Add(new PendingVisit(customerId, (JObject)payload.DeepClone()));
                }
                else
                    pendingVisits.Add(new PendingVisit(TradeFeedback.FeedbackCustomerId, (JObject)v.DeepClone()));
            }
    }
}

/// <summary>Restores post-sale feedback notes, threat letters, returning buyers, and fraud/endangerment tracking.</summary>
public static class TradeFeedback
{
    public static readonly ResourceId FeedbackCustomerId = new("ps", "customer", "chemical_feedback");
    public static readonly ResourceId FeedbackBuyerCustomerId = new("ps", "customer", "chemical_returning_buyer");
    private static readonly ResourceId StoryId = new("ps", "story", "trade_feedback");

    private static readonly string[] ReturningGeneralKeys =
    {
        "dialog_chem_return_general_1", "dialog_chem_return_general_2", "dialog_chem_return_general_3",
        "dialog_chem_return_general_4", "dialog_chem_return_general_5", "dialog_chem_return_general_6",
        "dialog_chem_return_general_7"
    };
    private static readonly string[] ReturningSubstanceKeys =
    {
        "dialog_chem_return_substance_1", "dialog_chem_return_substance_2", "dialog_chem_return_substance_3",
        "dialog_chem_return_substance_4", "dialog_chem_return_substance_5", "dialog_chem_return_substance_6",
        "dialog_chem_return_substance_7", "dialog_chem_return_substance_8", "dialog_chem_return_substance_9",
        "dialog_chem_return_substance_10", "dialog_chem_return_substance_11", "dialog_chem_return_substance_12"
    };
    private static readonly string[] ReturningFollowupKeys =
    {
        "dialog_chem_return_followup_1", "dialog_chem_return_followup_2", "dialog_chem_return_followup_3",
        "dialog_chem_return_followup_4", "dialog_chem_return_followup_5", "dialog_chem_return_followup_6",
        "dialog_chem_return_followup_7"
    };
    private static readonly string[] ReactionMildKeys =
    {
        "dialog_reaction_mild_1", "dialog_reaction_mild_2", "dialog_reaction_mild_3",
        "dialog_reaction_mild_4", "dialog_reaction_mild_5"
    };
    private static readonly string[] ReactionStrongKeys =
    {
        "dialog_reaction_strong_1", "dialog_reaction_strong_2", "dialog_reaction_strong_3"
    };
    private static readonly string[] ReactionExtremeKeys =
    {
        "dialog_reaction_extreme_1", "dialog_reaction_extreme_2", "dialog_reaction_extreme_3"
    };

    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.TradeFeedbackPolicies, writer =>
        {
            var policy = new TradeFeedbackPolicyDefinition(TradeFeedbackPolicyDefinition.DefaultId);
            policy.SetItemIntent(StockItem.Item("birth_control_pill"), TradeChemicalIntent.BirthControl);
            policy.SetItemIntent(StockItem.Item("zyanide_pill"), TradeChemicalIntent.Poison);
            policy.SetItemIntent(StockItem.Item("fanta_pill"), TradeChemicalIntent.Narcotic);
            policy.SetItemIntent(StockItem.Item("dream_dust"), TradeChemicalIntent.Narcotic);
            policy.SetItemIntent(StockItem.Item("nightmare_dust"), TradeChemicalIntent.Poison);
            policy.SetItemIntent(StockItem.Item("caffeine_pill"), TradeChemicalIntent.Medical);
            policy.SetItemIntent(StockItem.Item("pink_alt_injector"), TradeChemicalIntent.Medical);

            foreach (var id in new[]
            {
                "merchant", "shadyMerchant", "waterStockpiler", "lowLevelDoctor", "clinicNurse",
                "hospitalAdmin", "street_dealer", "pharmacist", "officerLunShot",
                "wanted5", "wanted5morning", "louBombVisit", "louBoxDrop", "louBoxCollect",
                "louDisguise", "louDemandCollect"
            })
                policy.SetPersonalUse(OpeningSchedule.Customer(id), false);

            policy.SetAlwaysFeedback(OpeningSchedule.Customer("addictGeneralBarter"), true);
            writer.Register(policy);
        });

        plan.OnRegister(BuiltInFlows.Customers, writer =>
        {
            static void ApplyIdentity(ShopVisit visit)
            {
                string name = visit.Data.Value<string>("buyerName");
                if (!string.IsNullOrEmpty(name)) visit.DisplayName = name;
                string portrait = visit.Data.Value<string>("portrait");
                if (!string.IsNullOrEmpty(portrait))
                    visit.Set<ICustomerPortrait>(new CustomerPortrait(ResourceId.Parse(portrait)));
                else
                    CustomerPortraits.Upper(visit);
                string faction = visit.Data.Value<string>("faction");
                if (!string.IsNullOrEmpty(faction))
                    FactionTradeReputation.Attach(visit, ResourceId.Parse(faction));
            }

            var feedbackVisitor = CustomerDefinition.Invited(FeedbackCustomerId, "Returning Customer", _ => { });
            CustomerReception.Configure(feedbackVisitor);
            feedbackVisitor.Extend((shop, visit) =>
            {
                ApplyIdentity(visit);
                visit.Set<IConversation>(CreateFeedbackConversation(shop, visit));
            });
            writer.Register(feedbackVisitor);

            var repeatBuyer = CustomerDefinition.Invited(FeedbackBuyerCustomerId, "Returning Buyer", _ => { });
            repeatBuyer.Trade = new CustomerTrade(
                (visit, item) => visit.TryGet<ICustomerInterests>(out var interests) && AcceptsInterest(interests, item)
                    ? TradeValue.Of(item)
                    : (long?)null,
                _ => 0,
                acceptsRetailMarkup: true);
            CustomerReception.Configure(repeatBuyer);
            repeatBuyer.Extend((shop, visit) =>
            {
                ApplyIdentity(visit);
                visit.Set<ITradeCustomerFeedbackProfile>(new TradeCustomerFeedbackProfile
                {
                    CanReturnAsBuyer = false
                });
                if (!visit.Data.Value<bool>("budgetInit"))
                {
                    visit.Get<VisitTrading>().Budget = Math.Max(0, visit.Data.Value<long>("budget"));
                    visit.Data["budgetInit"] = true;
                }
                var categories = new List<ItemCategoryDefinition>();
                if (visit.Data.Value<bool>("wantsWater") &&
                    shop.Catalog.Results.Get(BuiltInFlows.Categories).TryGet(StockItem.Category("water"), out var waterCat))
                    categories.Add(waterCat);
                var items = new List<ItemDefinition>();
                string wantedId = visit.Data.Value<string>("wantedItem");
                if (!string.IsNullOrEmpty(wantedId) &&
                    shop.Catalog.Results.Get(BuiltInFlows.Items).TryGet(ResourceId.Parse(wantedId), out var itemDef))
                    items.Add(itemDef);
                visit.Set<ICustomerInterests>(new CustomerInterests(categories, items: items));
                var speaker = visit.DisplayName ?? (DialogueText)(visit.Data.Value<string>("buyerName") ?? "");
                visit.Set<ITradeConversation>(new TradeReplies(visit, speaker, seller: false, buyer: true));
                visit.Set<IConversation>(CreateReturningBuyerConversation(shop, visit));
            });
            writer.Register(repeatBuyer);

            writer.OnShopCreated(shop =>
            {
                shop.Catalog.Results.Get(BuiltInFlows.TradeFeedbackPolicies).TryGet(TradeFeedbackPolicyDefinition.DefaultId, out var policy);
                policy ??= new TradeFeedbackPolicyDefinition(TradeFeedbackPolicyDefinition.DefaultId);
                var ledger = new TradeFeedbackLedger(shop, policy);
                shop.Set(ledger);
                shop.Get<ShopCounterTrade>().SaleSettled += (visit, receipt) =>
                {
                    var buyer = ledger.RecordBuyerSale(visit);
                    policy.ImmediateSaleHandler.Value(new TradeImmediateSaleContext(shop, visit, receipt, buyer, policy, ledger));
                };
                shop.VisitLeaving += s => ledger.MarkDepartedShot(s.CurrentVisit);
            });
        });

        plan.OnRegister(BuiltInFlows.StoryEvents, writer => writer.Register(
            StoryEventDefinition.Listen(StoryId, ShopSession.StoreScene, Attach, initiallyActive: true)));
    }

    private static void Attach(StoryEventScope scope)
    {
        var shop = scope.Scene<ShopSession>();
        scope.On(shop.Get<ShopSalesHistory>().ReviewingSales, review => OnReviewingSales(shop, review));
        scope.On(shop.Events.GetEvent<GenerateShopCustomers>(), queue =>
        {
            if (shop.TryGet<TradeFeedbackLedger>(out var ledger)) ledger.FlushReturningVisitors(queue);
        });
        scope.On(shop.ShutterOpened, _ =>
        {
            if (shop.TryGet<TradeFeedbackLedger>(out var ledger))
            {
                ledger.SettleTrackersIfDue(shop.Day);
                ledger.FlushNotes();
            }
        });
        void ActivateFeedback()
        {
            if (shop.CurrentVisit is not { } visit || !visit.Customer.Equals(FeedbackCustomerId)) return;
            if (visit.Data["arrest.line"] != null || visit.Data.Value<bool>("arrest.shot")) return;
            if (visit.TryGet<IConversation>(out var model) && !model.Finished && !shop.Get<DialogueSession>().IsActive)
                shop.Get<DialogueSession>().Open(model, () => { if (shop.CurrentVisit == visit && model.Finished) shop.TryDismissCustomer(); });
        }
        scope.On(shop.CustomerArrived, _ => ActivateFeedback());
        ActivateFeedback();
    }

    internal static void DefaultImmediateSale(TradeImmediateSaleContext ctx)
    {
        if (ctx.Receipt.Item == null || ctx.Buyer == null) return;
        InspectSoldItemTree(ctx.Receipt.Item, item =>
        {
            if (!ctx.Buyer.IsTourist)
                CheckSoldDirtyWater(ctx, item);
            if (ctx.Buyer.RecordsSaleEvidence && ctx.Policy.EndangermentItemCheck.Value(item))
            {
                long value = TradeValue.Of(item);
                ctx.Ledger.AddChemCrime(0, value, isEndangermentItem: true);
            }
        });
    }

    private static void InspectSoldItemTree(IGameItem root, Action<IGameItem> visit)
    {
        if (root == null || root.Lifecycle != ItemLifecycle.Alive) return;
        visit(root);
        if (root.Storage is ILockableStorage { IsLocked: true } || root.Components.Contents is not { } contents) return;
        foreach (var child in contents.ContainedItems)
            InspectSoldItemTree(child, visit);
    }

    private static void CheckSoldDirtyWater(TradeImmediateSaleContext ctx, IGameItem item)
    {
        if (!item.TryGet<ILiquidContainer>(out var liquid) || liquid.Contents.Volume <= 0 ||
            !item.TryGet<IWaterQualityLabel>(out var waterLabel) || waterLabel.Exposed)
            return;

        var waterChem = liquid.Contents.Catalog.Get(ctx.Policy.WaterChemicalId);
        int actualPurity = (int)(10000L * liquid.Contents.GetAmount(waterChem) / liquid.Contents.Volume);
        int actualBand = WaterTestStrip.Band(actualPurity);
        int claimedBand = WaterTestStrip.Band(waterLabel.DisplayPurity);
        if (claimedBand == actualBand) return;

        long ml = liquid.Contents.Volume / 1000L;
        if (ml <= 0) return;

        // Mirrors REV13 SecData.GetMislabeledWaterWeight: bands 0..5 = pure, high_quality, base, ghost, rust, gutter.
        if (actualBand == 3)
        {
            int w = claimedBand switch { 2 => 1, 1 => 2, 0 => 4, _ => 0 };
            if (w > 0) ctx.Ledger.AddWaterViolations(TradeFeedbackLedger.SaturatingMultiply(ml, w), 0L);
        }
        else if (actualBand == 5 && claimedBand == 4)
        {
            ctx.Ledger.AddWaterViolations(0L, ml / 4L);
        }
        else if (actualBand == 2)
        {
            int w = claimedBand switch { 1 => 1, 0 => 2, _ => 0 };
            if (w > 0) ctx.Ledger.AddWaterViolations(0L, TradeFeedbackLedger.SaturatingMultiply(ml, w));
        }
        else if (actualBand == 1 && claimedBand == 0)
        {
            ctx.Ledger.AddWaterViolations(0L, TradeFeedbackLedger.SaturatingAdd(ml, ml / 2L));
        }
    }

    private static void OnReviewingSales(ShopSession shop, ShopSalesReview review)
    {
        if (!shop.TryGet<TradeFeedbackLedger>(out var ledger)) return;
        // Mirror REV13 PlayerStore.OnShutterOpened: settle accumulated crime before reviewing yesterday's sold items.
        ledger.SettleTrackersIfDue(shop.Day);
        shop.Catalog.Results.Get(BuiltInFlows.TradeFeedbackPolicies).TryGet(TradeFeedbackPolicyDefinition.DefaultId, out var policy);
        policy ??= new TradeFeedbackPolicyDefinition(TradeFeedbackPolicyDefinition.DefaultId);

        foreach (var batch in review.Buyers)
        {
            var buyer = ledger.TakeBuyerSnapshot(batch.Day, batch.Customer);
            if (batch.Sales.Count == 0) continue;

            var related = new List<(ShopSale Sale, TradeFeedbackAssessment Assessment)>();
            TradeFeedbackAssessment primary = null;
            ShopSale primarySale = default;
            int worstLevel = 0;

            foreach (var sale in batch.Sales)
            {
                var result = policy.ReviewItemHandler.Value(new TradeFeedbackReviewContext(shop, batch, sale, buyer, policy));
                if (result == null || !result.HasIntent) continue;

                if (CanReportChemCrime(shop, buyer, sale.Item))
                    ledger.AddChemCrime(result.FraudCrimeValue, result.EndangermentCrimeValue);

                if (buyer.IsPersonalUse && !buyer.IsTourist && buyer.CanReturn && result.FeedbackLevel > 0)
                {
                    related.Add((sale, result));
                    if (primary == null || result.FeedbackLevel > worstLevel)
                    {
                        primary = result;
                        primarySale = sale;
                        worstLevel = result.FeedbackLevel;
                    }
                }
            }

            if (primary == null || related.Count == 0) continue;

            bool trigger = buyer.AlwaysFeedback;
            int pctPerLevel = Math.Max(0, policy.FeedbackChancePerLevelPercent);
            var rng = GameplayRandom.Current;
            foreach (var (_, assessment) in related)
            {
                if (rng.Next(100) < assessment.FeedbackLevel * pctPerLevel)
                    trigger = true;
            }

            if (trigger)
                policy.DispatchReactionHandler.Value(new TradeFeedbackDispatchContext(
                    shop, buyer, primarySale, primary, related.AsReadOnly(), policy, ledger));
        }
        ledger.PruneSnapshotsBefore(shop.Day);
    }

    private static bool CanReportChemCrime(ShopSession shop, TradeBuyerSnapshot buyer, IGameItem item)
    {
        if (buyer.Faction.Equals(FactionRanks.Market) || buyer.Faction.Equals(FactionRanks.Revolution))
            return false;
        return item.LevelFor(null) == 0;
    }

    private static void AddLine(TradeFeedbackReviewContext ctx, TradeFeedbackAssessment result, string mechanicKey, bool includeName = false)
    {
        string raw = ctx.Shop.Text("Mechanic", mechanicKey);
        string text = includeName ? string.Format(raw, ctx.Sale.Item.DisplayName) : raw;
        result.Lines.Add(RatTexts.ResolveGender(text, ctx.Buyer.Female));
    }

    internal static TradeFeedbackAssessment DefaultReviewItem(TradeFeedbackReviewContext ctx)
    {
        var item = ctx.Sale.Item;
        if (item == null || item.Lifecycle != ItemLifecycle.Alive) return null;

        var policy = ctx.Policy;
        var intent = policy.GetItemIntent(item);
        if (intent == TradeChemicalIntent.None) return null;

        IComposableMatter composition = item.TryGet<IFinishedChemical>(out var chemProduct)
            ? chemProduct.Composition
            : item.TryGet<ILiquidContainer>(out var liquidBox) ? liquidBox.Contents : null;

        var result = new TradeFeedbackAssessment { HasIntent = true };
        double toxicity = 0, euphoria = 0;
        if (composition != null)
        {
            for (int i = 0; i < composition.Catalog.Count; i++)
            {
                var part = composition.Catalog.GetAt(i);
                int amount = composition.GetAmount(part);
                if (amount == 0) continue;
                toxicity += amount * part.Toxicity;
                euphoria += amount * part.Euphoria;
            }
        }

        bool isLethal = toxicity >= policy.LethalityThreshold;
        bool isToxic = toxicity >= policy.ToxicityThreshold;
        bool isSynaprest = composition != null && composition.Catalog.TryGet(policy.SynaprestChemicalId, out var syn) &&
                           composition.GetAmount(syn) >= policy.SynaprestThreshold;
        bool isBirthControl = composition != null && composition.Catalog.TryGet(policy.ContraceptiveChemicalId, out var bc) &&
                              composition.GetAmount(bc) >= policy.BirthControlThreshold;
        int euphoriaLevel = euphoria >= policy.ExtremeEuphoriaThreshold ? 4 :
                            euphoria >= policy.StrongEuphoriaThreshold ? 3 :
                            euphoria >= policy.MildEuphoriaThreshold ? 2 :
                            euphoria >= policy.WeakEuphoriaThreshold ? 1 : 0;
        bool isNarcotic = euphoria >= policy.WeakEuphoriaThreshold;

        double purity = chemProduct != null && composition != null && composition.Volume > 0
            ? 100.0 * composition.GetAmount(chemProduct.ActiveIngredient) / composition.Volume
            : 0.0;
        int gradeDiff = chemProduct != null && !chemProduct.PurityExposed
            ? chemProduct.ActualGrade - chemProduct.LabelGrade
            : 0;

        int feedbackLevel = ComputeFeedbackLevel(intent, isLethal, isToxic, isBirthControl, isSynaprest, isNarcotic, euphoriaLevel,
            chemProduct != null, purity, gradeDiff);
        result.FeedbackLevel = feedbackLevel;
        result.EuphoriaLevel = euphoriaLevel;

        long basePrice = Math.Max(0L, TradeValue.Of(item));
        int netCrimeLevel = isNarcotic ? feedbackLevel - euphoriaLevel : feedbackLevel;
        if (netCrimeLevel > 0)
        {
            if (netCrimeLevel <= 3) result.FraudCrimeValue = basePrice;
            else result.EndangermentCrimeValue = TradeFeedbackLedger.SaturatingMultiply(basePrice, 2L);
        }

        int repLoss = -2;
        if (intent == TradeChemicalIntent.Poison)
        {
            result.AllowReturningBuyer = false;
            if (!isLethal && !isToxic)
            {
                AddLine(ctx, result, "mech_chem_poison_no_harm", includeName: true);
                result.AskingCompensation = true;
            }
            else if (!isLethal)
            {
                AddLine(ctx, result, "mech_chem_poison_not_finished", includeName: true);
                AddLine(ctx, result, "mech_chem_poison_still_alive");
                result.AskingCompensation = true;
            }
            if (isNarcotic) AddLine(ctx, result, "mech_chem_poison_made_high");
        }
        else if (isLethal)
        {
            AddLine(ctx, result, "mech_chem_lethal_killed_friend", includeName: true);
            AddLine(ctx, result, "mech_chem_pay_for_this");
            result.AllowInPersonVisit = false;
            result.AskingCompensation = true;
            repLoss -= 15;
        }
        else if (isToxic)
        {
            AddLine(ctx, result, "mech_chem_toxic_almost_killed", includeName: true);
            AddLine(ctx, result, "mech_chem_toxic_what_the_hell");
            result.AskingCompensation = true;
            repLoss -= 5;
        }
        else
        {
            if (intent == TradeChemicalIntent.BirthControl && !isBirthControl)
            {
                result.AskingCompensation = true;
                AddLine(ctx, result, "mech_chem_birthcontrol_didnt_work", includeName: true);
                repLoss -= 2;
                AddLine(ctx, result, GameplayRandom.Current.Next(100) < 50 ? "mech_chem_birthcontrol_pregnant_self" : "mech_chem_birthcontrol_pregnant_her");
            }
            if (intent == TradeChemicalIntent.Synaprest && !isSynaprest)
            {
                result.AskingCompensation = true;
                AddLine(ctx, result, "mech_chem_synaprest_didnt_work", includeName: true);
                AddLine(ctx, result, "mech_chem_synaprest_still_addicted");
                repLoss -= 4;
                if (isNarcotic) { AddLine(ctx, result, "mech_chem_synaprest_made_high"); repLoss--; }
                AddLine(ctx, result, "mech_chem_synaprest_saved_credit");
            }
            if (intent == TradeChemicalIntent.Narcotic)
            {
                if (euphoriaLevel == 0)
                {
                    result.AskingCompensation = true;
                    repLoss -= 2;
                    AddLine(ctx, result, "mech_chem_narcotic_no_effect", includeName: true);
                    if (GameplayRandom.Current.Next(100) < 50) AddLine(ctx, result, "mech_chem_narcotic_any_drugs");
                    AddLine(ctx, result, "mech_chem_narcotic_no_high");
                }
                else if (euphoriaLevel == 1)
                {
                    result.AskingCompensation = true;
                    repLoss--;
                    AddLine(ctx, result, "mech_chem_narcotic_weak", includeName: true);
                    AddLine(ctx, result, "mech_chem_narcotic_barely_felt");
                }
            }
            if (intent == TradeChemicalIntent.Medical && purity < policy.MedicalWeakPurityPercent)
            {
                repLoss -= 3;
                AddLine(ctx, result, "mech_chem_medical_weak", includeName: true);
                AddLine(ctx, result, "mech_chem_medical_pretty_weak");
            }
            if (intent != TradeChemicalIntent.BirthControl && isBirthControl)
            {
                repLoss--;
                AddLine(ctx, result, "mech_chem_side_effect_weird");
            }
            if (gradeDiff > 0)
            {
                if (gradeDiff == 1)
                {
                    AddLine(ctx, result, "mech_chem_purity_slightly_off", includeName: true);
                    repLoss--;
                }
                else
                {
                    AddLine(ctx, result, "mech_chem_purity_scam", includeName: true);
                    AddLine(ctx, result, "mech_chem_purity_way_off");
                    repLoss -= 2;
                }
            }
        }

        result.ReputationChange = repLoss;
        return result;
    }

    private static int ComputeFeedbackLevel(TradeChemicalIntent intent, bool lethal, bool toxic, bool birthControl,
        bool synaprest, bool narcotic, int euphoriaLevel, bool isChemicalProduct, double purity, int gradeDiff)
    {
        if (intent == TradeChemicalIntent.Poison) return (lethal ? 0 : 2) + (toxic ? 0 : 2);
        int level = lethal ? 5 : toxic ? 4 : 0;
        if (intent == TradeChemicalIntent.BirthControl ? !birthControl : birthControl) level += 2;
        if (intent == TradeChemicalIntent.Synaprest && !synaprest) level += 2;
        if (intent == TradeChemicalIntent.Narcotic ? !narcotic : narcotic) level += intent == TradeChemicalIntent.Narcotic ? 4 : 2;
        int euph = euphoriaLevel;
        if (euph >= 3) euph++;
        if (euph >= 4) euph++;
        int purPenalty = gradeDiff;
        if (isChemicalProduct && intent != TradeChemicalIntent.Narcotic)
        {
            if (purity < 30.0) purPenalty += 2;
            else if (purity < 45.0) purPenalty++;
        }
        return level + Math.Max(euph, purPenalty);
    }

    internal static void DefaultDispatchReaction(TradeFeedbackDispatchContext ctx)
    {
        var primary = ctx.PrimaryAssessment;
        if (primary == null) return;

        // Vanilla ChemicalFeedbackHelper: flag2 stays true when no complaints were generated (and intent != Poison).
        if (!primary.HasComplaints)
        {
            if (primary.AllowReturningBuyer && ctx.Buyer.CanReturnAsBuyer)
                ctx.Ledger.QueueReturningBuyer(ctx.Buyer, ctx.PrimarySale.Item, ctx.PrimarySale.Paid, primary.EuphoriaLevel);
            return;
        }

        if (!primary.AllowInPersonVisit || GameplayRandom.Current.Next(100) < ctx.Policy.HandnoteChancePercent)
        {
            string body = string.Join(" ", primary.Lines);
            ctx.Ledger.QueueNote(body, ctx.Buyer.Faction, primary.ReputationChange);
            return;
        }

        static double RelatedMultiplier(int level) =>
            level >= 5 ? 1.0 : level >= 4 ? 0.75 : level >= 3 ? 0.5 : level >= 2 ? 0.25 : level >= 1 ? 0.1 : 0.0;

        int dayCap = Math.Min(ctx.Shop.Day, 55);
        long paid = Math.Max(0L, ctx.PrimarySale.Paid);
        long baseRefund = primary.AskingCompensation
            ? Math.Max(TradeFeedbackLedger.SaturatingMultiply(paid, 2L), 50L + dayCap)
            : Math.Max(paid, 25L + dayCap);

        double extraRefund = 0, extraRep = 0;
        foreach (var (sale, other) in ctx.RelatedAssessments)
        {
            if (ReferenceEquals(sale.Item, ctx.PrimarySale.Item) || other == null) continue;
            double mult = RelatedMultiplier(other.FeedbackLevel);
            extraRefund += Math.Max(0L, sale.Paid) * mult;
            extraRep += primary.ReputationChange * mult;
        }
        long extraRefundLong = double.IsNaN(extraRefund) || extraRefund <= 0 ? 0L
            : extraRefund >= long.MaxValue ? long.MaxValue : (long)extraRefund;
        long totalRefund = TradeFeedbackLedger.SaturatingAdd(baseRefund, extraRefundLong);
        int extraRepInt = double.IsNaN(extraRep) ? 0 : (int)Math.Clamp(extraRep, -20, 20);
        int totalRepLoss = Math.Max(primary.ReputationChange + extraRepInt, -20);
        ctx.Ledger.QueueFeedbackCustomer(ctx.Buyer, primary.Lines, totalRefund, primary.AskingCompensation, totalRepLoss);
    }

    private static bool AcceptsInterest(ICustomerInterests interests, IGameItem item)
    {
        if (interests == null || item == null) return false;
        foreach (var category in interests.ExcludedCategories)
            if (item.Categories.Contains(category)) return false;
        foreach (var entry in interests.WantedItems)
            if (item.Definition.Id.Equals(entry.Id)) return true;
        foreach (var category in interests.WantedCategories)
            if (item.Categories.Contains(category)) return true;
        return false;
    }

    private static IConversation CreateFeedbackConversation(ShopSession shop, ShopVisit visit)
    {
        var data = visit.Data;
        var speaker = visit.DisplayName ?? (DialogueText)(data.Value<string>("buyerName") ?? "");
        var lines = (data["lines"] as JArray)?.Select(t => t.Value<string>()).Where(s => !string.IsNullOrEmpty(s)).ToArray()
                    ?? Array.Empty<string>();
        long refund = Math.Max(0L, data.Value<long>("refund"));
        bool compensation = data.Value<bool>("compensation");
        int repLoss = data.Value<int>("repLoss");
        string factionText = data.Value<string>("faction");
        var factionId = string.IsNullOrEmpty(factionText) ? default : ResourceId.Parse(factionText);

        return new Conversation("open", cursor =>
        {
            if (cursor == "open")
                return new DialogueLine(speaker, StoryVisit.Text("dialog_chem_feedback_returning"),
                    lines.Length > 0 ? "line/0" : "ask");
            if (cursor != null && cursor.StartsWith("line/", StringComparison.Ordinal) &&
                int.TryParse(cursor.Substring(5), NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) &&
                (uint)idx < (uint)lines.Length)
            {
                string next = idx + 1 < lines.Length ? "line/" + (idx + 1).ToString(CultureInfo.InvariantCulture) : "ask";
                return new DialogueLine(speaker, lines[idx], next);
            }
            if (cursor == "ask")
            {
                var choices = new[]
                {
                    new DialogueChoice(StoryVisit.Text("dialog_chem_feedback_choice_accept", refund), "accept_reply",
                        () => shop.Player.Get<IPlayerWallet>().Add(-refund), () => shop.Player.Get<IPlayerWallet>().Balance >= refund),
                    new DialogueChoice(StoryVisit.Text("dialog_chem_feedback_choice_refuse", repLoss), "refuse_reply",
                        () =>
                        {
                            if (factionId.Source != null) shop.Player.Get<PlayerReputation>().ForFaction(factionId).Change(repLoss);
                        })
                };
                return new DialogueLine(speaker,
                    StoryVisit.Text(compensation ? "dialog_chem_feedback_refund_compensation" : "dialog_chem_feedback_refund_only"),
                    choices: choices);
            }
            if (cursor == "accept_reply")
                return new DialogueLine(speaker, StoryVisit.Text("dialog_chem_feedback_good"), "goodbye");
            if (cursor == "goodbye")
                return new DialogueLine(speaker, StoryVisit.Text("dialog_chem_feedback_goodbye"));
            return new DialogueLine(speaker, StoryVisit.Text("dialog_chem_feedback_refuse_client"));
        }, allowsDismiss: false);
    }

    private static IConversation CreateReturningBuyerConversation(ShopSession shop, ShopVisit visit)
    {
        var data = visit.Data;
        var rng = GameplayRandom.Current;
        if (string.IsNullOrEmpty(data.Value<string>("openKey")))
        {
            var pool = data.Value<bool>("substance") ? ReturningSubstanceKeys : ReturningGeneralKeys;
            data["openKey"] = pool[rng.Next(pool.Length)];
            data["reactKey"] = data.Value<int>("euphoria") switch
            {
                2 => ReactionMildKeys[rng.Next(ReactionMildKeys.Length)],
                3 => ReactionStrongKeys[rng.Next(ReactionStrongKeys.Length)],
                >= 4 => ReactionExtremeKeys[rng.Next(ReactionExtremeKeys.Length)],
                _ => "dialog_reaction_good"
            };
            data["followKey"] = ReturningFollowupKeys[rng.Next(ReturningFollowupKeys.Length)];
        }

        var speaker = visit.DisplayName ?? (DialogueText)(data.Value<string>("buyerName") ?? "");
        string itemName = data.Value<string>("itemName") ?? "";
        if (!string.IsNullOrEmpty(data.Value<string>("wantedItem")) &&
            shop.Catalog.Results.Get(BuiltInFlows.Items).TryGet(ResourceId.Parse(data.Value<string>("wantedItem")), out var def))
            itemName = shop.Texts.ForSource(def.Id.Source).Bind(def.Id, "name", def.DefaultName ?? itemName).Value;

        string openKey = data.Value<string>("openKey");
        string reactKey = data.Value<string>("reactKey");
        string followKey = data.Value<string>("followKey");

        return new Conversation("1", cursor => cursor switch
        {
            "1" => new DialogueLine(speaker, StoryVisit.Text(openKey, itemName), "2"),
            "2" => new DialogueLine(speaker, StoryVisit.Text(reactKey), "3"),
            _ => new DialogueLine(speaker, StoryVisit.Text(followKey))
        }, allowsDismiss: true);
    }
}
