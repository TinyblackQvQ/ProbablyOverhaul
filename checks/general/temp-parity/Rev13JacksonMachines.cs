// TEMP-PARITY: REV13 StoreClientList.PlaceInventorInventory and PreBuiltItemHelper.CreateProjector.
using System;
using System.Linq;
using System.Reflection;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

internal static partial class Rev13ReviewChecks
{
    private sealed class JacksonSupplyRoll : Random
    {
        private readonly int roll;
        public JacksonSupplyRoll(int roll) : base(37) => this.roll = roll;
        public override int Next(int min, int max) =>
            min == 1 && max == 101 ? roll : base.Next(min, max);
    }

    private static void CheckJacksonMachines(ContentRegistration content, ItemRuntimeContext runtime)
    {
        var random = typeof(GameplayRandom).GetField("random", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (var (day, roll, owns, projector, coordinator) in new[] {
            (9, 1, false, false, false), (10, 10, false, true, false),
            (14, 14, false, true, false), (15, 40, false, false, true),
            (15, 41, false, false, false), (15, 1, true, false, false) })
        {
            using var run = NewRun(content, "apprentice", "normal", true);
            run.Mount(runtime);
            var shop = run.Shop;
            shop.Mount(runtime);
            run.SetDay(day);
            if (owns)
                foreach (string key in new[] { "mirage_projector", "storage_coordinator" })
                    Check(shop.Counter.PlaceInFirstSpace(content.ItemFactory.Create(Id("item/" + key))),
                        "Jackson fixture could not place the owned " + key);
            shop.Get<ShopStorefront>().SetShutterOpen(true);
            var visit = new ShopVisit(Id("customer/inventor"));
            shop.Get<ShopVisitQueue>().Enqueue(visit, next: true);
            var previous = random.GetValue(null);
            try
            {
                random.SetValue(null, new JacksonSupplyRoll(roll));
                Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == visit, "Jackson did not arrive");
            }
            finally { random.SetValue(null, previous); }
            var offer = VisitTradeStock.Items(shop.CurrentVisit).SingleOrDefault(it => it.Definition.Id.Equals(Id("item/mirage_projector")));
            Check((offer != null) == projector, $"Projector stock on day {day}, roll {roll}, owned {owns}");
            if (offer != null)
                Check(offer.Components.Contents.PhysicalChildren.Single().Definition.Id.Equals(Id("item/postit")), "Jackson supplies the projector with its instructions");
            Check(VisitTradeStock.Items(shop.CurrentVisit).Count(it => it.Definition.Id.Equals(Id("item/storage_coordinator"))) == (coordinator ? 1 : 0),
                $"Coordinator stock on day {day}, roll {roll}, owned {owns}");
        }
        Console.WriteLine("REV13 Jackson projector and coordinator supply checks passed.");
    }
}
