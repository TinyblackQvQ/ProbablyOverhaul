using ProbablyOverhaul.Players;
using System;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Story.Content;

internal static class EleanorRelief
{
    private static readonly ResourceId Guest = OpeningSchedule.Customer("eleanor4");
    private static readonly DialogueText Eleanor = StoryVisit.Name("name_eleanor");
    private static readonly DialogueText Gift = new DialogueText("Dialogue", "dialog_eleanor4_choice_credits", 50)
        { Fallback = "[Give her {0} Credits]" };

    internal sealed class CrateTrap : ICounterItemObserver, IArrestConversation
    {
        private static readonly ResourceId crate = Gameplay.StockItem.Item("luxury_supply_crate");
        private readonly int number;
        private readonly IArrestConversation ordinaryArrest;
        private CrateTrap(int number, IArrestConversation ordinary) { this.number = number; ordinaryArrest = ordinary; }
        internal static void Attach(ShopVisit visit, int number)
        {
            visit.TryGet<IArrestConversation>(out var ordinary);
            var trap = new CrateTrap(number, ordinary);
            visit.Set<ICounterItemObserver>(trap);
            visit.Set<IArrestConversation>(trap);
        }
        public IConversation OpenArrest(ShopSession shop, ShopVisit visit, SecurityOutcome outcome, string cursor)
        {
            if (!visit.Data.Value<bool>("eleanor.crateEvidence")) return ordinaryArrest?.OpenArrest(shop, visit, outcome, cursor);
            return new Conversation(cursor, key =>
            {
                var (speaker, line, next) = key switch
                {
                    "alarm" => ("SEC", "sec_1", "client1"),
                    "client1" => ("CLIENT", "client_1", "sec2"),
                    "sec2" => ("SEC", "sec_2", "client2"),
                    _ => ("CLIENT", "client_2", (string)null)
                };
                return new DialogueLine(speaker, StoryVisit.Text("dialog_eleanor_arrest_" + line), next,
                    next == null ? null : () => visit.Data["arrest.line"] = next);
            });
        }
        public void OnCounterItem(ShopSession shop, ShopVisit visit, IGameItem item)
        {
            if (!item.Definition.Id.Equals(crate) || VisitTradeStock.Contains(shop.CurrentVisit, item) ||
                visit.Data["arrest.line"] != null || !visit.Get<VisitTradeStock>().TryTakeCustody(item)) return;
            visit.Data["eleanor.crateEvidence"] = true;
            if (!shop.Get<CounterSecuritySession>().TryArrestForStolenGoods(visit, item))
            {
                visit.Data.Remove("eleanor.crateEvidence");
                visit.Get<VisitTradeStock>().TryReleaseCustody(item);
                return;
            }
            var flags = shop.Player.Get<StoryFlags>();
            flags.Set("eleanor.arrested", true);
            flags.Set("eleanor.arrestDay", shop.Day);
            flags.Set("eleanor.arrestVisit", number);
        }
        internal static void ClearHeat(ShopSession shop)
        {
            foreach (var item in shop.OwnedItems())
                if (item.Definition.Id.Equals(crate)) item.Get<IStolenGoods>().SetStolen(false);
        }
    }

    internal static void Register(RegistrationPlan plan)
    {
        ItemCategoryDefinition[] accepted = null;
        plan.OnRegister(BuiltInFlows.Customers, (_, results) =>
        {
            var catalog = results.Get(BuiltInFlows.Categories);
            accepted = new[] { "food", "treat", "brevage" }.Select(s => catalog.Get(new ResourceId("ps", "category", s))).ToArray();
        });
        var terms = new CustomerTrade((_, item) => accepted.Any(item.Categories.Contains) ? Trading.TradeValue.Of(item) : (long?)null,
            _ => 0);
        new StoryVisit("eleanor/relief", Guest.Id, "Eleanor", null, Build,
            onEnd: (shop, _) => shop.TryDismissCustomer(), trade: terms, dismissable: true, assemble: visit => CrateTrap.Attach(visit, 4)).Register(plan, CustomerPortraits.Fixed("eleanor3"));

        plan.OnRegister(BuiltInFlows.StoryEvents, w => w.Register(StoryEventDefinition.Listen(
            ResourceId.Parse("ps::story/eleanor/relief_purchase"), ShopSession.StoreScene, scope =>
        {
            var shop = scope.Scene<ShopSession>();
            scope.On(shop.Player.Get<ITradeAbility>().Sold, sale =>
            {
                if (sale.Buyer is ShopVisit visit && visit.Customer.Equals(Guest) && visit.TryGet<IConversation>(out var conversation))
                    shop.Get<DialogueSession>().TryContinueAt(conversation, "food");
            });
        }, initiallyActive: true)));
    }

    private static DialogueLine Build(ShopSession shop, StoryEventScope scope, string key)
    {
        void Help()
        {
            var state = shop.Player.Get<StoryFlags>();
            state.Set("eleanor.helped", state.Get<int>("eleanor.helped") + 1);
        }
        if (key == "9")
            return new DialogueLine(Eleanor, StoryVisit.Text("dialog_eleanor4_9"), choices: new[] {
                new DialogueChoice(Gift, "cash", () => { shop.Player.Get<IPlayerWallet>().Add(-50); Help(); }, () => shop.Player.Get<IPlayerWallet>().Balance >= 50)
            }) { AllowsTrade = true };
        if (key == "cash") return new DialogueLine("PLAYER", Gift, "thanks");
        if (key == "thanks" || key == "food")
            return new DialogueLine(Eleanor, StoryVisit.Text("dialog_eleanor4_accept"), leave: key == "food" ? Help : null);
        int n = int.Parse(key, CultureInfo.InvariantCulture);
        if (n < 1 || n > 8) throw new InvalidOperationException("Invalid Eleanor line " + key);
        return new DialogueLine(Eleanor, StoryVisit.Text("dialog_eleanor4_" + key), (n + 1).ToString(CultureInfo.InvariantCulture));
    }
}
