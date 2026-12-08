using System;
using System.Collections.Generic;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class MortgageVisits
{
    private static readonly Resources.ResourceId contact = new("ps", "customer", "loan_shark");
    private static DialogueText T(ShopSession shop, string field, params object[] arguments)
    {
        var text = shop.Texts.Bind(contact, field);
        return arguments.Length == 0 ? (DialogueText)text : text.Format(arguments);
    }
    private static long Down(ShopSession s) => ShopLease.DownPayment(s.Get<ShopTenancy>().PropertyPrice, s.Difficulty.MortgageDownShare);
    internal static void Register(RegistrationPlan plan)
    {
        var portrait = CustomerPortraits.Fixed("shadyMerchant");
        new StoryVisit("mortgage/introduction", "loan_shark", "Loan Shark", (s, _) =>
            s.GetLease() is { Purchased: false, IsMortgaged: false } && s.Player.Credits >= Down(s),
            (s, _, key) => Sequence(s, "intro_", key, 10), onEnd: (s, _) => s.Player.Get<StoryFlags>().Set("mortgage.introduced", true)).Register(plan, portrait);
        new StoryVisit("mortgage/offer", "loan_shark2", "Loan Shark", (s, _) =>
            s.GetLease() is { Purchased: false, IsMortgaged: false } && s.GetLease().Due(s.Day) &&
            s.Player.Credits >= 2 * Down(s) && s.Player.Get<StoryFlags>().Get<bool>("mortgage.introduced") &&
            !s.Player.Get<StoryFlags>().Get<bool>("mortgage.declined"), Offer, recurring: true).Register(plan, portrait);
        new StoryVisit("mortgage/collection", "loan_shark_collect", "Loan Shark", (s, _) =>
            s.GetLease()?.IsMortgaged == true && s.GetLease().Due(s.Day), Collect, recurring: true).Register(plan, portrait);
    }
    private static DialogueLine Sequence(ShopSession s, string prefix, string key, int count)
    {
        int n = int.Parse(key); return new DialogueLine(T(s, "name"), T(s, prefix + n), n < count ? (n + 1).ToString() : null);
    }
    private static DialogueLine Offer(ShopSession s, StoryEventScope _, string key)
    {
        var f = s.Player.Get<StoryFlags>(); long down = Down(s); var d = s.Difficulty;
        if (int.TryParse(key, out int n))
        {
            var args = n switch
            {
                4 => new object[] { s.Get<ShopTenancy>().PropertyPrice },
                6 => new object[] { down },
                7 => new object[] { d.MortgageInterest },
                8 => new object[] { ShopLease.Installment(s.Get<ShopTenancy>().PropertyPrice - down, d.MortgageInterest, d.MortgageWeeks), d.MortgageWeeks },
                _ => Array.Empty<object>()
            };
            string next = n == 8 || n == 2 && f.Get<bool>("mortgage.offered") ? "choice" : (n + 1).ToString();
            return new DialogueLine(T(s, "name"), T(s, "offer_" + n, args), next);
        }
        if (key == "choice") return new DialogueLine(T(s, "name"), T(s, "offer_choice"), choices: new[]{
            new DialogueChoice(T(s,"agree",down),"yes1",allowed:()=>s.Player.Credits>=down && !s.GetLease().Purchased && !s.GetLease().IsMortgaged),
            new DialogueChoice(T(s,"decline"),"no1"),new DialogueChoice(T(s,"later"),"soon1") })
        { Enter = () => f.Set("mortgage.offered", true) };
        if (key == "yes3") return new DialogueLine(T(s, "name"), T(s, key), "yes4")
        {
            Enter = () =>
        {
            if (!s.GetLease().TakeMortgage(s.Player, s.Day, s.Get<ShopTenancy>().PropertyPrice, d.MortgageDownShare, d.MortgageInterest, d.MortgageWeeks))
                throw new InvalidOperationException("Mortgage offer is no longer payable.");
        }
        };
        return new DialogueLine(T(s, "name"), T(s, key), key switch { "yes1" => "yes2", "yes2" => "yes3", "no1" => "no2", _ => null },
            leave: key == "no2" ? () => f.Set("mortgage.declined", true) : null);
    }
    private static DialogueLine Collect(ShopSession s, StoryEventScope _, string key)
    {
        var lease = s.GetLease();
        if (key == "1") return new DialogueLine(T(s, "name"), T(s, "collect_1"), "2");
        if (key == "2")
        {
            bool repo = s.Get<ShopNightServices>().Collateral(lease.MortgagePayment) != null;
            var choices = new List<DialogueChoice>
            {
                new(T(s, "pay", lease.MortgagePayment), lease.WeeksRemaining == 1 ? "last1" : "regular1",
                    allowed: () => s.Player.Credits >= lease.MortgagePayment)
            };
            if (lease.WeeksRemaining > 1)
                choices.Add(new DialogueChoice(T(s, "payoff", lease.PayoffAmount), "payoff1",
                    allowed: () => s.Player.Credits >= lease.PayoffAmount));
            choices.Add(new DialogueChoice(T(s, "no_pay"), repo ? "repo1" : "loss1"));
            return new DialogueLine(T(s, "name"), T(s, "collect_2"), choices: choices.ToArray());
        }
        bool isPayoff = key == "payoff1";
        string effective = isPayoff ? "last1" : key;
        string prefix = effective.TrimEnd('1', '2', '3', '4', '5'); int n = effective[^1] - '0';
        int count = prefix switch { "regular" => 3, "repo" => 4, _ => 5 };
        var line = new DialogueLine(T(s, "name"), T(s, effective), n < count ? prefix + (n + 1) : null, leave: effective switch
        {
            "repo2" => () => s.Get<ShopNightServices>().RepossessCollateral(),
            "last5" => () => s.FinishRun(ShopLease.MortgagePaid),
            "loss5" => () => s.FinishRun(ShopLease.Repossessed),
            _ => null
        });
        if (key == "regular1" || key == "last1" || isPayoff)
            line.Enter = () =>
            {
                var visit = s.CurrentVisit;
                if (visit != null && visit.Data.Value<bool>("mortgage.settled")) return;
                bool ok = isPayoff ? lease.TryPayOff(s.Player, s.Day) : lease.TryPay(s.Player, s.Day);
                if (!ok) throw new InvalidOperationException("Mortgage payment failed.");
                if (visit != null) visit.Data["mortgage.settled"] = true;
            };
        if (effective == "last4") line.Enter = () => s.GiveCounterItem(StockItem.Item("deed"), ShopArea.FrontCounter, nearCenter: true);
        return line;
    }
}
