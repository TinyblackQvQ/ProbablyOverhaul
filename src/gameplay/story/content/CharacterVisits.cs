using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

// Each call contributes at the same position relative to the tutorial and other character lines as GenerateClient.
internal static class CharacterVisits
{



    internal static void BeforeOpening(RegistrationPlan plan) => Register(plan, "eleanor/early_visits", (scope, shop, add) =>
    {
        var state = shop.Player.Get<StoryFlags>();
        if (state.Get<bool>("eleanor.dead")) return;
        int start = CharacterCalendar.Start(scope, "eleanor");
        if (state.Get<bool>("eleanor.uncleReported") && Day(state, "eleanor.warnedDay") < 0 && !state.Get<bool>("eleanor.arrested") && shop.Day >= (long)start + 6)
            add("eleanorWarned");
        if (shop.Day == VisitFour(state, start)) add("eleanor4");
        if (shop.Day == VisitFive(state, start) && state.Get<int>("eleanor.helped") > 0 && !state.Get<bool>("eleanor.arrested")) add("eleanor5");
    });

    internal static void BeforeLoan(RegistrationPlan plan) => Register(plan, "georgio/visits", (scope, shop, add) =>
    {
        int offset = shop.Day - CharacterCalendar.Start(scope, "georgio");
        string guest = offset switch
        {
            0 => "georgio1", 3 => "georgio1_1", 6 => "georgio_backpack",
            9 when shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.CanScavenge) => "georgio_assistance",
            12 => "georgio2", 16 => "georgio3", 21 => "georgio_luck_intro", 26 => "georgio_luck_sale", 31 => "georgio4", _ => null
        };
        if (guest != null) add(guest);
    });

    internal static void BeforeBail(RegistrationPlan plan)
    {
        Register(plan, "georgio/dumped_waste", (scope, shop, add) =>
        {
            var state = shop.Player.Get<StoryFlags>();
            if (shop.Day >= 3 && state.Get<int>("georgio.nuclearWasteDumped") > 0 && !state.Get<bool>("georgio.wasteVisitQueued") && add("georgio_nuclear_waste"))
                state.Set("georgio.wasteVisitQueued", true);
        });
        Register(plan, "lun/visits", (scope, shop, add) =>
        {
            var state = shop.Player.Get<StoryFlags>();
            var id = (shop.Day - CharacterCalendar.Start(scope, "lun")) switch
            {
                0 => "officerLunVisit", 1 => "officerLunShot", 2 => "lunCriminel", 5 => "officerLunBackOnDuty",
                9 when state.Get<int>("lun.addiction") > 0 => "officerLunSurplus",
                13 when state.Get<int>("lun.addiction") > 0 && !state.Get<bool>("lun.arrested") => "officerLunInspection", _ => null
            };
            if (id != null) add(id);
        });
        Register(plan, "eleanor/first_visits", (scope, shop, add) =>
        {
            if (shop.Player.Get<StoryFlags>().Get<bool>("eleanor.dead")) return;
            switch (shop.Day - CharacterCalendar.Start(scope, "eleanor"))
            {
                case 0: add("eleanorIntro"); break;
                case 2: add("eleanor2"); break;
                case 4: add("eleanor3"); break;
            }
        });
    }

    internal static void AfterBail(RegistrationPlan plan)
    {
        Register(plan, "eleanor/later_visits", (scope, shop, add) =>
        {
            var state = shop.Player.Get<StoryFlags>();
            if (state.Get<bool>("eleanor.dead")) return;
            bool arrested = state.Get<bool>("eleanor.arrested");
            long planBase = state.Get<int>("eleanor.arrestVisit") == 5 ? Day(state, "eleanor.freedDay") : VisitFive(state, CharacterCalendar.Start(scope, "eleanor"));
            long planDay = Day(state, "eleanor.planDay"), savingsDay = Day(state, "eleanor.savingsDoneDay");
            long drive = Day(state, "eleanor.driveDay"), threat = Day(state, "eleanor.threatDay"), choice = Day(state, "eleanor.choiceDay");
            if (planDay < 0 && state.Get<int>("eleanor.helped") > 0 && !arrested && planBase >= 0 && shop.Day >= planBase + 4) add("eleanor6");
            else if (planDay >= 0 && state.Get<int>("eleanor.savings") < 800 && !arrested && shop.Day >= Math.Max(planDay, Day(state, "eleanor.scavDay")) + 4) add("eleanorScav");
            else if (savingsDay >= 0 && drive < 0 && !arrested && shop.Day >= savingsDay + 4) add("eleanor7");
            else if (drive >= 0 && threat < 0 && shop.Day > drive) add("eleanorThreat");
            else if (threat >= 0 && state.Get<int>("eleanor.driveChoice") == 0 && shop.Day > threat) add("eleanor8");
            else if (state.Get<int>("eleanor.driveChoice") != 0 && Day(state, "eleanor.conclusionDay") < 0 && shop.Day >= choice + 2) add("eleanor9");
        });
        Register(plan, "serpico/first_visits", (scope, shop, add) =>
        {
            switch (shop.Day - CharacterCalendar.Start(scope, "serpico"))
            {
                case 0: add("serpico1"); break;
                case 2: add("serpico3"); break;
                case 3: add("serpico4"); break;
                case 6: add("serpico6"); break;
            }
        });
    }

    internal static void Late(RegistrationPlan plan)
    {
        Register(plan, "serpico/reward_visit", (scope, shop, add) =>
        {
            var state = shop.Player.Get<StoryFlags>();
            int choice = state.Get<int>("serpico.documentChoice");
            if (!state.Get<bool>("serpico.reported") && state.Get<bool>("serpico.letterDelivered") && state.Get<int>("serpico.foodKcal") >= 2000 &&
                choice >= 1 && choice <= 3 && shop.Day == (long)CharacterCalendar.Start(scope, "serpico") + 17 + state.Get<int>("serpico.extraNights"))
                add("serpicoConclusion");
        });
        Register(plan, "eleanor/uncle_visit", (scope, shop, add) =>
        {
            if (!shop.Player.Get<StoryFlags>().Get<bool>("eleanor.dead") && shop.Day == (long)CharacterCalendar.Start(scope, "eleanor") + 5)
                add("eleanorUncle");
        });
    }

    private static long Day(StoryFlags state, string key) => state.Get(key, -1);
    private static long VisitFour(StoryFlags state, int start)
    {
        if (!state.Get<bool>("eleanor.uncleReported")) return (long)start + 6;
        long warned = Day(state, "eleanor.warnedDay");
        return warned < 0 ? -1 : warned + 3;
    }
    private static long VisitFive(StoryFlags state, int start)
    {
        long previous = state.Get<int>("eleanor.arrestVisit") == 4 ? Day(state, "eleanor.freedDay") : VisitFour(state, start);
        return previous < 0 ? -1 : previous + 2;
    }

    private static void Register(RegistrationPlan plan, string name, Action<StoryEventScope, ShopSession, Func<string, bool>> generate)
    {
        plan.OnRegister(BuiltInFlows.StoryEvents, writer => writer.Register(StoryEventDefinition.Listen(
            new ResourceId("ps", "story", name), ShopSession.StoreScene, scope =>
            {
                var shop = scope.Scene<ShopSession>();
                if (shop.Get<RunOpening>().Endless) return;
                scope.On(shop.Events.GetEvent<GenerateShopCustomers>(), day => generate(scope, shop, name =>
                {
                    var id = OpeningSchedule.Customer(name);
                    return shop.Catalog.TryGetCustomer(id,out _) && day.TryEnqueue(new ShopVisit(id));
                }));
            }, initiallyActive: true)));
    }
}
