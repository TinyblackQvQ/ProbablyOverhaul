using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>A nightly janitorial exchange. Conditions match distinct physical items in the trash in order.
/// Stage detached rewards in the supplied collection. Rewards enter the trash after cleanup.</summary>
public sealed class UndergroundExchangeOffer : IContentDefinition
{
    public static readonly ContentFlow<DefinitionWriter<UndergroundExchangeOffer>, IReadOnlyList<UndergroundExchangeOffer>>
        Definitions = new(new ResourceId("ps","flow","underground_exchange"));
    internal static FlowOrdering DefineFlow(RegistrationPlan plan) => plan.DefineDefinitions(Definitions);
    public ResourceId Id { get; }
    public int Priority { get; }
    public bool Promotional { get; }
    public TextRef Description { get; }
    public IReadOnlyList<Predicate<IGameItem>> Conditions { get; }
    public IReadOnlyList<ResourceId?> RequiredItemIds { get; }
    public Action<ShopSession,IReadOnlyList<IGameItem>,ICollection<IGameItem>> Reward { get; }
    public double MarketReputation { get; }
    public UndergroundExchangeOffer(ResourceId id, int priority, bool promotional, TextRef description, IEnumerable<Predicate<IGameItem>> conditions,
        Action<ShopSession,IReadOnlyList<IGameItem>,ICollection<IGameItem>> reward, double marketReputation = 0,
        IEnumerable<ResourceId?> requiredItemIds = null)
    {
        if (id.Kind != "exchange_offer") throw new ArgumentException("Expected an exchange offer ID.",nameof(id));
        Id = id; Priority = priority; Promotional = promotional;
        Description = description ?? throw new ArgumentNullException(nameof(description));
        Conditions = Array.AsReadOnly(conditions.ToArray());
        if (Conditions.Count == 0 || Conditions.Any(p => p == null)) throw new ArgumentException("Specify at least one item condition.", nameof(conditions));
        if (requiredItemIds != null)
        {
            var ids = requiredItemIds.ToArray();
            if (ids.Length != Conditions.Count) throw new ArgumentException("Required item ID count must match condition count.", nameof(requiredItemIds));
            RequiredItemIds = Array.AsReadOnly(ids);
        }
        else
        {
            RequiredItemIds = Array.AsReadOnly(new ResourceId?[Conditions.Count]);
        }
        Reward = reward ?? throw new ArgumentNullException(nameof(reward)); MarketReputation = marketReputation;
    }
}

internal sealed class UndergroundExchange : IHostStateComponent, IHostComponentLifetime
{
    private readonly UndergroundExchangeOffer[] ordered, promotional;
    private readonly IReadOnlyDictionary<ResourceId, string> keycardLocks;
    private readonly ShopSession shop;
    private readonly IDisposable nights;
    private readonly TextRef permanentHeading, weeklyHeading;
    private readonly HashSet<ResourceId> featured = new();
    public bool Unlocked { get; set; }
    internal bool IsFeatured(ResourceId id) => featured.Contains(id);
    private int lastNight;
    private UndergroundExchange(ShopSession shop, UndergroundExchangeOffer[] offers, IReadOnlyDictionary<ResourceId, string> keycardLocks,
        TextRef regular, TextRef weekly, TextRef rotationReport)
    {
        this.shop = shop;
        this.keycardLocks = keycardLocks;
        ordered = offers; promotional = offers.Where(o => o.Promotional).ToArray();
        permanentHeading = regular; weeklyHeading = weekly;
        Rotate();
        nights = shop.NightCompleted.Subscribe(night =>
        {
            if (night.Day % 7 != 0) return;
            Rotate();
            if (Unlocked && featured.Count != 0) shop.Get<ShopNightServices>().AddNightReportLine(rotationReport);
        });
    }
    public void OnRemoved() => nights.Dispose();
    internal static void Configure(RegistrationPlan plan)
    {
        ExchangeGoods.Configure(plan);
        plan.OnRegister(BuiltInFlows.NightServices, (w, results) =>
        {
            var all = results.Get(UndergroundExchangeOffer.Definitions).OrderByDescending(o => o.Priority).ToArray();
            var lockMap = new Dictionary<ResourceId, string>();
            foreach (var mapping in results.Get(BuiltInFlows.KeycardLockMappings))
                if (mapping.LockType != null && !string.IsNullOrEmpty(mapping.LockType.Id))
                    lockMap[mapping.CardItemId] = mapping.LockType.Id;
            foreach (var program in results.Get(BuiltInFlows.KeycardPrograms))
                if (program.Access != null && !string.IsNullOrEmpty(program.Access.Id) && !lockMap.ContainsKey(program.TargetKeycardId))
                    lockMap[program.TargetKeycardId] = program.Access.Id;
            var id = StockItem.Item("exchange_directive");
            TextRef regular = w.Texts.Bind(id,"regular"), weekly = w.Texts.Bind(id,"weekly");
            var rotationReport = w.Texts.Bind(new ResourceId("ps","night_report","exchange"), "promotions");
            w.OnShopCreated(s => s.Set(new UndergroundExchange(s, all, lockMap, regular, weekly, rotationReport)));
        });
    }
    private void Rotate()
    {
        featured.Clear();
        var candidates = promotional.ToList();
        while (featured.Count < 3 && candidates.Count > 0)
        {
            int i = GameplayRandom.Current.Next(candidates.Count);
            featured.Add(candidates[i].Id); candidates.RemoveAt(i);
        }
    }
    internal IEnumerable<string> AdditionalLines()
    {
        foreach (bool promotion in new[]{ false, true })
        {
            bool heading = false;
            foreach (var offer in ordered)
            {
                if (offer.Id.Source == ResourceId.VanillaSource || offer.Promotional != promotion ||
                    promotion && !featured.Contains(offer.Id)) continue;
                if (!heading)
                {
                    yield return (promotion ? weeklyHeading : permanentHeading).Value;
                    heading = true;
                }
                yield return offer.Description.Value;
            }
        }
    }
    internal List<IGameItem> Settle(ShopSession session, ShopGrid trash)
    {
        if (!Unlocked || lastNight == session.Day || session.Player.Properties.GetOrDefault(ShopReputationProperties.MarketContrabandRefused)) return null;
        lastNight = session.Day;
        var retainedWaste = new ResourceId("ps", "category", "retained_in_trash");
        var source = new List<IGameItem>();
        void Visit(IGameItem item)
        {
            if (item.Categories.Contains(retainedWaste)) return;
            source.Add(item);
            if (item.Components.Contents?.PhysicalChildren is { } children)
                foreach (var child in children) Visit(child);
        }
        foreach (var item in trash.PhysicalChildren) Visit(item);
        if (source.Count == 0) return null;
        var deliveries = new List<IGameItem>();
        var matches = new List<IGameItem>();
        var accepted = new bool[ordered.Length];
        foreach (bool allowCommandWildcard in new[] { false, true })
        {
            for (int offerIndex = 0; offerIndex < ordered.Length; offerIndex++)
            {
                if (accepted[offerIndex]) continue;
                var offer = ordered[offerIndex];
                if (offer.Promotional && !featured.Contains(offer.Id)) continue;
                matches.Clear();
                using var charges = new ChargePayment(trash, source, matches);
                bool satisfied = true;
                for (int c = 0; c < offer.Conditions.Count; c++)
                {
                    var condition = offer.Conditions[c];
                    var item = source.Find(it => charges.CanTakeItem(it) && !matches.Contains(it) && condition(it));
                    if (item != null)
                    {
                        matches.Add(item);
                        continue;
                    }
                    if (offer.RequiredItemIds[c] is not { } reqId || !keycardLocks.TryGetValue(reqId, out string lockId))
                    {
                        satisfied = false;
                        break;
                    }
                    if (!charges.TryReserve(lockId) && !(allowCommandWildcard && lockId != CrateLockType.Command.Id &&
                        charges.TryReserve(CrateLockType.Command.Id)))
                    {
                        satisfied = false;
                        break;
                    }
                }
                if (!satisfied) continue;
                var rewards = new StagedRewards(source);
                bool committed = false;
                try
                {
                    offer.Reward(session, matches.AsReadOnly(), rewards);
                    rewards.Seal();
                    if (!matches.All(item => StillIn(trash, item)) || !charges.TryPay()) continue;
                    committed = true;
                    accepted[offerIndex] = true;
                    deliveries.AddRange(rewards);
                    List<Exception> errors = null;
                    void Finish(Action action)
                    {
                        try { action(); }
                        catch (Exception error) { (errors ??= new()).Add(error); }
                    }
                    for (int i = matches.Count - 1; i >= 0; i--)
                        Finish(matches[i].Destroy);
                    Finish(() => session.Player.Reputation.ForFaction(FactionRanks.Market).Change(75d / 400 + offer.MarketReputation));
                    foreach (var changed in charges.Notifications) Finish(changed);
                    if (errors != null) throw new AggregateException("Exchange payment observers failed.", errors);
                }
                catch
                {
                    session.RestoreItems(deliveries, ShopArea.Trash);
                    throw;
                }
                finally
                {
                    if (!committed)
                        rewards.Discard();
                }
            }
        }
        return deliveries;
    }

    private static bool StillIn(ShopGrid trash, IGameItem item) =>
        item.Lifecycle == ItemLifecycle.Alive && ReferenceEquals(item.FindHolder<ShopGrid>(), trash);

    private sealed class StagedRewards : Collection<IGameItem>
    {
        private readonly List<IGameItem> payments;
        private bool finished;
        public StagedRewards(List<IGameItem> payments) => this.payments = payments;

        private static bool IsDetached(IGameItem item) => item?.Lifecycle == ItemLifecycle.Alive && !item.IsHeld() && item.Components.Possession == null;
        private void RequireItem(IGameItem item)
        {
            if (finished || !IsDetached(item) || payments.Contains(item) || Contains(item))
                throw new ArgumentException("Exchange rewards must be distinct, detached items supplied by the reward factory.");
        }

        protected override void InsertItem(int index, IGameItem item) { RequireItem(item); base.InsertItem(index, item); }
        protected override void SetItem(int index, IGameItem item) { RequireItem(item); base.SetItem(index, item); }
        protected override void RemoveItem(int index) { RequireOpen(); base.RemoveItem(index); }
        protected override void ClearItems() { RequireOpen(); base.ClearItems(); }
        private void RequireOpen() { if (finished) throw new InvalidOperationException("Reward staging has ended."); }

        public void Seal()
        {
            finished = true;
            if (!this.All(IsDetached)) throw new InvalidOperationException("A staged reward was transferred before settlement.");
        }

        public void Discard()
        {
            finished = true;
            foreach (var item in this)
                if (IsDetached(item)) item.Destroy();
        }
    }

    private sealed class ChargePayment : IDisposable
    {
        private readonly ShopGrid trash;
        private readonly List<IGameItem> source;
        private readonly List<IGameItem> matches;
        private readonly List<(IGameItem Item, ItemResourceReservation Reservation)> reserved = new();
        private (IGameItem Item, IMultiLockKeycard Card, string LockId) single;
        public List<Action> Notifications { get; } = new();

        public ChargePayment(ShopGrid trash, List<IGameItem> source, List<IGameItem> matches)
        {
            this.trash = trash;
            this.source = source;
            this.matches = matches;
        }

        public bool CanTakeItem(IGameItem item) => StillIn(trash, item) &&
            !ContainsCard(item, single.Item) && !reserved.Exists(entry => ContainsCard(item, entry.Item));

        private static bool ContainsCard(IGameItem parent, IGameItem item)
        {
            for (; item != null; item = (item.ImmediateHolder() as IItemOwnedComponent)?.Owner)
                if (ReferenceEquals(parent, item)) return true;
            return false;
        }

        public bool TryReserve(string lockId)
        {
            (IGameItem Item, IMultiLockKeycard Card, string LockId) legacy = default;
            foreach (var item in source)
            {
                if (!StillIn(trash, item) || matches.Exists(payment => ContainsCard(payment, item)) ||
                    !item.TryGet<IMultiLockKeycard>(out var card)) continue;
                if (card is IReservableKeycard reservable)
                {
                    var claim = reservable.ReserveExact(lockId);
                    if (claim == null) continue;
                    reserved.Add((item, claim));
                    return true;
                }
                if (single.Card == null && legacy.Card == null && card.GetCharges(lockId) > 0)
                    legacy = (item, card, lockId);
            }
            if (legacy.Card == null) return false;
            single = legacy;
            return true;
        }

        public bool TryPay()
        {
            if (reserved.Exists(entry => !StillIn(trash, entry.Item))) return false;
            if (single.Card != null && !TryPaySingle()) return false;
            foreach (var entry in reserved)
                if (entry.Reservation.Resolve(true) is { } changed) Notifications.Add(changed);
            return true;
        }

        private bool TryPaySingle()
        {
            if (StillIn(trash, single.Item) && single.Card.TryConsumeExact(single.LockId)) return true;
            foreach (var other in source)
            {
                if (ReferenceEquals(other, single.Item) || !StillIn(trash, other) ||
                    matches.Exists(payment => ContainsCard(payment, other)) ||
                    !other.TryGet<IMultiLockKeycard>(out var card) || card is IReservableKeycard) continue;
                if (card.GetCharges(single.LockId) > 0 && card.TryConsumeExact(single.LockId)) return true;
            }
            return false;
        }

        public void Dispose()
        {
            foreach (var entry in reserved) entry.Reservation.Dispose();
        }
    }
    private static readonly ResourceId SnapshotId = new("ps", "component", "underground_exchange");
    ResourceId IHostStateComponent.StateId => SnapshotId;
    public JObject SaveState(IItemFactory _) => new()
        { ["unlocked"] = Unlocked, ["settled"] = lastNight, ["featured"] = new JArray(featured.Select(id => id.FullId)) };
    public void RestoreState(JObject data, IItemFactory _)
    {
        Unlocked = data.Value<bool>("unlocked"); lastNight = data.Value<int>("settled"); featured.Clear();
        foreach (string fullId in (JArray)data["featured"]) featured.Add(ResourceId.Parse(fullId));
    }
}
