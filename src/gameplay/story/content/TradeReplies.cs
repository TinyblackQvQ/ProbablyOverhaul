using System;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

// The reply belongs to this occurrence of the customer, including the line to resume on reload.
internal sealed class TradeReplies : ITradeConversation
{
    private readonly ShopVisit visit;
    private readonly DialogueText speaker;
    private readonly bool seller, buyer, basicDialogue;
    private readonly string acceptLine, doneLine;
    private readonly Func<string> acceptedField;
    private readonly int customDoneLines;
    private IDisposable playing;
    internal TradeReplies(ShopVisit visit, string name, bool seller, bool buyer, bool basicDialogue = true, string acceptLine = null, int customDoneLines = 0, string doneLine = null)
    {
        this.visit = visit; speaker = StoryVisit.Name(name); this.seller = seller; this.buyer = buyer;
        this.basicDialogue = basicDialogue; this.acceptLine = acceptLine; this.customDoneLines = customDoneLines; this.doneLine = doneLine;
    }

    internal TradeReplies(ShopVisit visit, DialogueText speaker, bool seller, bool buyer, Func<string> acceptedField = null)
    {
        this.acceptedField=acceptedField; this.visit=visit; this.speaker=speaker; this.seller=seller; this.buyer=buyer; basicDialogue=true;
    }

    public void Accepted(ShopSession shop, TradeDirection direction)
    {
        playing?.Dispose();
        playing = null;
        var data = visit.Data;
        data.Remove("deal.next");
        bool done = seller != buyer && (seller ? !(VisitTradeStock.Find(shop.CurrentVisit)?.HasPricedGoods == true) : shop.Get<ShopCounterTrade>().CustomerBudget <= 0);
        string next = done ? (doneLine ?? (basicDialogue ? "dialog_deal_done_" + GameplayRandom.Current.Next(1, 15) : "dialog_util_all_done_1")) : seller && buyer ? null :
            direction == TradeDirection.PlayerBuys ? "dialog_util_after_buy" :
            shop.Get<ShopCounterTrade>().CustomerBudget < 10 ? "dialog_util_after_sell_done" : "dialog_util_after_sell";
        if (done && customDoneLines > 0) next = "complete_1";
        data["deal.done"] = done;
        if (data["deal.accepted"] == null && (basicDialogue || acceptLine != null || customDoneLines > 0))
        {
            data["deal.accepted"] = true;
            data["deal.line"] = customDoneLines > 0 ? "accepted" : acceptLine ?? "dialog_deal_accepted_" + GameplayRandom.Current.Next(1, 11);
            data["deal.next"] = next;
        }
        else data["deal.line"] = next;
        if (acceptedField?.Invoke() is string field)
        {
            data["deal.field"] = field;
            data["deal.line"] = "custom_accept";
            data["deal.next"] = next;
        }
        Resume(shop);
    }

    public void Resume(ShopSession shop)
    {
        var data = visit.Data;
        if (shop.CurrentVisit != visit || shop.Get<DialogueSession>().IsActive || (string)data["deal.line"] is not string first) return;
        var model = new Conversation(first, key =>
        {
            string next = key == "dialog_util_all_done_1" ? "dialog_util_all_done_2" : (string)data["deal.next"];
            bool custom = customDoneLines > 0 && (key == "accepted" || key.StartsWith("complete_", StringComparison.Ordinal));
            if (custom && key != "accepted")
            {
                int index = int.Parse(key.Substring("complete_".Length));
                next = index < customDoneLines ? "complete_" + (index + 1) : null;
            }
            return new DialogueLine(speaker, key == "custom_accept" ? shop.Texts.Bind(visit.Customer,(string)data["deal.field"]) : custom ? shop.Texts.Bind(visit.Customer, key) : StoryVisit.Text(key), next, () =>
            {
                data.Remove("deal.next");
                if (next == null) data.Remove("deal.line"); else data["deal.line"] = next;
            }) { AllowsTrade = true };
        }, allowsDismiss: true);
        playing = shop.Get<DialogueSession>().Open(model, () =>
        {
            playing = null;
            if (shop.CurrentVisit == visit && (bool?)data["deal.done"] == true) shop.TryDismissCustomer();
        });
    }
}
