using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public partial class ShopSession
{
    internal void SetConsoleDay(int day)
    {
        RequireAccess();
        if (run == null || CurrentVisit != null || IsSettlingDay || Get<ShopNightPhases>().IsProcessing) throw new InvalidOperationException("Close the current visit before setting the day.");
        if (day == Day) return;
        run.SetDay(day);
        ResetMorning();
    }
    internal void GiveConsoleItems(ResourceId id, int count, Action<IGameItem> prepare)
    {
        RequireAccess();
        var created = new List<IGameItem>(count);
        try
        {
            for (int i = 0; i < count; i++)
            {
                var item = factory.Create(id);
                created.Add(item);
                prepare(item);
            }
            foreach (var item in created)
            {
                bool placed = false;
                for (int y = 0; !placed && y < Storage.Height; y++)
                    for (int x = 0; !placed && x < Storage.Width; x++) placed = Storage.Place(item, x, y);
                if (!placed) throw new InvalidOperationException("Player inventory is full.");
            }
        }
        catch
        {
            foreach (var item in created)
            {
                if (Storage.Contains(item)) Storage.Export(item);
                item.Destroy();
            }
            throw;
        }
    }
}
