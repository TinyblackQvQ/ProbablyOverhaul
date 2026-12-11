using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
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
    public Action<ShopSession,IReadOnlyList<IGameItem>,ICollection<IGameItem>> Reward { get; }
    public double MarketReputation { get; }
    public UndergroundExchangeOffer(ResourceId id, int priority, bool promotional, TextRef description, IEnumerable<Predicate<IGameItem>> conditions,
        Action<ShopSession,IReadOnlyList<IGameItem>,ICollection<IGameItem>> reward, double marketReputation = 0)
    {
        if (id.Kind != "exchange_offer") throw new ArgumentException("Expected an exchange offer ID.",nameof(id));
        Id = id; Priority = priority; Promotional = promotional;
        Description = description ?? throw new ArgumentNullException(nameof(description));
        Conditions = Array.AsReadOnly(conditions.ToArray());
        if (Conditions.Count == 0 || Conditions.Any(p => p == null)) throw new ArgumentException("Specify at least one item condition.", nameof(conditions));
        Reward = reward ?? throw new ArgumentNullException(nameof(reward)); MarketReputation = marketReputation;
    }
}

internal sealed class UndergroundExchange : IHostStateComponent, IHostComponentLifetime
{
    private readonly UndergroundExchangeOffer[] ordered, promotional;
    private readonly ShopSession shop;
    private readonly IDisposable nights;
    private readonly TextRef permanentHeading, weeklyHeading;
    private readonly HashSet<ResourceId> featured = new();
    public bool Unlocked { get; set; }
    internal bool IsFeatured(ResourceId id) => featured.Contains(id);
    private int lastNight;
    private UndergroundExchange(ShopSession shop, UndergroundExchangeOffer[] offers, TextRef regular, TextRef weekly, TextRef rotationReport)
    {
        this.shop = shop;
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
            var id = StockItem.Item("exchange_directive");
            TextRef regular = w.Texts.Bind(id,"regular"), weekly = w.Texts.Bind(id,"weekly");
            var rotationReport = w.Texts.Bind(new ResourceId("ps","night_report","exchange"), "promotions");
            w.OnShopCreated(s => s.Set(new UndergroundExchange(s,all,regular,weekly,rotationReport)));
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
        if (!Unlocked || lastNight == session.Day || session.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.MarketContrabandRefused)) return null;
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
        foreach (var offer in ordered)
        {
            if (offer.Promotional && !featured.Contains(offer.Id)) continue;
            matches.Clear();
            foreach (var condition in offer.Conditions)
            {
                var item = source.Find(it => it.Lifecycle == ItemLifecycle.Alive && !matches.Contains(it) && condition(it));
                if (item == null) break;
                matches.Add(item);
            }
            if (matches.Count != offer.Conditions.Count) continue;
            var rewards = new List<IGameItem>();
            try { offer.Reward(session,matches,rewards); }
            catch
            {
                foreach (var reward in rewards) reward.Destroy();
                session.RestoreItems(deliveries,ShopArea.Trash);
                throw;
            }
            for (int i = matches.Count - 1; i >= 0; i--)
                if (matches[i].Lifecycle == ItemLifecycle.Alive) matches[i].Destroy();
            deliveries.AddRange(rewards);
            session.Player.Get<PlayerReputation>().ForFaction(FactionRanks.Market).Change(75d / 400 + offer.MarketReputation);
        }
        return deliveries;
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
