using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Scavenging;
using ProbablyOverhaul.Runtime;

internal static class OptionalCalendarChecks
{
    private abstract class World : IRunWorldCalendar
    {
        public int Day { get; private set; }
        public bool Closed { get; set; }
        public string SnapshotKey => "optional_calendar";
        public void BeginDay(GameRun run) => Day = run.Day;
        public JObject Save() => new() { ["closed"] = Closed };
        public void Restore(JObject data, int day) { Day = day; Closed = data?.Value<bool>("closed") ?? false; }
    }

    private sealed class Events : World, IMarketEventCalendar
    {
        public IReadOnlyList<MarketOccurrence> Entries => Array.Empty<MarketOccurrence>();
        public bool TransitClosed => Closed;
        public bool GridPowerInterrupted => Closed;
        public bool IsActive(ResourceId id) => false;
        public bool OnCooldown(ResourceId id) => false;
        public bool ScheduleFor(MarketEventDefinition def, int start, int duration, bool announced = true, params string[] args) => false;
        public bool ScheduleRumor(ShopCatalog catalog) => false;
        public void GenerateVisitors(ShopSession shop, GenerateShopCustomers queue) { }
    }

    private sealed class Outings : World, IOutingEventCalendar
    {
        private readonly OutingEventDefinition closure;
        private readonly OutingEventDefinition find;
        internal Outings(OutingEventDefinition closure, OutingEventDefinition find)
        { this.closure = closure; this.find = find; }
        public event Action OutingConditionsChanged;
        public void NotifyOutingConditionsChanged() => OutingConditionsChanged?.Invoke();
        public int RemainingOutingDays(ResourceId id) => Closed && id.Equals(closure.Id) ? 1 : 0;
        public void StartOutingEvent(OutingEventDefinition def, int? duration = null)
        {
            if (def != closure) throw new ArgumentException(nameof(def));
            Closed = true;
            NotifyOutingConditionsChanged();
        }
        public IEnumerable<OutingEventDefinition> ActiveOutings(ShopSession shop, ResourceId destination)
        {
            if (!Closed) yield break;
            if (closure.Destination.Equals(destination) && closure.Applies.Value(shop)) yield return closure;
            if (find.Destination.Equals(destination) && find.Applies.Value(shop)) yield return find;
        }
    }

    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    internal static void Run(EventBus bus)
    {
        var destination = new OutsideDestinationDefinition(ResourceId.Parse("optional::outside_destination/field"), "Field", _ => {});
        var closure = new OutingEventDefinition(ResourceId.Parse("optional::outing_event/closure"), destination.Id, "Closed")
            { ClosesDestination = true };
        const int attempts = 7;
        var find = new OutingEventDefinition(ResourceId.Parse("optional::outing_event/salvage"),
            ResourceId.Parse("ps::outside_destination/dumping_ground"), "Extra salvage", effects: new Dictionary<ResourceId,double>
            { [ResourceId.Parse("ps::outing_effect/scav_attempts")] = attempts });
        var openings = new Dictionary<ShopSession, int>();
        var content = new ContentRegistration(new ItemRegistry(), bus);
        bool eventWorld = true;
        var addon = new Mod("optional", plan =>
        {
            plan.OnRegister(BuiltInFlows.OutsideDestinations, w => w.Register(destination));
            plan.OnRegister(BuiltInFlows.OutingEvents, w =>
            {
                w.Register(closure);
                w.Register(find);
                w.Edit(find.Applies).Replace(shop => shop.Get<ShopStorefront>().IsShutterOpen && shop.Player.Get<IPlayerWallet>().Balance == 113);
                w.Edit(closure.Applies).Replace(shop => shop.Player.Get<IPlayerWallet>().Balance == 113);
            });
            plan.OnPostRegister(BuiltInFlows.StartingScenarios, w =>
            {
                w.SetWorldCalendar(() => eventWorld ? new Events() : new Outings(closure, find));
                w.OnShopCreated(shop => shop.Events.Subscribe<OpenedMarketDay>(_ =>
                    openings[shop] = openings.TryGetValue(shop, out int count) ? count + 1 : 1));
            });
        }, null, "ps");
        content.Load(new ContentMod[] { new BaseGameContent(), addon });
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        Check(setup.TrySetSkipIntro(true), "enable travel before the test");
        var request = setup.CreateRequest();
        using (var run = GameRun.Create(request, content))
        {
            var shop = run.Shop;
            Check(shop.GetMarketPrices() == null && shop.GetOutingEvents() == null && openings[shop] == 1 &&
                shop.Catalog.OpenTransit.Value(shop), "Event-only world starts the store and leaves transit open.");
            ((Events)run.Calendar).Closed = true;
            Check(!shop.Catalog.OpenTransit.Value(shop) && shop.Catalog.EnterDestination.Value(shop, destination),
                "Event-only closure gates transit independently of individual destinations.");
            using var saved = GameRun.Restore(run.SaveData(), content);
            Check(!openings.ContainsKey(saved.Shop) && !saved.Shop.Catalog.OpenTransit.Value(saved.Shop),
                "Restoring this shop must retain the closure without delivering its day twice.");
        }

        eventWorld = false;
        using var first = GameRun.Create(request, content);
        var otherSave = first.SaveData();
        first.Shop.Player.Get<IPlayerWallet>().SetBalance(113);
        var runtime = new ItemRuntimeContext(bus);
        first.Mount(runtime);
        first.Shop.Mount(runtime);
        first.Shop.Get<ShopStorefront>().SetShutterOpen(true);
        first.Shop.GetOutingEvents().StartOutingEvent(closure);
        Check(first.Shop.Get<ScavengingConditions>().ExtraAttempts.Value == attempts,
            "Open shop applies the current route bonus.");
        Check(first.Shop.GetMarketPrices() == null && first.Shop.GetMarketEvents() == null &&
            first.Shop.Catalog.OpenTransit.Value(first.Shop) && !first.Shop.Catalog.EnterDestination.Value(first.Shop, destination),
            "Outing-only world closes the affected route without a general transit closure.");
        using var own = GameRun.Restore(first.SaveData(), content);
        Check(own.Shop.Get<ShopStorefront>().IsShutterOpen && own.Shop.GetOutingEvents().ActiveOutings(own.Shop, find.Destination).Contains(find) &&
            own.Shop.Get<ScavengingConditions>().ExtraAttempts.Value == attempts,
            "Restoring the shop derives scavenging conditions from its saved shutter state.");
        Check(!own.Shop.Catalog.EnterDestination.Value(own.Shop, destination) && !openings.ContainsKey(own.Shop),
            "Outing-only calendar restores its dates and per-shop delivery.");
        ((JObject)otherSave["shop"]["components"]).Remove("probablystolen::component/shop_market_day");
        using var second = GameRun.Restore(otherSave, content, null, first.Calendar);
        second.Player.Get<IPlayerWallet>().SetBalance(17);
        Check(openings[second.Shop] == 1 && second.Shop.GetOutingEvents() == first.Shop.GetOutingEvents() &&
            second.Shop.Catalog.EnterDestination.Value(second.Shop, destination) &&
            !first.Shop.Catalog.EnterDestination.Value(first.Shop, destination),
            "Restoring an older second shop delivers its day once, keeps the shared world, and evaluates each visitor independently.");
        second.Mount(runtime);
        second.Shop.Mount(runtime);
        second.Shop.Get<ShopStorefront>().SetShutterOpen(true);
        first.Player.Get<IPlayerWallet>().SetBalance(29);
        second.Player.Get<IPlayerWallet>().SetBalance(113);
        second.Shop.GetOutingEvents().NotifyOutingConditionsChanged();
        Check(first.Shop.Get<ScavengingConditions>().ExtraAttempts.Value == 0 &&
            second.Shop.Get<ScavengingConditions>().ExtraAttempts.Value == attempts &&
            openings[first.Shop] == 1 && openings[second.Shop] == 1,
            "External invalidation recomputes each shop's eligibility without redelivering its market day.");
    }
}
