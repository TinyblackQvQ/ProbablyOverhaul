using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class EleanorBail
{

    private static readonly ResourceId Security = ResourceId.Parse("ps::faction/security");
    private static readonly DialogueText Officer = StoryVisit.Name("name_security_officer");
    private static readonly string[] choices = { "dialog_eleanor_bail_choice_pay", "dialog_eleanor_bail_choice_vouch", "dialog_georgio_loan_choice_decline" };
    private static readonly string[] replies = { "dialog_eleanor_bail_paid", "dialog_eleanor_bail_vouched", "dialog_eleanor_bail_declined" };

    internal static void Register(RegistrationPlan plan)
    {
        new StoryVisit("eleanor/bail", "eleanorBailOfficer", "Security Officer", (shop, s) =>
        {
            var state = shop.Player.Get<StoryFlags>();
            if (shop.Get<RunOpening>().Endless || state.Get<bool>("eleanor.dead") || !state.Get<bool>("eleanor.arrested") || state.Get<int>("eleanor.bailChoice") != 0)
                return false;
            if ((state.Get<int?>("eleanor.arrestDay") ?? -1) < 0)
            {
                state.Set("eleanor.arrestDay", shop.Day);
                if (state.Get<int>("eleanor.arrestVisit") == 0) state.Set("eleanor.arrestVisit", 5);
            }
            return shop.Day >= state.Get<long>("eleanor.arrestDay") + 2;
        }, Hearing).Register(plan, CustomerPortraits.Security);
        new StoryVisit("eleanor/freed", "eleanorFreed", "Eleanor", (shop, s) =>
        {
            var state = shop.Player.Get<StoryFlags>();
            int choice = state.Get<int>("eleanor.bailChoice");
            return !shop.Get<RunOpening>().Endless && !state.Get<bool>("eleanor.dead") && (choice == 1 || choice == 2) &&
                (state.Get<int?>("eleanor.freedDay") ?? -1) < 0 && shop.Day > state.Get<int>("eleanor.bailDay");
        }, StoryVisit.Lines("name_eleanor", "dialog_eleanor_freed_", 4), onArrival: (shop, s) =>
        {
            var state = shop.Player.Get<StoryFlags>();
            state.Set("eleanor.freedDay", shop.Day);
            state.Set("eleanor.arrested", false);
            state.Set("eleanor.helped", state.Get<int>("eleanor.helped") + 1);
        }).Register(plan, CustomerPortraits.Fixed("eleanor3"));
        new StoryVisit("eleanor/threat", "eleanorThreat", "Black Market Thug", null, (shop, scope, key) =>
        {
            int line = int.Parse(key, System.Globalization.CultureInfo.InvariantCulture);
            return new DialogueLine(StoryVisit.Name("name_black_market_thug"), StoryVisit.Text("dialog_eleanor_threat_" + key, 300),
                line < 6 ? (line + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : null);
        }, onArrival: (shop, s) => shop.Player.Get<StoryFlags>().Set("eleanor.threatDay", shop.Day)).Register(plan, CustomerPortraits.Fixed("maleBM5"));
    }

    private static DialogueLine Hearing(ShopSession shop, StoryEventScope scope, string key)
    {
        DialogueText Label(int i) => i == 0 ? StoryVisit.Text(choices[i], 500) :
            i == 1 ? StoryVisit.Text(choices[i], 40) : StoryVisit.Text(choices[i]);
        void Choose(int i)
        {
            var state = shop.Player.Get<StoryFlags>();
            if (state.Get<int>("eleanor.bailChoice") != 0) return;
            if (i == 0) shop.Player.Get<IPlayerWallet>().SetBalance(shop.Player.Get<IPlayerWallet>().Balance - 500);
            state.Set("eleanor.bailChoice", i + 1);
            state.Set("eleanor.bailDay", shop.Day);
        }
        return key switch {
            "1" => new DialogueLine(Officer, StoryVisit.Text("dialog_eleanor_bail_1"), "2"),
            "2" => new DialogueLine(Officer, StoryVisit.Text("dialog_eleanor_bail_2"), "3"),
            "3" => new DialogueLine(Officer, StoryVisit.Text("dialog_eleanor_bail_3", 500), choices: new[] {
                new DialogueChoice(Label(0), "pay", () => Choose(0), () => shop.Player.Get<IPlayerWallet>().Balance >= 500),
                new DialogueChoice(Label(1), "vouch", () => Choose(1), () => shop.Player.Get<PlayerReputation>().ForFaction(Security).Amount >= 40),
                new DialogueChoice(Label(2), "decline", () => Choose(2))
            }),
            "pay" => new DialogueLine("PLAYER", Label(0), "paid"),
            "vouch" => new DialogueLine("PLAYER", Label(1), "vouched"),
            "decline" => new DialogueLine("PLAYER", Label(2), "declined"),
            "paid" => new DialogueLine(Officer, StoryVisit.Text(replies[0])),
            "vouched" => new DialogueLine(Officer, StoryVisit.Text(replies[1])),
            "declined" => new DialogueLine(Officer, StoryVisit.Text(replies[2])),
            _ => throw new InvalidOperationException("Invalid hearing line " + key)
        };
    }
}
