using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Gameplay;

/// <summary>Self-contained inspection check unit owning its label, overlay asset layers, validation rule and evidence summary.</summary>
public sealed class ItemAppraisalOption
{
    private sealed class LayerCollector : IInspectionLayerWriter
    {
        internal readonly List<InspectionLayer> Items = new();
        public void Add(int order, UnityEngine.Sprite normal, UnityEngine.Rect normalBounds, UnityEngine.Sprite enlarged, UnityEngine.Rect enlargedBounds, UnityEngine.Color tint) =>
            Items.Add(new InspectionLayer(order, normal, normalBounds, enlarged, enlargedBounds, tint));
        public void Add(int order, ResourceId artwork, string text = null) =>
            Items.Add(new InspectionLayer(order, artwork, text));
    }

    public string Id { get; }
    public DialogueText Label { get; }
    public int Order { get; }
    public ResourceId? Artwork { get; }
    public string FailureState { get; }
    public Func<IGameItem, bool> CheckProblem { get; }
    public Action<IGameItem, IInspectionLayerWriter> Compose { get; }
    public Func<IGameItem, string> ReadEvidence { get; }

    public ItemAppraisalOption(string id, DialogueText label)
        : this(id, label, null, null, null, null, 0, null) { }

    public ItemAppraisalOption(
        string id,
        DialogueText label,
        Func<IGameItem, bool> checkProblem = null,
        Action<IGameItem, IInspectionLayerWriter> compose = null,
        Func<IGameItem, string> readEvidence = null,
        ResourceId? artwork = null,
        int order = 0,
        string failureState = null)
    {
        if (artwork.HasValue && artwork.Value.Kind != "inspection_layer")
            throw new ArgumentException("Expected an inspection_layer resource ID.", nameof(artwork));
        Id = id ?? throw new ArgumentNullException(nameof(id));
        Label = label ?? throw new ArgumentNullException(nameof(label));
        CheckProblem = checkProblem;
        Compose = compose;
        ReadEvidence = readEvidence;
        Artwork = artwork;
        Order = order;
        FailureState = failureState;
    }

    public bool EvaluateProblem(IGameItem item) => item != null && (CheckProblem?.Invoke(item) ?? false);

    public void ComposeLayers(IGameItem item, IInspectionLayerWriter layers)
    {
        if (item == null || layers == null) return;
        if (Compose != null)
        {
            Compose(item, layers);
            return;
        }
        if (Artwork.HasValue)
            layers.Add(Order, Artwork.Value, ReadEvidence?.Invoke(item));
    }

    /// <summary>Collect the ordered overlay layers and material RIDs supplied by this option for <paramref name="item"/>.</summary>
    public IReadOnlyList<InspectionLayer> CollectLayers(IGameItem item)
    {
        if (item == null) return Array.Empty<InspectionLayer>();
        var collector = new LayerCollector();
        ComposeLayers(item, collector);
        return collector.Items.Count == 0 ? Array.Empty<InspectionLayer>() : Array.AsReadOnly(collector.Items.ToArray());
    }

    /// <summary>Read human-visible forensic evidence held by this option for <paramref name="item"/>.</summary>
    public string Describe(IGameItem item)
    {
        if (item == null) return null;
        if (ReadEvidence?.Invoke(item) is { Length: > 0 } reading) return reading;
        var layers = CollectLayers(item);
        if (layers.Count == 0) return null;
        System.Text.StringBuilder text = null;
        for (int i = 0; i < layers.Count; i++)
        {
            if (string.IsNullOrEmpty(layers[i].Text)) continue;
            text ??= new System.Text.StringBuilder();
            if (text.Length != 0) text.Append(", ");
            text.Append(layers[i].Text);
        }
        return text?.ToString();
    }

    public ItemAppraisalOption WithCheck(Func<IGameItem, bool> checkProblem, string failureState = null) =>
        new(Id, Label, checkProblem, Compose, ReadEvidence, Artwork, Order, failureState ?? FailureState);

    public ItemAppraisalOption WithLayers(Action<IGameItem, IInspectionLayerWriter> compose) =>
        new(Id, Label, CheckProblem, compose, ReadEvidence, Artwork, Order, FailureState);

    public ItemAppraisalOption WithArtwork(ResourceId artwork, int? order = null) =>
        new(Id, Label, CheckProblem, Compose, ReadEvidence, artwork, order ?? Order, FailureState);

    public ItemAppraisalOption WithEvidence(Func<IGameItem, string> readEvidence) =>
        new(Id, Label, CheckProblem, Compose, readEvidence, Artwork, Order, FailureState);

    public static ItemAppraisalOption Issue(string id, Func<IGameItem, bool> checkProblem = null,
        Action<IGameItem, IInspectionLayerWriter> compose = null, Func<IGameItem, string> readEvidence = null,
        ResourceId? artwork = null, int order = 0, string failureState = null) =>
        new(id, new DialogueText("UI", "inspection_" + id + "_issues"), checkProblem, compose, readEvidence, artwork, order, failureState);

    internal static IReadOnlyList<ItemAppraisalOption> Issues(params string[] ids) =>
        Array.AsReadOnly(Array.ConvertAll(ids, id => new ItemAppraisalOption(id, new DialogueText("UI", "inspection_" + id + "_issues"))));
}

/// <summary>Editable inspection profile associating base layers and <see cref="ItemAppraisalOption"/> slots with one target ID.</summary>
public sealed class AppraisalProfile
{
    private readonly List<Action<IGameItem, IInspectionLayerWriter>> baseLayers = new();
    private readonly List<ItemAppraisalOption> options = new();
    private bool frozen;
    private AppraisalProfileSnapshot snapshot;

    public ResourceId Target { get; }
    public IReadOnlyList<ItemAppraisalOption> Options => frozen ? snapshot.Options : options;

    internal AppraisalProfile(ResourceId target) => Target = target;

    private void RequireEditable()
    {
        if (frozen) throw new InvalidOperationException("Appraisal profile has already closed: " + Target);
    }

    public AppraisalProfile AddBaseLayer(int order, ResourceId artwork, Func<IGameItem, string> text = null)
    {
        if (artwork.Kind != "inspection_layer") throw new ArgumentException("Expected an inspection_layer ID.", nameof(artwork));
        return AddBaseLayer((item, layers) => layers.Add(order, artwork, text?.Invoke(item)));
    }

    public AppraisalProfile AddBaseLayer(Action<IGameItem, IInspectionLayerWriter> draw)
    {
        RequireEditable();
        baseLayers.Add(draw ?? throw new ArgumentNullException(nameof(draw)));
        return this;
    }

    public AppraisalProfile ClearBaseLayers()
    {
        RequireEditable();
        baseLayers.Clear();
        return this;
    }

    public AppraisalProfile Add(ItemAppraisalOption option)
    {
        RequireEditable();
        if (option == null) throw new ArgumentNullException(nameof(option));
        options.Add(option);
        return this;
    }

    public AppraisalProfile Insert(int index, ItemAppraisalOption option)
    {
        RequireEditable();
        if (option == null) throw new ArgumentNullException(nameof(option));
        options.Insert(index, option);
        return this;
    }

    /// <summary>Replace the existing option matching <see cref="ItemAppraisalOption.Id"/>, or append if absent.</summary>
    public AppraisalProfile Replace(ItemAppraisalOption option)
    {
        RequireEditable();
        if (option == null) throw new ArgumentNullException(nameof(option));
        for (int i = 0; i < options.Count; i++)
            if (string.Equals(options[i].Id, option.Id, StringComparison.Ordinal))
            {
                options[i] = option;
                return this;
            }
        options.Add(option);
        return this;
    }

    public AppraisalProfile Edit(string optionId, Func<ItemAppraisalOption, ItemAppraisalOption> edit)
    {
        RequireEditable();
        if (edit == null) throw new ArgumentNullException(nameof(edit));
        for (int i = 0; i < options.Count; i++)
            if (string.Equals(options[i].Id, optionId, StringComparison.Ordinal))
            {
                options[i] = edit(options[i]) ?? throw new InvalidOperationException("Edited option cannot be null.");
                return this;
            }
        throw new KeyNotFoundException("Appraisal option not found on " + Target + ": " + optionId);
    }

    public bool Remove(string optionId)
    {
        RequireEditable();
        for (int i = 0; i < options.Count; i++)
            if (string.Equals(options[i].Id, optionId, StringComparison.Ordinal))
            {
                options.RemoveAt(i);
                return true;
            }
        return false;
    }

    public ItemAppraisalOption Find(string optionId)
    {
        for (int i = 0; i < options.Count; i++)
            if (string.Equals(options[i].Id, optionId, StringComparison.Ordinal))
                return options[i];
        return null;
    }

    internal AppraisalProfileSnapshot Freeze()
    {
        if (!frozen)
        {
            snapshot = new AppraisalProfileSnapshot(Target, baseLayers.ToArray(), Array.AsReadOnly(options.ToArray()));
            frozen = true;
        }
        return snapshot;
    }
}

/// <summary>Frozen runtime appraisal layout published by <see cref="BuiltInFlows.AppraisalProfiles"/>.</summary>
public sealed class AppraisalProfileSnapshot
{
    private readonly Action<IGameItem, IInspectionLayerWriter>[] baseLayers;

    public ResourceId Target { get; }
    public IReadOnlyList<ItemAppraisalOption> Options { get; }

    internal AppraisalProfileSnapshot(ResourceId target, Action<IGameItem, IInspectionLayerWriter>[] baseLayers,
        IReadOnlyList<ItemAppraisalOption> options)
    {
        Target = target;
        this.baseLayers = baseLayers;
        Options = options;
    }

    public void ComposeBaseLayers(IGameItem item, IInspectionLayerWriter layers)
    {
        if (item == null || layers == null) return;
        for (int i = 0; i < baseLayers.Length; i++) baseLayers[i](item, layers);
    }
}

public sealed class AppraisalProfileWriter : ContentContext
{
    private readonly Dictionary<ResourceId, AppraisalProfile> entries;
    internal AppraisalProfileWriter(ContentContext scope, Dictionary<ResourceId, AppraisalProfile> entries)
        : base(scope) => this.entries = entries;

    public AppraisalProfile Define(ResourceId target, Action<AppraisalProfile> configure = null)
    {
        RequireActive();
        var profile = new AppraisalProfile(target);
        entries[target] = profile;
        configure?.Invoke(profile);
        Record(target, target, "AppraisalProfile");
        return profile;
    }

    public AppraisalProfile GetOrCreate(ResourceId target, Action<AppraisalProfile> configure = null)
    {
        RequireActive();
        if (!entries.TryGetValue(target, out var profile))
            entries[target] = profile = new AppraisalProfile(target);
        configure?.Invoke(profile);
        Record(target, target, "AppraisalProfile");
        return profile;
    }

    public bool TryGet(ResourceId target, out AppraisalProfile profile)
    {
        RequireActive();
        return entries.TryGetValue(target, out profile);
    }

    public AppraisalProfile Edit(ResourceId target, Action<AppraisalProfile> edit)
    {
        RequireActive();
        if (edit == null) throw new ArgumentNullException(nameof(edit));
        if (!entries.TryGetValue(target, out var profile))
            throw new KeyNotFoundException("Unknown appraisal profile: " + target);
        edit(profile);
        Record(target, target, "AppraisalProfile");
        return profile;
    }
}

public sealed class PublishedAppraisalProfiles
{
    private readonly ReadOnlyDictionary<ResourceId, AppraisalProfileSnapshot> profiles;
    internal PublishedAppraisalProfiles(Dictionary<ResourceId, AppraisalProfileSnapshot> profiles) =>
        this.profiles = new ReadOnlyDictionary<ResourceId, AppraisalProfileSnapshot>(profiles);

    public bool TryGet(ResourceId target, out AppraisalProfileSnapshot profile) => profiles.TryGetValue(target, out profile);
    public AppraisalProfileSnapshot this[ResourceId target] => profiles[target];
}

public enum AppraisalResult { Unavailable, Confirmed, Rejected, Denied }

public interface IItemAppraisal : IItemComponent
{
    string ActualState { get; }
    string ClaimedState { get; }
    IReadOnlyList<ItemAppraisalOption> Options { get; }
    /// <summary>Inspectable issues for this item. Each option owns its rule, overlay artwork and readout.</summary>
    IReadOnlyList<ItemAppraisalOption> InspectionItems { get; }
    bool HasProblem(ItemAppraisalOption option);
    bool MayChallenge(ShopSession shop);
    AppraisalResult Challenge(ShopSession shop, ItemAppraisalOption option);
}

/// <summary>Authenticity claimed by the label, option-owned physical evidence and trade consequences for this instance.</summary>
public abstract class ItemAppraisal : ItemComponent, IItemAppraisal, IInspectionLayers
{
    private static readonly ItemAppraisalOption genuine = new("genuine", new DialogueText("UI", "inspection_genuine"));
    private static readonly IReadOnlyList<ItemAppraisalOption> affirm = Array.AsReadOnly(new[] { genuine });

    private AppraisalProfileSnapshot profile;
    private List<ItemAppraisalOption> customOptions;
    private IReadOnlyList<ItemAppraisalOption> cachedOptions;
    protected bool HasProfile => profile != null;

    public abstract string ActualState { get; }
    public abstract string ClaimedState { get; }
    public bool Confronted { get; protected set; }

    protected virtual IReadOnlyList<ItemAppraisalOption> DefaultInspectionItems => Array.Empty<ItemAppraisalOption>();

    public virtual IReadOnlyList<ItemAppraisalOption> InspectionItems =>
        cachedOptions ??= (customOptions != null ? Array.AsReadOnly(customOptions.ToArray()) :
            profile?.Options ?? DefaultInspectionItems);

    public void UseProfile(AppraisalProfileSnapshot snapshot)
    {
        profile = snapshot;
        if (customOptions == null) cachedOptions = null;
    }

    public void AddOption(ItemAppraisalOption option)
    {
        if (option == null) throw new ArgumentNullException(nameof(option));
        var list = EnsureCustomOptions();
        list.Add(option);
        cachedOptions = null;
    }

    public void ReplaceOption(ItemAppraisalOption option)
    {
        if (option == null) throw new ArgumentNullException(nameof(option));
        var list = EnsureCustomOptions();
        for (int i = 0; i < list.Count; i++)
            if (string.Equals(list[i].Id, option.Id, StringComparison.Ordinal))
            {
                list[i] = option;
                cachedOptions = null;
                return;
            }
        list.Add(option);
        cachedOptions = null;
    }

    public bool RemoveOption(string optionId)
    {
        var list = EnsureCustomOptions();
        for (int i = 0; i < list.Count; i++)
            if (string.Equals(list[i].Id, optionId, StringComparison.Ordinal))
            {
                list.RemoveAt(i);
                cachedOptions = null;
                return true;
            }
        return false;
    }

    private List<ItemAppraisalOption> EnsureCustomOptions() =>
        customOptions ??= new List<ItemAppraisalOption>(profile?.Options ?? DefaultInspectionItems);

    public virtual bool HasProblem(ItemAppraisalOption option) =>
        option != null && Owner != null && option.EvaluateProblem(Owner);

    protected bool TryFindFailingOption(out ItemAppraisalOption failing)
    {
        var items = InspectionItems;
        for (int i = 0; i < items.Count; i++)
            if (HasProblem(items[i]))
            {
                failing = items[i];
                return true;
            }
        failing = null;
        return false;
    }

    public virtual void Compose(IInspectionLayerWriter layers)
    {
        if (Owner == null || layers == null) return;
        profile?.ComposeBaseLayers(Owner, layers);
        ComposeBaseLayers(layers);
        var items = InspectionItems;
        for (int i = 0; i < items.Count; i++)
            items[i].ComposeLayers(Owner, layers);
        ComposeAdditionalLayers(layers);
    }

    protected virtual void ComposeBaseLayers(IInspectionLayerWriter layers) { }
    protected virtual void ComposeAdditionalLayers(IInspectionLayerWriter layers) { }

    protected abstract void Reveal();
    protected virtual bool CanAffirm => true;
    public IReadOnlyList<ItemAppraisalOption> Options => ClaimedState == "genuine" ? InspectionItems :
        ClaimedState != null && CanAffirm ? affirm : Array.Empty<ItemAppraisalOption>();
    public bool MayChallenge(ShopSession shop) => !Confronted && Options.Count != 0 && shop != null &&
        shop.Get<ShopTravel>().TradingCounterOpen && shop.Get<ShopCounterTrade>().CanDiscussTrade && VisitTradeStock.Contains(shop.CurrentVisit, Owner);

    protected virtual string CorrectChallengeLine => "ins_cig_confront_correct";
    protected virtual string DiscountLine => "ins_cig_confront_lower_price";
    protected virtual bool ResolveOnLastLine => false;
    protected virtual Conversation CreateResponse(ShopSession shop, bool dispute, bool correct, Action resolve)
    {
        string first = dispute ? correct ? CorrectChallengeLine : "ins_cig_confront_wrong" : "ins_cig_talk_genuine";
        string next = dispute ? correct ? DiscountLine : null : correct ? "ins_cig_talk_thanks" : "ins_cig_talk_genuine_deny";
        var speaker = shop.CurrentCustomerName;
        return new Conversation("claim", key =>
        {
            bool opening = key == "claim";
            bool playerSpeaks = opening && !dispute;
            string following = opening && next != null ? "reply" : null;
            return new DialogueLine(playerSpeaks ? null : speaker, new DialogueText("Mechanic", opening ? first : next),
                following, ResolveOnLastLine && following == null ? resolve : null)
            {
                Position = playerSpeaks ? DialogueSpeakerPosition.Player : DialogueSpeakerPosition.Customer,
                Enter = !ResolveOnLastLine && opening ? resolve : null
            };
        });
    }

    public AppraisalResult Challenge(ShopSession shop, ItemAppraisalOption option)
    {
        if (!MayChallenge(shop)) return AppraisalResult.Unavailable;
        bool offered = false;
        foreach (var candidate in Options) if (ReferenceEquals(candidate, option)) { offered = true; break; }
        if (!offered) return AppraisalResult.Unavailable;

        var visit = shop.CurrentVisit;
        bool dispute = !ReferenceEquals(option, genuine);
        bool correct = dispute ? HasProblem(option) : ActualState == "genuine";
        var response = CreateResponse(shop, dispute, correct, Apply);
        if (shop.Get<DialogueSession>().IsActive) shop.Get<DialogueSession>().Close();
        shop.Get<DialogueSession>().Open(response);
        return correct ? AppraisalResult.Confirmed : dispute ? AppraisalResult.Rejected : AppraisalResult.Denied;

        void Apply()
        {
            if (shop.CurrentVisit != visit || !VisitTradeStock.Contains(shop.CurrentVisit, Owner)) return;
            if (correct)
            {
                Confronted = true;
                Reveal();
                VisitTradeStock.Find(shop.CurrentVisit)?.TryConsign(Owner, Trading.TradeValue.Of(Owner), applyMarket: true, adjustmentPercent: -15, adjustmentReason: Trading.TradePriceReasons.InspectionId);
            }
            if (dispute == correct) return;
            var standing = visit.TryGet<ICustomerFaction>(out var affiliation) ? affiliation.GetStanding(shop.Player) :
                shop.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Lower);
            standing?.Change(correct ? 2 : -2);
        }
    }

    internal static FlowOrdering DefineFlow(RegistrationPlan plan) =>
        plan.Define(BuiltInFlows.AppraisalProfiles, static () => new ProfileCatalogue());

    private sealed class ProfileCatalogue : IContentFlowHandler<AppraisalProfileWriter, PublishedAppraisalProfiles>
    {
        private readonly Dictionary<ResourceId, AppraisalProfile> entries = new();
        public AppraisalProfileWriter OpenWriter(ContentContext context) => new(context, entries);
        public PublishedAppraisalProfiles Complete()
        {
            var frozen = new Dictionary<ResourceId, AppraisalProfileSnapshot>(entries.Count);
            foreach (var pair in entries) frozen[pair.Key] = pair.Value.Freeze();
            return new PublishedAppraisalProfiles(frozen);
        }
    }
}

/// <summary>Generic slot-driven appraisal host for items defined through <see cref="BuiltInFlows.AppraisalProfiles"/> without subclassing.</summary>
public sealed class ConfigurableItemAppraisal : ItemAppraisal, IItemStateComponent
{
    private readonly Action<IGameItem, string> onReveal;
    private readonly bool canAffirm;
    private string claimed;

    public ConfigurableItemAppraisal(AppraisalProfileSnapshot profile, string claimedState = "genuine",
        bool canAffirm = true, Action<IGameItem, string> onReveal = null)
    {
        if (profile != null) UseProfile(profile);
        claimed = claimedState;
        this.canAffirm = canAffirm;
        this.onReveal = onReveal;
    }

    public override string ActualState => TryFindFailingOption(out var bad) ? bad.FailureState ?? "counterfeit" : "genuine";
    public override string ClaimedState => claimed;
    protected override bool CanAffirm => canAffirm;

    public void SetClaimedState(string state)
    {
        if (string.Equals(claimed, state, StringComparison.Ordinal)) return;
        claimed = state;
        MarkDataChanged();
    }

    protected override void Reveal()
    {
        claimed = ActualState;
        onReveal?.Invoke(Owner, claimed);
        MarkDataChanged();
    }

    public string StateKey => "ps::component/configurable_appraisal";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["claimed"] = claimed, ["confronted"] = Confronted };
    public void ReadData(JObject data, int version)
    {
        if (version != 1) throw new ArgumentException("Invalid configurable appraisal state.");
        Confronted = data.Value<bool>("confronted");
        claimed = data.Value<string>("claimed");
        MarkDataChanged();
    }
}
