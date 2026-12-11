using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Globalization;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class GeorgioLoan
{

    private static readonly DialogueText Georgio = StoryVisit.Name("name_georgio");

    internal static void RegisterOffer(RegistrationPlan plan)
    {
        new StoryVisit("georgio/loan", "georgioLoan", "Georgio", (shop, s) =>
            !shop.Get<RunOpening>().Endless && shop.Day == CharacterCalendar.Start(s, "georgio") + 37, Loan, dismissable: true).Register(plan, CustomerPortraits.Fixed("george"), GeorgioVisits.TrackVisit);
    }

    internal static void RegisterRepayment(RegistrationPlan plan)
    {
        new StoryVisit("georgio/repayment", "georgioLoanPayback", "Georgio", (shop, s) =>
        {
            var loan = shop.Player.Get<StoryFlags>();
            if (shop.Get<RunOpening>().Endless || !(loan.Get<long?>("georgio.outstanding") > 0)) return false;
            long elapsed = shop.Day - loan.Get<long>("georgio.lentDay");
            return elapsed > 5 && shop.GetLease()?.Due(shop.Day) == true && shop.Player.Get<IPlayerWallet>().Balance < shop.GetLease().AmountDue ||
                elapsed > 25 && shop.Day % 7 != 0;
        }, Repayment).Register(plan, CustomerPortraits.Fixed("george"), GeorgioVisits.TrackVisit);
    }

    private static DialogueLine Loan(ShopSession shop, StoryEventScope scope, string key)
    {
        var visit = shop.CurrentVisit.Data;
        if (int.TryParse(key, out int n) && n >= 1 && n < 5)
            return new DialogueLine(Georgio, StoryVisit.Text("dialog_georgio_loan_" + key), (n + 1).ToString(CultureInfo.InvariantCulture));
        if (key == "5")
        {
            // The original quotes both prices when this line opens. Reopening the save must preserve those quotes.
            if (visit["quote"] == null) visit["quote"] = shop.Player.Get<IPlayerWallet>().Balance;
            long cash = (long)visit["quote"];
            return new DialogueLine(Georgio, StoryVisit.Text("dialog_georgio_loan_5"), choices: new[] {
                new DialogueChoice(Offer(cash / 4), "small"), new DialogueChoice(Offer(cash / 2), "large"),
                new DialogueChoice(StoryVisit.Text("dialog_georgio_loan_choice_decline"), "decline")
            });
        }
        if (key == "small" || key == "large")
        {
            visit["amount"] = (long)visit["quote"] / (key == "small" ? 4 : 2);
            return new DialogueLine("PLAYER", Offer((long)visit["amount"]), key + "1");
        }
        if (key == "small1" || key == "large1" || key == "small2" || key == "large2")
        {
            bool small = key.StartsWith("small", StringComparison.Ordinal);
            bool pay = key.EndsWith("2", StringComparison.Ordinal);
            string prefix = small ? "small" : "large";
            return new DialogueLine(Georgio, StoryVisit.Text("dialog_georgio_loan_accept_" + prefix + (pay ? "_2" : "_1")),
                pay ? "promise1" : prefix + "2", pay ? () => Lend(shop, shop.Player.Get<StoryFlags>(), (long)visit["amount"]) : null);
        }
        return key switch {
            "promise1" => new DialogueLine(Georgio, StoryVisit.Text("dialog_georgio_loan_promise_1"), "promise2"),
            "promise2" => new DialogueLine(Georgio, StoryVisit.Text("dialog_georgio_loan_promise_2")),
            "decline" => new DialogueLine("PLAYER", StoryVisit.Text("dialog_georgio_loan_choice_decline"), "decline1"),
            "decline1" => new DialogueLine(Georgio, StoryVisit.Text("dialog_georgio_loan_decline_1"), "decline2"),
            "decline2" => new DialogueLine(Georgio, StoryVisit.Text("dialog_georgio_loan_decline_2"), "decline3"),
            "decline3" => new DialogueLine(Georgio, StoryVisit.Text("dialog_georgio_loan_decline_3")),
            _ => throw new InvalidOperationException("Unknown loan dialogue line " + key)
        };
    }

    private static DialogueText Offer(long amount) => StoryVisit.Text("dialog_georgio_loan_choice_offer", amount);

    private static void Lend(ShopSession shop, StoryFlags loan, long amount)
    {
        shop.Player.Get<IPlayerWallet>().SetBalance(Math.Max(0, shop.Player.Get<IPlayerWallet>().Balance - amount));
        loan.Set("georgio.outstanding", amount);
        loan.Set("georgio.lentDay", shop.Day);
        shop.RecordBusiness(BusinessStatEvent.GeorgioLoan, amount);
        shop.GiveCounterItem(ShopStoryContent.Token, ShopArea.FrontCounter, nearCenter: true);
        shop.GiveCounterItem(ShopStoryContent.PaperNote, ShopArea.FrontCounter, note =>
        {
            note.Get<HandwrittenNote>().Write(shop.Text("Mechanic", "note_georgio_iou_title"),
                string.Format(shop.Text("Mechanic", "note_georgio_iou_body_1"), amount) + "\n" +
                shop.Text("Mechanic", "note_georgio_iou_body_2"), shop.Text("Mechanic", "note_georgio_iou_sign"));
        }, nearCenter: true);
    }

    private static DialogueLine Repayment(ShopSession shop, StoryEventScope scope, string key)
    {
        int n = int.Parse(key, CultureInfo.InvariantCulture);
        if (n == 5) return new DialogueLine(Georgio, StoryVisit.Text("dialog_georgio_payback_done"));
        if (n < 1 || n > 4) throw new InvalidOperationException("Invalid repayment line.");
        return new DialogueLine(Georgio, StoryVisit.Text("dialog_georgio_payback_" + key), (n + 1).ToString(CultureInfo.InvariantCulture),
            n == 4 ? () =>
            {
                var loan = shop.Player.Get<StoryFlags>();
                long amount = loan.Get<long>("georgio.outstanding");
                shop.Player.Get<IPlayerWallet>().SetBalance(amount > (long.MaxValue - shop.Player.Get<IPlayerWallet>().Balance) / 4 ?
                    long.MaxValue : shop.Player.Get<IPlayerWallet>().Balance + 4 * amount);
                loan.Set("georgio.outstanding", 0);
                shop.RecordBusiness(BusinessStatEvent.GeorgioPayback, (long)Math.Min(long.MaxValue, 4m * amount));
            } : null);
    }
}
