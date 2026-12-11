using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;

namespace ProbablyOverhaul.Shop;

internal static class RevolutionOrders
{
    private static readonly (ResourceId Id, ResourceId Item, int Quantity, int Credits, int Reputation, bool Alias)[] requests =
    {
        Request("rev_oxymore", "pink_injector", 3, 262, 5, true),
        Request("rev_scrap", "scrap_metal", 5, 100, 5, false),
        Request("rev_seccard", "sec_keycard", 1, 350, 6, true),
        Request("rev_peat", "processed_meat", 4, 200, 4, false)
    };
    private static readonly ResourceId[] senders = System.Array.ConvertAll(
        new[] { "alexandra", "jordan", "taylor", "louis", "harun", "kim" }, id => new ResourceId("ps", "order_requester", id));
    private static (ResourceId, ResourceId, int, int, int, bool) Request(string id, string item, int quantity, int credits, int reputation, bool alias) =>
        (new ResourceId("ps", "shop_order", id), StockItem.Item(item), quantity, credits, reputation, alias);

    private static bool HasAccess(ShopSession shop) => shop.Get<ShopOrderBoard>().AcceptingRequests.Value &&
        shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.RevolutionRequests);

    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.ShopOrders, writer =>
        {
            var names = new Dictionary<ResourceId, TextRef>();
            foreach (var sender in senders) names.Add(sender, writer.Texts.Bind(sender, "name"));
            var requesters = new ReadOnlyDictionary<ResourceId, TextRef>(names);
            foreach (var request in requests)
            {
                writer.Register(new ShopOrderDefinition(request.Id, FactionRanks.Revolution, writer.Texts.Bind(request.Id, "title"),
                    writer.Texts.Bind(request.Id, "description"), request.Quantity, 5, request.Credits, request.Reputation,
                    item => item.Definition.Id.Equals(request.Item), available: HasAccess)
                {
                    Requesters = requesters,
                    RequestedGoods = request.Alias ? writer.Texts.Bind(request.Id, "requested_goods") :
                        writer.Texts.Bind(request.Item, "name")
                });
            }
        });
        plan.OnRegister(BuiltInFlows.StoryEvents, writer =>
        {
            var document = new ResourceId("ps", "document", "revolution_codeword");
            var title = writer.Texts.Bind(document, "title");
            var description = writer.Texts.Bind(document, "description");
            var body = writer.Texts.Bind(document, "body");
            writer.Register(StoryEventDefinition.Listen(
            new ResourceId("ps", "story", "market/revolution_requests"), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                void StartDay(int day)
                {
                    if ((int?)scope.State["lastDay"] == day) return;
                    scope.State["lastDay"] = day;
                    if (!HasAccess(shop) || !shop.Get<RunOpening>().SkipIntro && day <= 8) return;
                    var rng = GameplayRandom.Current;
                    bool issue = (day % 7) switch
                    {
                        5 => rng.Next(100) < 80,
                        1 => shop.Player.Get<PlayerProperties>().GetOrDefault(ShopReputationProperties.ExtraRevolutionRequests),
                        _ => false
                    };
                    if (issue) shop.Get<ShopOrderBoard>().TryIssueOrder(requests[rng.Next(requests.Length)].Id, senders[rng.Next(senders.Length)]);
                }
                StartDay(shop.Day);
                scope.On(shop.Get<ShopOrderBoard>().OrderDayStarted, morning => StartDay(morning.Day));
                scope.On(shop.ShutterOpened, _ =>
                {
                    if ((bool?)scope.State["codewordDelivered"] == true || !HasAccess(shop)) return;
                    shop.Get<ShopDocuments>().IssueDocument(IssuedDocuments.GeneralSlip, title.Value, body.Value,
                        item => item.CustomDescription = description.Value);
                    scope.State["codewordDelivered"] = true;
                });
            }, initiallyActive: true));
        });
    }
}
