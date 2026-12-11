using ProbablyOverhaul.Players;
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Trading;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static partial class LouVisits
{
    // Installed on visits participating in the transmitter and donation storyline.
    private sealed class LouEncounter : IComponent { }
    private sealed class LouDonations : IDonationOffer
    {
        internal static readonly LouDonations Instance = new();
        public long? CreditValue(IComponentHost donor, IGameItem item) => Math.Max(0, item.UnitValue);
    }

    private static void EnableDonations(ShopVisit visit)
    {
        visit.Set<IDonationOffer>(LouDonations.Instance);
        if (visit.TryGet<IBargaining>(out var bargain)) visit.Remove(bargain);
    }

    private sealed class LouDismissal : ICounterDismissal
    {
        public bool Intercept(ShopSession s, ShopVisit v)
        {
            if (v.Data.Value<bool>("collecting")) return Jump(s, v, v.Data.Value<bool>("revealed") ? "trap_result" : "demand_result");
            if (v.Customer.Id == "louDisguise" && !v.Data.Value<bool>("unmasked") && !v.Data.Value<bool>("revealed"))
                return Jump(s, v, "refuse1");
            return false;
        }
    }

    private static bool Jump(ShopSession s, ShopVisit v, string line, bool flushLeave = false)
    {
        if (s.CurrentVisit != v || !v.TryGet<IConversation>(out var model)) return false;
        if (s.Get<DialogueSession>().TryContinueAt(model, line, flushLeave)) return true;
        s.Get<DialogueSession>().Close();
        model.Cursor = line;
        model.Finished = false;
        s.Get<DialogueSession>().Open(model, () => s.TryDismissCustomer());
        // Resume skips entry effects. This cursor was selected by a new player action.
        s.Get<DialogueSession>().Current.Enter?.Invoke();
        return true;
    }

    private sealed class LouShopEvents : IDisposable
    {
        private readonly ShopSession shop;
        private readonly ShopTravel travel;
        private readonly ShopCounterTrade counter;
        private readonly IDisposable arrival, departure;
        private ShopVisit watching;
        private ShopGrid frontGrid, counterGrid;
        private double remaining;
        internal LouShopEvents(ShopSession shop)
        {
            this.shop = shop;
            travel = shop.Get<ShopTravel>();
            counter = shop.Get<ShopCounterTrade>();
            arrival = shop.CustomerArrived.Subscribe(_ => Watch());
            departure = shop.CustomerDeparted.Subscribe(_ => Stop());
            travel.DestinationChanged += Travel;
            counter.DealAccepted += Deal;
            Watch();
        }
        private void Travel() { if (travel.IsOutside) CollectLocker(shop); }
        private void Deal(ShopVisit v, TradeDirection direction)
        {
            if (direction != TradeDirection.PlayerSells || !v.TryGet<LouEncounter>(out _) || !v.TryGet<IDonationOffer>(out _) || !v.Data.Value<bool>("collecting")) return;
            bool trap = v.Data.Value<bool>("revealed");
            bool enough = v.Data.Value<long>("given") >= (trap ? 500 : Demand(shop));
            bool liked = v.Data.Value<bool>("likedInDeal");
            v.Data.Remove("likedInDeal");
            string next = trap ? (enough ? "trap_result" : "trap_more") :
                enough ? "demand_result" : liked ? "demand_more" : "demand_remaining";
            Jump(shop, v, next);
        }
        private void Watch()
        {
            Stop();
            var v = shop.CurrentVisit;
            if (v == null || Day(shop, "reveal") >= 0 || !v.TryGet<LouEncounter>(out _)) return;
            watching = v;
            frontGrid = shop.FrontCounter;
            counterGrid = shop.Counter;
            frontGrid.LayoutChanged += Check;
            counterGrid.LayoutChanged += Check;
            Check();
        }
        private bool Exposed() => shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Equals(LouItems.Transmitter)) ||
            shop.Counter.Placed.Any(p => p.Item.Definition.Id.Equals(LouItems.Transmitter));
        private void Check()
        {
            if (remaining > 0 || !Exposed()) return;
            remaining = .3;
            shop.FixedStep += Tick;
        }
        private void Tick(double elapsed)
        {
            remaining -= elapsed;
            if (remaining > 0) return;
            shop.FixedStep -= Tick;
            var v = watching;
            if (v == null || v != shop.CurrentVisit || v.Data.Value<bool>("security.resolved") || !Exposed()) return;
            Stop();
            Stamp(shop, "reveal");
            v.Data["revealed"] = true;
            if (v.TryGet<ICounterBarter>(out var pendingBarter) && pendingBarter is ICounterBarterOffer offer) offer.Cancel();
            v.DisplayName = shop.Texts.Bind(LouName, "name");
            EnableDonations(v);
            v.Get<VisitTrading>().RequireVariety = false;
            v.Get<VisitTrading>().RefusesContraband = false;
            v.Get<VisitTrading>().Budget = null;
            foreach (var item in shop.OwnedItems().Where(i => i.Definition.Id.Equals(LouItems.Transmitter))) item.Destroy();
            Jump(shop, v, "reveal1", flushLeave: true);
        }
        private void Stop()
        {
            if (watching == null) return;
            frontGrid.LayoutChanged -= Check;
            counterGrid.LayoutChanged -= Check;
            if (remaining > 0) shop.FixedStep -= Tick;
            remaining = 0;
            watching = null;
        }
        public void Dispose()
        {
            Stop();
            arrival.Dispose();
            departure.Dispose();
            travel.DestinationChanged -= Travel;
            counter.DealAccepted -= Deal;
        }
    }

    private static DialogueLine DonationLine(ShopSession s, ShopVisit v, string cursor)
    {
        var name = s.Texts.Bind(LouName, "name");
        bool trap = v.Data.Value<bool>("revealed");
        string prefix = trap ? "trap" : "demand";
        long given = v.Data.Value<long>("given");
        int target = trap ? 500 : Demand(s);
        long rest = Math.Max(0, target - given);
        DialogueLine Line(string field, string next = null, Action enter = null, params object[] args) =>
            new(name, Say(s, "lou_" + field, args), next) { Enter = enter };
        void SettleTrap(bool won)
        {
            if (Day(s, "trap") >= 0) return;
            Stamp(s, "trap");
            if (won) { Stamp(s, "trap_won"); QueueNews(s, "louWarehouseShootout"); }
        }
        if (cursor.StartsWith("reveal"))
        {
            int i = int.Parse(cursor.Substring(6));
            return Line("reveal_" + i, i < 6 ? "reveal" + (i+1) : "trap_wait");
        }
        if (cursor == prefix + "_wait")
            return new DialogueLine(name, Say(s, "lou_" + cursor), null, null,
                new DialogueChoice(Say(s, "lou_" + prefix + "_choice_done"), prefix + "_result"))
                { AllowsTrade = true, AllowsDismiss = true, Enter = () => v.Data["collecting"] = true };
        if (cursor == "trap_more") return Line("trap_more", "trap_wait");
        if (cursor == "demand_more") return Line("demand_progress", "demand_remaining");
        if (cursor == "demand_remaining") return Line("demand_remaining", "demand_wait", null, rest);
        if (cursor == prefix + "_result")
        {
            if (trap) return Line(rest == 0 ? "trap_enough_1" : "trap_short_1", rest == 0 ? "trap_won" : "trap_pay",
                () => { v.Data["collecting"] = false; if (rest == 0) SettleTrap(true); });
            if (rest == 0) return Line("demand_enough", "demand_even", () =>
            { v.Data["collecting"] = false; Stamp(s, "demand"); QueueNews(s, "louAdmiralAssassinated"); });
            return Line("demand_short", "demand_payment", () =>
            {
                v.Data["collecting"] = false;
                Stamp(s, "demand");
                long cash = Math.Min(s.Player.Get<IPlayerWallet>().Balance, rest);
                if (cash + given < target / 2) { v.Data["payment"] = "demand_bomb1"; return; }
                s.Player.Get<IPlayerWallet>().Add(-cash);
                v.Data["payment"] = cash < rest ? "demand_cash_all" : "demand_cash";
                QueueNews(s, "louAdmiralAssassinated");
            }, rest);
        }
        if (cursor == "trap_pay") return new DialogueLine(name, Say(s, "lou_trap_credits", rest), null, null,
            new DialogueChoice(Say(s, "lou_trap_choice_pay", rest), "trap_paid", () =>
            { s.Player.Get<IPlayerWallet>().Add(-rest); SettleTrap(true); }, () => s.Player.Get<IPlayerWallet>().Balance >= rest),
            new DialogueChoice(Say(s, "decline"), "trap_declined", () => SettleTrap(false)));
        if (cursor == "trap_paid") return Line("trap_enough_1", "trap_won");
        if (cursor == "trap_won") return Line("trap_enough_2");
        if (cursor == "trap_declined") return Line("trap_short_2");
        if (cursor == "demand_payment") cursor = v.Data.Value<string>("payment");
        if (cursor == "demand_cash" || cursor == "demand_cash_all") return Line(cursor, "demand_even");
        if (cursor == "demand_even") return Line(cursor);
        if (cursor.StartsWith("demand_bomb"))
        {
            int i = int.Parse(cursor.Substring(11));
            return new DialogueLine(name, Say(s, "lou_demand_bomb_" + i), i < 4 ? "demand_bomb" + (i+1) : null,
                i == 4 ? () => BeginEnding(s, "lou_bombed_debt") : null);
        }
        throw new ArgumentException("Unknown Lou donation line: " + cursor);
    }
}
