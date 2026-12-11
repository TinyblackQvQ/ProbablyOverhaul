using System;
using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Shop;

/// <summary>Runs the registered item phases and thermal simulation in one shop's execution scope.</summary>
public sealed class ShopNightPhases : IComponent
{
    private readonly ShopSession shop;
    internal ShopNightPhases(ShopSession shop) => this.shop = shop;
    public bool IsProcessing { get; private set; }

    private void Begin()
    {
        shop.RequireAccess();
        if (IsProcessing) throw new InvalidOperationException("Night processing cannot be reentered.");
        IsProcessing = true;
    }

    public void AdvanceTemperature(int seconds)
    {
        if (seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        Begin();
        try { shop.Temperatures.AdvanceSeconds(seconds); }
        finally { IsProcessing = false; }
    }

    public void RunPhase(NightPhase phase)
    {
        Begin();
        try
        {
            var items = shop.OwnedItems();
            var rules = shop.Catalog.Night;
            switch (phase)
            {
                case NightPhase.Early: rules.Early.Value(shop, items); break;
                case NightPhase.Normal: rules.Normal.Value(shop, items); break;
                case NightPhase.Late: rules.Late.Value(shop, items); break;
                default: throw new ArgumentOutOfRangeException(nameof(phase));
            }
        }
        finally { IsProcessing = false; }
    }
}
