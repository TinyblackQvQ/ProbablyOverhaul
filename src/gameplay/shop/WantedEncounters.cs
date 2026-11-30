using ProbablyOverhaul.Components;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;

namespace ProbablyOverhaul.Shop;

internal static class WantedEncounters
{
    private static readonly ResourceId Revolution = ResourceId.Parse("ps::faction/revolution");
    internal static void Arthur(ShopVisit visit)
    {
        var subject = Warrant(visit,100,"wanted3");
        Restore(visit);
        if (subject == null) return;
        subject.InterceptReport = c =>
        {
            if ((bool?)c.Customer.Data["arthur.pleaded"] == true) return false;
            c.Customer.Data["arthur.pleaded"] = true;
            c.Customer.Set<ICounterDismissal>(new ArthurDismissal());
            var name = new DialogueText("ClientName","name_lower_levels_citizen");
            c.Shop.Conversation.Open(new Conversation("1", key => new DialogueLine(name,
                new DialogueText("Dialogue","dialog_wanted3_plea_" + key),key == "1" ? "2" : key == "2" ? "3" : null),true));
            return true;
        };
        subject.Respond = c =>
        {
            if (c.Outcome != SecurityOutcome.WantedCapture) return;
            c.Player.Reputation.ForFaction(Revolution).Change(-6);
            c.Shop.AddCalendarNote(c.Shop.Day+1,c.Shop.Text("Mechanic","event_wanted3_news"));
        };
    }

    internal static void Odin(ShopVisit visit, int bounty)
    {
        var subject = Warrant(visit,bounty,"wanted4");
        if (subject != null) subject.Respond = c =>
        {
            if (c.Outcome is not (SecurityOutcome.WantedCapture or SecurityOutcome.Innocent)) return;
            var flags = c.Player.Get<StoryFlags>();
            flags.Set("odin.available", false);
            flags.Set("odin.unavailable", true);
            flags.Remove("odin.visitDay");
            if (c.Outcome == SecurityOutcome.WantedCapture) c.Player.Reputation.ForFaction(Revolution).Change(-6);
        };
    }

    private static CounterSecuritySubject Warrant(ShopVisit visit, int bounty, string notice)
    {
        visit.Set<IWantedCustomer>(new WantedCustomer(visit,bounty));
        visit.Set(new WantedNoticeReference(new ResourceId("ps","wanted_notice",notice)));
        return visit.TryGet<ICounterSecuritySubject>(out var subject) ? subject as CounterSecuritySubject : null;
    }
    private static void Restore(ShopVisit visit)
    {
        if ((bool?)visit.Data["arthur.pleaded"] == true) visit.Set<ICounterDismissal>(new ArthurDismissal());
    }
    private sealed class ArthurDismissal : ICounterDismissal
    {
        public bool Intercept(ShopSession shop,ShopVisit visit)
        {
            if ((bool?)visit.Data["arthur.spared"] == true) return false;
            visit.Data["arthur.spared"] = true;
            shop.Conversation.Open(new Conversation("thanks", _ => new DialogueLine(new DialogueText("ClientName","name_lower_levels_citizen"),
                new DialogueText("Dialogue","dialog_wanted3_thanks"))), () => {
                if (shop.CurrentVisit != visit) return;
                shop.Player.Reputation.ForFaction(Revolution).Change(15);
                shop.TryDismissCustomer();
            });
            return true;
        }
    }
}
public interface ICounterDismissal : IComponent
{
    bool Intercept(ShopSession shop, ShopVisit visitor);
}
