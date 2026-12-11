using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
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
    private static long Down(ShopSession s) => ShopLease.DownPayment(s.Get<ShopTenancy>().PropertyPrice, s.Get<RunOpening>().Difficulty.MortgageDownShare);
    internal static void Register(RegistrationPlan plan)
    {
        var portrait = CustomerPortraits.Fixed("shadyMerchant");
        new StoryVisit("mortgage/introduction", "loan_shark", "Loan Shark", (s, _) =>
            s.GetLease() is { Purchased: false, IsMortgaged: false } && s.Player.Get<IPlayerWallet>().Balance >= Down(s),
            (s, _, key) => Sequence(s, "intro_", key, 10), onEnd: (s, _) => s.Player.Get<StoryFlags>().Set("mortgage.introduced", true)).Register(plan, portrait);
        new StoryVisit("mortgage/offer", "loan_shark2", "Loan Shark", (s, _) =>
            s.GetLease() is { Purchased: false, IsMortgaged: false } && s.GetLease().Due(s.Day) &&
            s.Player.Get<IPlayerWallet>().Balance >= 2 * Down(s) && s.Player.Get<StoryFlags>().Get<bool>("mortgage.introduced") &&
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
        var f = s.Player.Get<StoryFlags>(); long down = Down(s); var d = s.Get<RunOpening>().Difficulty;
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
            new DialogueChoice(T(s,"agree",down),"yes1",allowed:()=>s.Player.Get<IPlayerWallet>().Balance>=down && !s.GetLease().Purchased && !s.GetLease().IsMortgaged),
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
            return new DialogueLine(T(s, "name"), T(s, "collect_2"), choices: new[]{
                new DialogueChoice(T(s,"pay",lease.MortgagePayment),lease.WeeksRemaining==1?"last1":"regular1",
                    allowed:()=>s.Player.Get<IPlayerWallet>().Balance>=lease.MortgagePayment),
                new DialogueChoice(T(s,"no_pay"),repo?"repo1":"loss1") });
        }
        string prefix = key.TrimEnd('1', '2', '3', '4', '5'); int n = key[^1] - '0';
        int count = prefix switch { "regular" => 3, "repo" => 4, _ => 5 };
        var line = new DialogueLine(T(s, "name"), T(s, key), n < count ? prefix + (n + 1) : null, leave: key switch
        {
            "repo2" => () => s.Get<ShopNightServices>().RepossessCollateral(),
            "last5" => () => s.Get<RunOutcome>().FinishRun(ShopLease.MortgagePaid),
            "loss5" => () => s.Get<RunOutcome>().FinishRun(ShopLease.Repossessed),
            _ => null
        });
        if (key == "regular1" || key == "last1") line.Enter = () => { if (!lease.TryPay(s.Player, s.Day)) throw new InvalidOperationException("Mortgage payment failed."); };
        if (key == "last4") line.Enter = () => s.GiveCounterItem(StockItem.Item("deed"), ShopArea.FrontCounter, nearCenter: true);
        return line;
    }
}
