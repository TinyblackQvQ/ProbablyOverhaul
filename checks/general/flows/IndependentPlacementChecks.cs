using System;
using Orchard;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

internal static class IndependentPlacementChecks
{
    internal static void Run()
    {
        var boxId = ResourceId.Parse("fixture::item/independent_box");
        var partId = ResourceId.Parse("fixture::item/part");
        var registry = new ItemRegistry();
        registry.Register(IndependentBox.Definition(boxId));
        registry.Register(new ItemDefinition(partId, ShapeGrid.SingleCell));
        var factory = new ItemFactory(registry);
        using var container = factory.Create(boxId);
        using var part = factory.Create(partId);
        var box = (IndependentBox)container.Storage;
        int commits = 0;
        bool Place()
        {
            using var reservation = new ItemResourceReservation(1, commit => { if (commit) commits++; });
            return part.Components.PlaceWithReservation(reservation, () => container.Storage.TryPutItem(part, 0));
        }

        box.Locked = true;
        Check(!Place() && commits == 0 && !part.IsHeld(), "An external inventory's temporary holder must not settle a refused placement.");

        box.Locked = false;
        var rejection = new InvalidOperationException("External placement rejected after the local write.");
        box.AfterInsert = _ => throw rejection;
        try { Place(); throw new Exception("Expected an external placement exception."); }
        catch (InvalidOperationException error) when (ReferenceEquals(error, rejection)) { }
        Check(commits == 0 && !part.IsHeld(), "Removing the rejected item during rollback leaves the reservation uncommitted.");

        box.FailRemoval = true;
        try { Place(); throw new Exception("Expected placement and rollback exceptions."); }
        catch (AggregateException errors) when (errors.InnerExceptions.Count == 2) { }
        Check(commits == 1 && ReferenceEquals(part.ImmediateHolder(), box), "A failed rollback that retains the item settles its reservation exactly once.");
        box.FailRemoval = false;
        Check(container.Storage.TryExportItem(0, out _), "Withdraw the retained item before a normal placement.");

        int observed = 0;
        box.AfterInsert = null;
        part.Components.InformationChanged += () => observed = commits;
        Check(Place() && commits == 2 && observed == 2, "A normal external placement settles before notifying the item observer.");
        Console.WriteLine("INDEPENDENT PLACEMENT PASS refusal, rollback, retained item and successful placement.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
