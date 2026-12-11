using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

/// <summary>One selectable bundle of items offered by a counter barter or free-reward visitor.</summary>
public sealed class CounterBarterBundle
{
    private readonly Action<ShopSession, List<IGameItem>> build;

    public CounterBarterBundle(Action<ShopSession, List<IGameItem>> build) =>
        this.build = build ?? throw new ArgumentNullException(nameof(build));

    public void Populate(ShopSession shop, List<IGameItem> items) => build(shop, items);
}

/// <summary>
/// Reusable persisted implementation of <see cref="ICounterBarter"/> matching vanilla <c>BarterOffer</c> semantics:
/// places the selected bundle physically on the front counter, swaps customer property when cycling sets,
/// plays placement reactions, settles via the trade tablet, and resumes accept/farewell lines across save/load.
/// </summary>
public sealed class CounterBarter : ICounterBarterOffer, ICounterItemObserver, ITradeConversation
{
    public const string DefaultStateKey = "probablystolen::component/counter_barter";

    private static readonly DialogueText DefaultAcceptReaction = new("Dialogue", "dialog_barter_accept") { Fallback = "That works." };
    private static readonly DialogueText DefaultRejectReaction = new("Dialogue", "dialog_barter_reject") { Fallback = "That's not what I asked." };

    private readonly ShopSession shop;
    private readonly ShopVisit visit;
    private ICounterBarterGoods boundGoods;
    private ICounterBarterGoods Goods => visit.TryGet<ICounterBarterGoods>(out var active) && ReferenceEquals(active, boundGoods)
        ? active : boundGoods = CounterBarterGoods.For(shop, visit);
    private readonly string stateKey;
    private readonly Func<string> prompt;
    private readonly DialogueText speaker;
    private readonly IReadOnlyList<CounterBarterBundle> bundles;
    private readonly IReadOnlyList<Predicate<IGameItem>> conditions;
    private readonly bool nearCenter;
    private readonly bool dismissOnComplete;
    private readonly DialogueText acceptedReaction;
    private readonly DialogueText rejectedReaction;
    private readonly Func<IReadOnlyList<DialogueText>> completionLines;
    private readonly Action<ShopSession, ShopVisit> onAccepted;
    private readonly ICounterItemObserver innerObserver;
    private readonly ITradeConversation innerConversation;

    private JObject state;
    private int version;
    private bool committing;
    private bool Active => visit.TryGet<ICounterBarter>(out var current) && ReferenceEquals(current, this);
    private IDisposable reactionPlaying;
    private IDisposable completionPlaying;

    public bool IsFreeReward { get; }
    public bool Introduced => State.Value<bool>("introduced");
    public bool Completed => State.Value<bool>("completed") || Introduced && Goods.Completed;
    public bool Pending => shop.CurrentVisit == visit && Active && Introduced && !Completed;
    public string Prompt => prompt() ?? "";
    public int OfferCount => bundles.Count;
    public int OfferIndex => bundles.Count == 0 ? 0 : NormalizeIndex(State.Value<int>("index"), bundles.Count);
    public int Version => unchecked(version + Goods.Version);

    public bool CanAccept => Pending && Goods.CanSettle && (IsFreeReward || TryCollectPayments(null));

    public bool AcceptsPayment(IGameItem item)
    {
        if (IsFreeReward || item == null || item.Lifecycle != ItemLifecycle.Alive || VisitTradeStock.Contains(shop.CurrentVisit, item) || !ShopGrid.CanLift(item))
            return false;
        for (int i = 0; i < conditions.Count; i++)
            if (conditions[i](item)) return true;
        return false;
    }

    public CounterBarter(
        ShopSession shop,
        ShopVisit visit,
        DialogueText speaker,
        Func<string> prompt,
        IReadOnlyList<CounterBarterBundle> bundles,
        IReadOnlyList<Predicate<IGameItem>> conditions = null,
        bool isFreeReward = false,
        bool nearCenter = false,
        bool dismissOnComplete = true,
        DialogueText acceptedReaction = null,
        DialogueText rejectedReaction = null,
        Func<IReadOnlyList<DialogueText>> completionLines = null,
        Action<ShopSession, ShopVisit> onAccepted = null,
        string stateKey = DefaultStateKey,
        ICounterItemObserver innerObserver = null,
        ITradeConversation innerConversation = null)
    {
        this.shop = shop ?? throw new ArgumentNullException(nameof(shop));
        this.visit = visit ?? throw new ArgumentNullException(nameof(visit));
        this.speaker = speaker;
        this.prompt = prompt ?? throw new ArgumentNullException(nameof(prompt));
        this.bundles = bundles ?? throw new ArgumentNullException(nameof(bundles));
        this.conditions = conditions ?? Array.Empty<Predicate<IGameItem>>();
        IsFreeReward = isFreeReward;
        this.nearCenter = nearCenter;
        this.dismissOnComplete = dismissOnComplete;
        this.acceptedReaction = acceptedReaction;
        this.rejectedReaction = rejectedReaction;
        this.completionLines = completionLines;
        this.onAccepted = onAccepted;
        this.stateKey = string.IsNullOrEmpty(stateKey) ? DefaultStateKey : stateKey;
        this.innerObserver = innerObserver;
        this.innerConversation = innerConversation;
    }

    private JObject State
    {
        get
        {
            if (state != null) return state;
            if (visit.Data[stateKey] is JObject existing) return state = existing;
            state = new JObject();
            visit.Data[stateKey] = state;
            return state;
        }
    }

    /// <summary>Attach this barter controller to the visit, preserving any pre-existing counter observer or trade conversation for fallback routes.</summary>
    public CounterBarter Attach()
    {
        visit.Set<ICounterBarter>(this);
        visit.Set<ICounterItemObserver>(this);
        visit.Set<ITradeConversation>(this);
        return this;
    }

    /// <summary>Place the initial bundle onto the front counter once the introduction completes. Safe against duplicate calls and reloads.</summary>
    public bool InstantiateOffer()
    {
        if (!Active || committing || shop.CurrentVisit != visit || bundles.Count == 0 || Completed) return false;
        if (Introduced) return true;
        if (!ShowSet(0)) return false;
        if (IsFreeReward) shop.Get<ShopCounterTrade>().RequestTradeTablet();
        return true;
    }

    public bool TryCycleOffer(int offset)
    {
        if (!Active || committing || !Pending || bundles.Count <= 1 || shop.CurrentVisit != visit || !shop.Get<ShopTravel>().TradingCounterOpen || !shop.Get<ShopCounterTrade>().CanDiscussTrade)
            return false;
        int next = NormalizeIndex((long)OfferIndex + offset, bundles.Count);
        return ShowSet(next);
    }

    public bool TryAccept()
    {
        if (!Active || committing || shop.CurrentVisit != visit) return false;
        committing = true;
        try { return shop.Get<ShopCounterTrade>().TrySettleCounterBarter(SelectPayments); }
        finally { committing = false; }
    }

    private IReadOnlyList<IGameItem> SelectPayments()
    {
        if (!Pending) return null;
        if (IsFreeReward) return Array.Empty<IGameItem>();
        var payments = new List<IGameItem>(conditions.Count);
        return TryCollectPayments(payments) ? payments : null;
    }

    public void OnCounterItem(ShopSession activeShop, ShopVisit activeVisit, IGameItem item)
    {
        if (!Active || !Introduced || Completed)
        {
            innerObserver?.OnCounterItem(activeShop, activeVisit, item);
            return;
        }
        if (item == null || activeVisit != visit || !activeShop.Counter.Contains(item) || VisitTradeStock.Contains(activeShop.CurrentVisit, item))
            return;
        activeShop.Get<ShopCounterTrade>().RequestTradeTablet();
        if (IsFreeReward) return;
        var reply = CanAccept ? (acceptedReaction ?? DefaultAcceptReaction) : (rejectedReaction ?? DefaultRejectReaction);
        if (reply == null) return;
        if (reactionPlaying != null)
        {
            reactionPlaying.Dispose();
            reactionPlaying = null;
        }
        if (activeShop.Get<DialogueSession>().IsActive) return;
        var model = new Conversation("0", _ => new DialogueLine(speaker, reply) { AllowsTrade = true }, allowsDismiss: true);
        reactionPlaying = activeShop.Get<DialogueSession>().Open(model, () => reactionPlaying = null);
    }

    /// <summary>Withdraw any pending customer barter offer and silence further barter handling on this visit.</summary>
    public void Cancel()
    {
        if (!Active || committing || shop.Get<ShopCounterTrade>().BarterSettling) return;
        reactionPlaying?.Dispose();
        reactionPlaying = null;
        completionPlaying?.Dispose();
        completionPlaying = null;
        State["completed"] = true;
        State.Remove("reply.index");
        version++;
        if (shop.CurrentVisit == visit) Goods.Withdraw();
    }

    private void PrepareCompletionReply()
    {
        if (!Introduced || State.Value<bool>("completed") || !Goods.Completed) return;
        State["completed"] = true;
        State["reply.index"] = 0;
        version++;
    }

    public void Accepted(ShopSession activeShop, TradeDirection direction)
    {
        if (!Active || !Introduced || !Goods.Completed || !committing && State.Value<bool>("completed"))
        {
            innerConversation?.Accepted(activeShop, direction);
            return;
        }
        reactionPlaying?.Dispose();
        reactionPlaying = null;
        if (activeShop.Get<DialogueSession>().IsActive && activeShop.Get<DialogueSession>().Current?.AllowsTrade == true)
            activeShop.Get<DialogueSession>().Close();
        completionPlaying?.Dispose();
        completionPlaying = null;
        PrepareCompletionReply();
        try { onAccepted?.Invoke(activeShop, visit); }
        finally { Resume(activeShop); }
    }

    public void Resume(ShopSession activeShop)
    {
        if (!Active || !Introduced)
        {
            innerConversation?.Resume(activeShop);
            return;
        }
        if (activeShop.CurrentVisit != visit || activeShop.Get<DialogueSession>().IsActive) return;
        PrepareCompletionReply();
        if (State["reply.index"] is not JToken token || token.Type != JTokenType.Integer)
        {
            innerConversation?.Resume(activeShop);
            return;
        }
        var lines = completionLines?.Invoke();
        if (lines == null || lines.Count == 0)
        {
            State.Remove("reply.index");
            if (dismissOnComplete) activeShop.TryDismissCustomer();
            return;
        }
        int start = Math.Clamp((int)token, 0, lines.Count - 1);
        var model = new Conversation(start.ToString(), key =>
        {
            int index = int.Parse(key);
            string next = index + 1 < lines.Count ? (index + 1).ToString() : null;
            return new DialogueLine(speaker, lines[index], next, () =>
            {
                if (next == null) State.Remove("reply.index");
                else State["reply.index"] = index + 1;
            }) { AllowsTrade = true };
        }, allowsDismiss: true);
        completionPlaying = activeShop.Get<DialogueSession>().Open(model, () =>
        {
            completionPlaying = null;
            State.Remove("reply.index");
            if (dismissOnComplete && activeShop.CurrentVisit == visit)
                activeShop.TryDismissCustomer();
        });
    }

    private bool ShowSet(int index)
    {
        var items = new List<IGameItem>();
        var goods = Goods;
        var priorSettlement = goods.Settlement;
        bool introduced = Introduced;
        int previousIndex = OfferIndex;
        bool installed = false;
        committing = true;
        try
        {
            bundles[index].Populate(shop, items);
            State["introduced"] = true;
            State["index"] = index;
            try { installed = goods.TryShow(items, nearCenter); }
            catch
            {
                // A display notification can fail after ownership has passed to the new settlement.
                installed = !ReferenceEquals(priorSettlement, goods.Settlement);
                throw;
            }
            return installed;
        }
        finally
        {
            committing = false;
            if (!installed)
            {
                State["introduced"] = introduced;
                State["index"] = previousIndex;
                foreach (var item in items)
                    if (item?.Lifecycle == ItemLifecycle.Alive && !item.IsHeld() && item.Components.Possession == null)
                        item.Destroy();
            }
        }
    }

    private bool TryCollectPayments(List<IGameItem> matched)
    {
        if (conditions.Count == 0) return false;
        var used = matched ?? new List<IGameItem>(conditions.Count);
        used.Clear();
        foreach (var condition in conditions)
        {
            IGameItem found = null;
            foreach (var placement in shop.Counter.Placed)
            {
                var candidate = placement.Item;
                if (candidate == null || candidate.Lifecycle != ItemLifecycle.Alive || VisitTradeStock.Contains(shop.CurrentVisit, candidate) || !ShopGrid.CanLift(candidate))
                    continue;
                if (ContainsRef(used, candidate)) continue;
                if (condition(candidate))
                {
                    found = candidate;
                    break;
                }
            }
            if (found == null)
            {
                used.Clear();
                return false;
            }
            used.Add(found);
        }
        return true;
    }

    private static bool ContainsRef(List<IGameItem> items, IGameItem target)
    {
        for (int i = 0; i < items.Count; i++)
            if (ReferenceEquals(items[i], target)) return true;
        return false;
    }

    private static int NormalizeIndex(long index, int count) => (int)((index % count + count) % count);
}
