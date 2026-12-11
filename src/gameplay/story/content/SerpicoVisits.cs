using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class SerpicoVisits
{

    private static readonly ResourceId LowerLevel = ResourceId.Parse("ps::faction/lower_level");
    private static readonly ResourceId Security = ResourceId.Parse("ps::faction/security");
    private static readonly DialogueText Georgio = StoryVisit.Name("name_georgio");
    private static readonly DialogueText Serpico = StoryVisit.Name("name_serpico");
    private static readonly DialogueText Officer = StoryVisit.Name("name_security_officer");
    private static readonly string[] routes = { "rev", "bm", "sec" };

    internal static void Register(RegistrationPlan plan)
    {
        new StoryVisit("serpico/letter", "georgioSerpicoLetter", "Georgio",
            (shop, s) => !shop.Get<RunOpening>().Endless && !shop.Player.Get<StoryFlags>().Get<bool>("serpico.reported") &&
                shop.Day == (long)CharacterCalendar.Start(s, "serpico") + 8,
            Letter, ReceiveLetter, dismissable: true).Register(plan, CustomerPortraits.Fixed("george"), GeorgioVisits.TrackVisit);
        new StoryVisit("serpico/officer_return", "serpicoOfficerReturn", "Security Officer",
            (shop, s) => AfterFood(shop, s, 1), (shop, s, key) => Numbered(Officer, "dialog_serpico_officer_return_", key, 4,
                args: key == "3" ? new object[] { 600 } : Array.Empty<object>())).Register(plan, CustomerPortraits.Security);
        new StoryVisit("serpico/document", "serpico7", "Serpico", (shop, s) => AfterFood(shop, s, 3), Document).Register(plan, CustomerPortraits.Fixed("serpico_scav"));
    }

    private static bool AfterFood(ShopSession shop, StoryEventScope scope, int offset)
    {
        var state = shop.Player.Get<StoryFlags>();
        return !shop.Get<RunOpening>().Endless && !state.Get<bool>("serpico.reported") && state.Get<bool>("serpico.letterDelivered") &&
            state.Get<int>("serpico.foodKcal") >= 2000 &&
            shop.Day == (long)CharacterCalendar.Start(scope, "serpico") + 11 + state.Get<int>("serpico.extraNights") + offset;
    }

    private static void ReceiveLetter(ShopSession shop, StoryEventScope scope)
    {
        var state = shop.Player.Get<StoryFlags>();
        shop.CurrentVisit.Data["cannotTravel"] = shop.Player.TryGet<Scavenging.IScavengingInjuries>(out var injuries) && injuries.Wound.Value.Severity > 5 || !shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.CanScavenge);
        if (state.Get<bool>("serpico.letterDelivered")) return;
        state.Set("serpico.letterDelivered", true);
        shop.GiveCounterItem(ShopStoryContent.PaperNote, ShopArea.FrontCounter, item =>
        {
            item.Get<HandwrittenNote>().Write("", string.Join("\n", shop.Text("Mechanic", "note_serpico_letter_body_1"),
                shop.Text("Mechanic", "note_serpico_letter_body_2"), string.Format(shop.Text("Mechanic", "note_serpico_letter_body_3"), 2000),
                string.Format(shop.Text("Mechanic", "note_serpico_letter_body_4"), 3 + state.Get<int>("serpico.extraNights"))),
                shop.Text("ClientName", "name_serpico"));
        }, nearCenter: true);
    }

    private static DialogueLine Letter(ShopSession shop, StoryEventScope scope, string key)
    {
        var state = shop.Player.Get<StoryFlags>();
        bool unable = shop.CurrentVisit.Data.Value<bool>("cannotTravel");
        const string food = "dialog_georgio_serpico_food_";
        DialogueText Price() => StoryVisit.Text("dialog_georgio_assist_choice_accept", 150);
        DialogueText Favor() => StoryVisit.Text(food + "favor_choice", 40);
        DialogueText Decline() => StoryVisit.Text("dialog_georgio_loan_choice_decline");
        void Deliver(bool paid)
        {
            if (state.Get<int>("serpico.foodKcal") >= 2000 || paid && shop.Player.Get<IPlayerWallet>().Balance < 150) return;
            if (paid) shop.Player.Get<IPlayerWallet>().Add(-150);
            state.Set("serpico.foodKcal", 2000);
        }
        if (key == "1" || key == "2" || key == "3")
            return Numbered(Georgio, "dialog_georgio_serpico_letter_", key, 3, "offer");
        return key switch
        {
            "offer" => new DialogueLine(Georgio, StoryVisit.Text(food + (unable ? "unable_1" : "offer_1")), unable ? "unable2" : "ask"),
            "unable2" => new DialogueLine(Georgio, StoryVisit.Text(food + "unable_2"), "ask"),
            "ask" => new DialogueLine(Georgio, StoryVisit.Text(food + (unable ? "unable_3" : "offer_2"), 150), choices: new[] {
                new DialogueChoice(Price(), "pay", allowed: () => shop.Player.Get<IPlayerWallet>().Balance >= 150),
                new DialogueChoice(Favor(), "favor", allowed: () => shop.Player.Get<PlayerReputation>().ForFaction(LowerLevel).Amount >= 40),
                new DialogueChoice(Decline(), "decline")
            }),
            "pay" => new DialogueLine("PLAYER", Price(), "accept1"),
            "accept1" => new DialogueLine(Georgio, StoryVisit.Text(food + "accept_1"), "accept2", () => Deliver(true)),
            "accept2" => new DialogueLine(Georgio, StoryVisit.Text(food + "accept_2")),
            "favor" => new DialogueLine("PLAYER", Favor(), "favor1"),
            "favor1" => new DialogueLine(Georgio, StoryVisit.Text(food + "favor_1"), leave: () => Deliver(false)),
            "decline" => new DialogueLine("PLAYER", Decline(), "declined"),
            "declined" => new DialogueLine(Georgio, StoryVisit.Text(food + (unable ? "unable_decline" : "decline"))),
            _ => throw new InvalidOperationException("Unknown letter line " + key)
        };
    }

    private static DialogueLine Document(ShopSession shop, StoryEventScope scope, string key)
    {
        var state = shop.Player.Get<StoryFlags>();
        if (int.TryParse(key, out _)) return Numbered(Serpico, "dialog_serpico7_", key, 5, "ask");
        DialogueText Label(string route) => StoryVisit.Text("dialog_serpico7_choice_" + route, 50);
        if (key == "ask")
        {
            DialogueChoice Choice(int index) => new(Label(routes[index]), routes[index],
                () => state.Set("serpico.documentChoice", index + 1),
                () => index != 2 || shop.Player.Get<PlayerReputation>().ForFaction(Security).Amount >= 50);
            return new DialogueLine(Serpico, StoryVisit.Text("dialog_serpico7_ask"), choices: new[] { Choice(0), Choice(1), Choice(2) });
        }
        foreach (var route in routes)
        {
            if (key == route) return new DialogueLine("PLAYER", Label(route), route + "1");
            if (!key.StartsWith(route, StringComparison.Ordinal)) continue;
            string number = key.Substring(route.Length);
            int line = int.Parse(number, CultureInfo.InvariantCulture);
            return new DialogueLine(Serpico, StoryVisit.Text("dialog_serpico7_" + route + "_" + number),
                line < (route == "sec" ? 2 : 3) ? route + (line + 1).ToString(CultureInfo.InvariantCulture) : null);
        }
        throw new InvalidOperationException("Unknown document line " + key);
    }

    private static DialogueLine Numbered(DialogueText speaker, string prefix, string key, int length, string after = null, params object[] args)
    {
        int line = int.Parse(key, CultureInfo.InvariantCulture);
        if (line < 1 || line > length) throw new InvalidOperationException("Invalid line " + key);
        return new DialogueLine(speaker, StoryVisit.Text(prefix + key, args), line == length ? after : (line + 1).ToString(CultureInfo.InvariantCulture));
    }
}
