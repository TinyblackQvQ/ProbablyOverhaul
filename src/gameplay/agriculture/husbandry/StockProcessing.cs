using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Nutrition;

namespace ProbablyOverhaul.Agriculture;

internal static class StockProcessing
{
    internal static ISlotStorageOwner OuterHolder(IGameItem item)
    {
        var holder = item.ImmediateHolder();
        while (holder is IItemOwnedComponent parent) holder = parent.Owner.ImmediateHolder();
        return holder;
    }

    // Reserve actual shapes and whole portions before consuming the source. Generated cuts are lazy, so even
    // an exceptionally large animal stops at the first piece that cannot fit in the available destinations.
    internal static bool Cut(IGameItem source, IHarvestableStock stock, IItemFactory factory, AnimalEnclosure tray,
        IFeedReceiver receiver, bool feedAll, IReadOnlyList<AnimalEnclosure> overflow, IAnimalHarvestLedger ledger)
    {
        var pendingFeed = new List<IGameItem>();
        var made = new List<IGameItem>();
        int free = receiver?.RemainingCalories ?? 0;
        bool replacesTrayItem = tray.Contains(source);
        var origin = replacesTrayItem ? tray : AnimalEnclosure.Of(source);
        SlotPlacement original = default;
        bool placed = origin.Storage != null && origin.Storage.TryGetPlacement(source, out original);
        int rotation = placed ? source.Shape.Rotation : 0;
        bool lifted = false;
        if (replacesTrayItem)
        {
            if (!origin.Storage.TryExport(original.MainIndex, out _)) return false;
            lifted = true;
        }
        bool committed = false;
        try
        {
            foreach (var piece in stock.CreateCuts(factory))
            {
                made.Add(piece);
                if (receiver != null && (feedAll || piece.TryGet<IHarvestProduct>(out var product) && product.RouteToFishFeed) &&
                    piece.TryGet<IItemCalories>(out var food) && food.Calories is int kcal && kcal > 0 && kcal <= free)
                {
                    free -= kcal; pendingFeed.Add(piece); continue;
                }
                if (!Place(piece, tray, overflow)) return false;
            }
            // In a separate enclosure a full tray leaves even the source's attachment untouched.
            if (placed && !lifted)
            {
                if (!origin.Storage.TryGetPlacement(source, out var current) || current.MainIndex != original.MainIndex ||
                    !origin.Storage.TryExport(original.MainIndex, out _)) return false;
                lifted = true;
            }
            if (pendingFeed.Count > 0 && !receiver.TryStoreCuts(pendingFeed)) return false;
            var land = stock.Habitat == StockHabitat.Land;
            try { source.Destroy(); }
            finally
            {
                committed = source.Lifecycle == ItemLifecycle.Destroyed;
                if (committed)
                {
                    try { DestroyCuts(pendingFeed); }
                    finally { if (land) ledger?.RecordAnimalButchered(); }
                }
            }
            return true;
        }
        finally
        {
            if (!committed)
            {
                try { DestroyCuts(made); }
                finally
                {
                    if (lifted && source.Lifecycle == ItemLifecycle.Alive)
                    {
                        int slot = original.OriginIndex - origin.Grid.Start;
                        if (!origin.Storage.TryPutGrid(source, origin.Grid, slot % origin.Grid.Width, slot / origin.Grid.Width, rotation))
                            throw new InvalidOperationException("Cannot return source to its grid.");
                    }
                }
            }
        }
    }
    private static void DestroyCuts(List<IGameItem> cuts)
    {
        List<Exception> errors = null;
        foreach (var cut in cuts)
        {
            try { cut.Destroy(); }
            catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        }
        if (errors != null) throw new AggregateException(errors);
    }

    private static bool Place(IGameItem piece, AnimalEnclosure tray, IReadOnlyList<AnimalEnclosure> overflow)
    {
        if (tray.TryPlace(piece)) return true;
        if (overflow != null) foreach (var other in overflow) if (other.TryPlace(piece)) return true;
        return false;
    }
}
