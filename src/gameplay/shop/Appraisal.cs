using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using UnityEngine;

namespace ProbablyOverhaul.Shop;

/// <summary>Compose evidence back to front when the magnifier opens. Each mark can contribute independently.</summary>
public interface IInspectionLayers : IItemComponent
{
    void Compose(IInspectionLayerWriter layers);
}

/// <summary>Collects each attached evidence component once, in assembly order, when an inspection opens.</summary>
public static class ItemInspection
{
    public static bool HasLayers(IGameItem item)
    {
        foreach (var component in item.Components.Instances)
            if (component is IInspectionLayers) return true;
        return false;
    }

    public static IReadOnlyList<InspectionLayer> Compose(IGameItem item)
    {
        var drawing = new Drawing();
        foreach (var component in item.Components.Instances)
            if (component is IInspectionLayers layers) layers.Compose(drawing);
        // OrderBy is stable. Equal depths retain component and submission order.
        return drawing.Layers.OrderBy(layer => layer.Order).ToArray();
    }

    private sealed class Drawing : IInspectionLayerWriter
    {
        internal readonly List<InspectionLayer> Layers = new();
        public void Add(int order, ResourceId artwork, string text = null) => Layers.Add(new InspectionLayer(order,artwork,text));
        public void Add(int order, Sprite normal, Rect bounds, Sprite enlarged, Rect enlargedBounds, Color tint) =>
            Layers.Add(new InspectionLayer(order,normal,bounds,enlarged,enlargedBounds,tint));
    }
}

public interface IInspectionLayerWriter
{
    void Add(int order, Sprite normal, Rect normalBounds, Sprite enlarged, Rect enlargedBounds, Color tint);
    void Add(int order, ResourceId artwork, string text = null);
}

/// <summary>A single selection shared by the normal view and its magnified detail. Lower orders are drawn first.</summary>
public readonly struct InspectionLayer
{
    public int Order { get; }
    public ResourceId? Artwork { get; }
    public Sprite Normal { get; }
    public Rect Bounds { get; }
    public Sprite Enlarged { get; }
    public Rect EnlargedBounds { get; }
    public Color Tint { get; }
    public string Text { get; }

    internal InspectionLayer(int order, ResourceId artwork,string text) : this()
    { Order = order; Artwork = artwork; Text = text; }

    internal InspectionLayer(int order, Sprite normal, Rect bounds, Sprite enlarged, Rect enlargedBounds, Color tint) : this()
    { Order = order; Normal = normal; Bounds = bounds; Enlarged = enlarged; EnlargedBounds = enlargedBounds; Tint = tint; }
}

/// <summary>A reusable visual in inspection-canvas coordinates, for either view of the same evidence.</summary>
public sealed class InspectionGraphic : IContentDefinition
{
    public ResourceId Id { get; }
    public Action<RectTransform,bool,string> Draw { get; }
    public InspectionGraphic(ResourceId id, Action<RectTransform,bool,string> draw)
    {
        if (id.Kind != "inspection_layer") throw new ArgumentException("Expected an inspection layer ID.",nameof(id));
        Id = id;
        Draw = draw ?? throw new ArgumentNullException(nameof(draw));
    }
}

public interface IAppraisalValue : IItemComponent
{
    int TrueValue { get; }
    int Estimate { get; set; }
}

/// <summary>Categorizes a single entry in an itemized appraisal valuation breakdown.</summary>
public enum AppraisalBreakdownKind
{
    Adjustment,
    Fixed,
    Minimum
}

/// <summary>One read-only factor contributing to an item's <see cref="IAppraisalValue.TrueValue"/>.</summary>
public readonly struct AppraisalBreakdownEntry
{
    public string Key { get; }
    public int Amount { get; }
    public AppraisalBreakdownKind Kind { get; }

    public AppraisalBreakdownEntry(string key, int amount, AppraisalBreakdownKind kind = AppraisalBreakdownKind.Adjustment)
    {
        Key = key ?? string.Empty;
        Amount = amount;
        Kind = kind;
    }
}

/// <summary>Exposes itemized read-only valuation factors that resolve to <see cref="IAppraisalValue.TrueValue"/>.</summary>
public interface IAppraisalBreakdown : IItemComponent
{
    void WriteBreakdown(ICollection<AppraisalBreakdownEntry> entries);
}

/// <summary>Creates one detached commission item. Its components own all evidence, price and display state.</summary>
public sealed class AppraisalTypeDefinition : FunctionDefinition
{
    public int UnlockRank { get; }
    public DialogueText Name { get; set; }
    public ResourceId? Guide { get; set; }
    public HandlerSlot<Func<ItemLootContext, IGameItem>> Create { get; }
    public AppraisalTypeDefinition(ResourceId id,int unlockRank,Func<ItemLootContext,IGameItem> create) : base(id)
    {
        if (id.Kind != "appraisal_type" || unlockRank < 0) throw new ArgumentException("Invalid appraisal type.");
        UnlockRank = unlockRank;
        Create = DefineFunction(create, nameof(Create));
    }
}

public interface IAppraisalClient : IComponent
{
    /// <summary>Compute the quote shown before submission, without changing the visit.</summary>
    bool TryPreview(ShopSession shop, IGameItem item, int estimate, out AppraisalEstimatePreview preview)
    { preview = default; return false; }
    bool Submit(ShopSession shop,IGameItem item,int estimate);
    void ResumeReply(ShopSession shop);
}

public readonly struct AppraisalEstimatePreview
{
    public int Rank { get; }
    public int TrueValue { get; }
    public int Estimate { get; }
    public int Grade { get; }
    public bool Accepted { get; }
    public int FeeRatePercent { get; }
    public long BaseFee { get; }
    public long VariableFee { get; }
    public long TotalPayout { get; }
    public long MinAcceptedEstimate { get; }
    public long MaxAcceptedEstimate { get; }
    public long PerfectMinEstimate { get; }
    public long PerfectMaxEstimate { get; }
    public int ProgressDelta { get; }

    public AppraisalEstimatePreview(int rank, int trueValue, int estimate, int grade, bool accepted,
        int feeRatePercent, long baseFee, long variableFee, long minAccepted, long maxAccepted,
        long perfectMin, long perfectMax, int progressDelta)
    {
        Rank = rank;
        TrueValue = trueValue;
        Estimate = estimate;
        Grade = grade;
        Accepted = accepted;
        FeeRatePercent = feeRatePercent;
        BaseFee = baseFee;
        VariableFee = variableFee;
        TotalPayout = accepted ? baseFee + variableFee : 0;
        MinAcceptedEstimate = minAccepted;
        MaxAcceptedEstimate = maxAccepted;
        PerfectMinEstimate = perfectMin;
        PerfectMaxEstimate = perfectMax;
        ProgressDelta = progressDelta;
    }
}

public sealed class ShopAppraisal : IComponent
{
    private readonly ShopSession shop;
    internal ShopAppraisal(ShopSession shop) => this.shop = shop;

    internal void GiveOwnedItem(ResourceId id, ShopArea where) =>
        shop.RestoreItem(shop.ItemFactory.Create(id), where);

    public int Rank => AppraisalClient.Rank(shop);

    public int Progress => shop.Player.Get<StoryFlags>().Get<int>("appraisal.progress");

    public int ProgressTarget
    {
        get
        {
            int rank = Rank;
            if (rank >= 3) return 0;
            var policy = shop.Catalog.Results.Get(BuiltInFlows.AppraisalPolicies).TryGet(AppraisalPolicyDefinition.DefaultId, out var def) ? def : null;
            return policy != null && (uint)rank < (uint)policy.RankThresholds.Length
                ? policy.RankThresholds[rank]
                : (rank == 0 ? 100 : rank == 1 ? 150 : 250);
        }
    }

    public IReadOnlyList<(AppraisalTypeDefinition Type, bool Allowed, bool CanBlock)> GetCommissionTypes()
    {
        var unlocked = AppraisalGuild.Unlocked(shop);
        var result = new (AppraisalTypeDefinition, bool, bool)[unlocked.Length];
        for (int i = 0; i < unlocked.Length; i++)
        {
            var t = unlocked[i];
            result[i] = (t, !AppraisalGuild.Blocked(shop, t, unlocked), AppraisalGuild.CanBlock(shop, t, unlocked));
        }
        return result;
    }

    public bool TryPreviewEstimate(IGameItem item, int estimate, out AppraisalEstimatePreview preview)
    {
        preview = default;
        return shop.CurrentVisit?.TryGet<IAppraisalClient>(out var client) == true &&
            VisitTradeStock.Contains(shop.CurrentVisit, item) &&
            client.TryPreview(shop, item, estimate, out preview);
    }

    public bool TrySubmitEstimate(IGameItem item, int estimate) =>
        shop.CurrentVisit?.TryGet<IAppraisalClient>(out var client) == true && VisitTradeStock.Contains(shop.CurrentVisit, item) &&
        client.Submit(shop, item, estimate);
}

public readonly struct AppraisalPreviewContext
{
    public ShopSession Shop { get; }
    public IGameItem Item { get; }
    public int Estimate { get; }
    public AppraisalEstimatePreview DefaultPreview { get; }

    public AppraisalPreviewContext(ShopSession shop, IGameItem item, int estimate, AppraisalEstimatePreview defaultPreview)
    {
        Shop = shop;
        Item = item;
        Estimate = estimate;
        DefaultPreview = defaultPreview;
    }
}

public readonly struct AppraisalSubmittedContext
{
    public ShopSession Shop { get; }
    public ShopVisit Visit { get; }
    public IGameItem Item { get; }
    public AppraisalEstimatePreview Evaluation { get; }

    public AppraisalSubmittedContext(ShopSession shop, ShopVisit visit, IGameItem item, AppraisalEstimatePreview evaluation)
    {
        Shop = shop;
        Visit = visit;
        Item = item;
        Evaluation = evaluation;
    }
}

public sealed class AppraisalPolicyDefinition : FunctionDefinition
{
    public static readonly ResourceId DefaultId = ResourceId.Parse("ps::appraisal_policy/default");

    public int[][] FeeRates { get; } = {
        new[] {15,12,10,8,5}, new[] {18,15,12,10,0}, new[] {21,18,15,0,0}, new[] {25,21,0,0,0}
    };
    public int[][] ProgressDeltas { get; } = {
        new[] {10,7,5,4,3}, new[] {10,7,5,4,-3}, new[] {10,7,5,-3,-4}, new int[5]
    };
    public int[] BaseFees { get; } = { 20, 40, 60, 100 };
    public string[] QualityGrades { get; } = { "perfect", "excellent", "good", "mediocre", "awful" };
    public int[] RankThresholds { get; } = { 100, 150, 250 };

    public HandlerSlot<Func<AppraisalPreviewContext, AppraisalEstimatePreview>> PreviewHandler { get; }
    public HandlerSlot<Action<AppraisalSubmittedContext>> SubmittedHandler { get; }

    public AppraisalPolicyDefinition(ResourceId id) : base(id)
    {
        PreviewHandler = DefineFunction<Func<AppraisalPreviewContext, AppraisalEstimatePreview>>(
            static ctx => ctx.DefaultPreview, "appraisal/preview");
        SubmittedHandler = DefineFunction<Action<AppraisalSubmittedContext>>(
            static _ => { }, "appraisal/submitted");
    }
}

public sealed class AppraisalClient : IAppraisalClient
{
    private readonly ShopVisit owner;
    public AppraisalClient(ShopVisit owner) { this.owner = owner; }
    private static readonly int[][] defaultFees = {
        new[] {15,12,10,8,5},new[] {18,15,12,10,0},new[] {21,18,15,0,0},new[] {25,21,0,0,0}
    };
    private static readonly int[][] defaultProgress = {
        new[] {10,7,5,4,3},new[] {10,7,5,4,-3},new[] {10,7,5,-3,-4},new int[5]
    };
    private static readonly int[] defaultBaseFees = {20,40,60,100};
    private static readonly string[] defaultQuality = {"perfect","excellent","good","mediocre","awful"};
    private static AppraisalPolicyDefinition PolicyOf(ShopSession shop)
    {
        var results = shop?.Catalog?.Results;
        if (results == null) return null;
        return results.Get(BuiltInFlows.AppraisalPolicies).TryGet(AppraisalPolicyDefinition.DefaultId, out var policy) ? policy : null;
    }
    internal static int Rank(ShopSession shop) => Math.Clamp(shop.Player.Get<StoryFlags>().Get<int>("appraisal.rank"),0,3);

    public bool TryPreview(ShopSession shop, IGameItem item, int estimate, out AppraisalEstimatePreview preview)
    {
        preview = default;
        if (shop == null || item == null || shop.CurrentVisit != owner || !VisitTradeStock.Contains(shop.CurrentVisit, item) ||
            !item.TryGet<IAppraisalValue>(out var evidence)) return false;
        int trueValue = evidence.TrueValue;
        if (trueValue <= 0) return false;
        var policy = PolicyOf(shop);
        var fees = policy?.FeeRates ?? defaultFees;
        var progress = policy?.ProgressDeltas ?? defaultProgress;
        var baseFees = policy?.BaseFees ?? defaultBaseFees;
        int rank = Rank(shop);
        int patience = (int?)owner.Data["appraisal.impatience"] ?? 0;
        bool willLeave = patience + 49 >= 100;
        long P(int percent) => (long)trueValue * percent / 100;
        int grade = estimate >= P(95) && estimate <= P(105) ? 0 :
            estimate <= P(75) || estimate >= P(125) ? 4 : estimate <= P(85) || estimate >= P(115) ? 3 :
            estimate <= P(90) || estimate >= P(110) ? 2 : 1;
        int rate = fees[rank][grade];
        bool accepted = estimate >= P(50) && estimate <= P(150) && rate > 0 && patience < 100;
        long variableFee = accepted ? (long)estimate * rate / 100 : 0;
        int delta = progress[rank][grade];
        if (!accepted) delta = Math.Min(0, delta) - (willLeave && rank > 0 ? 5 : 0);
        delta = (int)Math.Round(delta * (delta > 0 ? shop.Get<RunOpening>().Difficulty?.AppraisalProgressGain ?? 1 : shop.Get<RunOpening>().Difficulty?.AppraisalProgressLoss ?? 1));
        int highestAcceptGrade = 4;
        while (highestAcceptGrade > 0 && fees[rank][highestAcceptGrade] <= 0) highestAcceptGrade--;
        long minAccept = P(50);
        long maxAccept = P(150);
        if (highestAcceptGrade == 1) { minAccept = Math.Max(minAccept, P(90) + 1); maxAccept = Math.Min(maxAccept, P(110) - 1); }
        else if (highestAcceptGrade == 2) { minAccept = Math.Max(minAccept, P(85) + 1); maxAccept = Math.Min(maxAccept, P(115) - 1); }
        else if (highestAcceptGrade == 3) { minAccept = Math.Max(minAccept, P(75) + 1); maxAccept = Math.Min(maxAccept, P(125) - 1); }
        preview = new AppraisalEstimatePreview(rank, trueValue, estimate, grade, accepted, rate, baseFees[rank], variableFee,
            minAccept, maxAccept, P(95), P(105), delta);
        if (policy != null) preview = policy.PreviewHandler.Value(new AppraisalPreviewContext(shop, item, estimate, preview));
        return true;
    }

    public bool Submit(ShopSession shop,IGameItem item,int estimate)
    {
        if (!TryPreview(shop, item, estimate, out var evaluation) || !item.TryGet<IAppraisalValue>(out var evidence)) return false;
        var policy = PolicyOf(shop);
        var quality = policy?.QualityGrades ?? defaultQuality;
        int trueValue = evaluation.TrueValue;
        int rank = evaluation.Rank;
        int grade = evaluation.Grade;
        int rate = evaluation.FeeRatePercent;
        var flags = shop.Player.Get<StoryFlags>();
        int patience = (int?)owner.Data["appraisal.impatience"] ?? 0;
        evidence.Estimate = estimate;
        string T(string table,string key,params object[] args) => string.Format(shop.Text(table,key),args);
        bool accepted = evaluation.Accepted;
        bool leaving;
        string[] response;
        if (!accepted)
        {
            owner.Data["appraisal.impatience"] = patience + 49;
            leaving = patience + 49 >= 100;
            response = leaving ? new[]{"appraisal_patience_1","appraisal_patience_2"} :
                new[]{"appraisal_too_high_1",estimate < trueValue ? "appraisal_too_low_2" : "appraisal_too_high_2"};
        }
        else
        {
            long variableFee = evaluation.VariableFee;
            long accuracy = 100-(long)Math.Round(Math.Abs((decimal)estimate-trueValue)*100/trueValue);
            string body = T("Mechanic","appraisal_slip_title",T("Mechanic","appraisal_quality_"+quality[grade]))+" ("+accuracy+"%)\n"+
                T("UI","ui_appraisal_estimate",estimate)+"\n"+T("UI","ui_appraisal_true_value",trueValue)+"\n\n"+
                T("Mechanic","appraisal_slip_body",variableFee,rate,evaluation.BaseFee);
            shop.Get<ShopDocuments>().IssueDocument(IssuedDocuments.GeneralSlip,T("Mechanic","appraisal_slip_name"),body);
            item.Destroy();
            shop.Player.Get<IPlayerWallet>().Add(evaluation.TotalPayout);
            leaving = !VisitTradeStock.Items(shop.CurrentVisit).Any();
            response = grade switch {
                0 => new[]{"appraisal_accept_perfect_1","appraisal_accept_thanks"}, 1 => new[]{"appraisal_accept_great","appraisal_accept_thanks"},
                2 => new[]{"appraisal_accept_good","appraisal_accept_thanks"},
                _ => new[]{grade == 3 ? "appraisal_accept_about_right" : "appraisal_accept_hmm",
                    grade == 3 ? (estimate < trueValue ? "appraisal_accept_bit_lower" : "appraisal_accept_bit_higher") :
                    (estimate < trueValue ? "appraisal_accept_lower" : "appraisal_accept_higher"),"appraisal_accept_thanks"}
            };
        }
        if (rank < 3 && !flags.Get<bool>("appraisal.declined") && flags.Get<int>("appraisal.promotionDay")==0)
        {
            int cap = policy != null && (uint)rank < (uint)policy.RankThresholds.Length
                ? policy.RankThresholds[rank]
                : (rank == 0 ? 100 : rank == 1 ? 150 : 250);
            int next=Math.Clamp(flags.Get<int>("appraisal.progress")+evaluation.ProgressDelta,0,cap);
            flags.Set("appraisal.progress",next);
            if (next==cap) flags.Set("appraisal.promotionDay",shop.Day+1);
        }
        policy?.SubmittedHandler.Value(new AppraisalSubmittedContext(shop, owner, item, evaluation));
        var replies = (JArray)(owner.Data["appraisal.replies"] ??= new JArray());
        replies.Add(new JObject { ["lines"]=new JArray(response), ["leaving"]=leaving });
        ResumeReply(shop);
        return true;
    }

    public void ResumeReply(ShopSession shop)
    {
        if (owner != shop.CurrentVisit || shop.Get<DialogueSession>().IsActive ||
            owner.Data["appraisal.replies"] is not JArray replies || replies.First is not JObject reply) return;
        var lines = (JArray)reply["lines"];
        var speaker = shop.CurrentCustomerName;
        var conversation = new Conversation("0", key =>
        {
            int line = int.Parse(key);
            reply["cursor"] = key;
            return new DialogueLine(speaker,new DialogueText("Mechanic",(string)lines[line]),
                line+1 < lines.Count ? (line+1).ToString() : null);
        }) { Cursor = (string)reply["cursor"] };
        shop.Get<DialogueSession>().Open(conversation, () =>
        {
            reply.Remove();
            if (replies.Count == 0) owner.Data.Remove("appraisal.replies");
            if (reply.Value<bool>("leaving") && shop.CurrentVisit == owner) shop.TryDismissCustomer();
        });
    }
}
