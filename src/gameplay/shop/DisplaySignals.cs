using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Signals of the same kind count together. Publish SignalChanged after changing the channel.</summary>
public interface IDisplaySignal : IItemComponent
{
    ResourceId Signal { get; }
    event Action SignalChanged;
}

public sealed class DisplaySignals : IHostComponentLifetime
{
    private readonly ShopSession shop;
    private readonly Dictionary<ResourceId, int> counts = new();
    private readonly List<IDisplaySignal> signals = new();
    private ShopGrid display;
    private bool dirty = true, closed;
    internal DisplaySignals(ShopSession shop) => this.shop = shop;

    public int Count(ResourceId signal)
    {
        if (closed) throw new ObjectDisposedException(nameof(DisplaySignals));
        var current = shop.GetGrid(ShopArea.DisplayCase);
        if (!ReferenceEquals(display, current))
        {
            ReleaseDisplay();
            display = current;
            display.LayoutChanged += LayoutChanged;
        }
        if (dirty)
        {
            counts.Clear();
            if (signals.Count == 0)
                foreach (var placed in display.Placed)
                    if (placed.Item.TryGet<IDisplaySignal>(out var source))
                    {
                        signals.Add(source);
                        source.SignalChanged += SignalChanged;
                    }
            foreach (var source in signals)
            {
                var channel = source.Signal;
                counts.TryGetValue(channel, out int count);
                counts[channel] = count + 1;
            }
            dirty = false;
        }
        return counts.TryGetValue(signal, out var result) ? result : 0;
    }

    private void SignalChanged() => dirty = true;
    private void LayoutChanged()
    {
        foreach (var source in signals) source.SignalChanged -= SignalChanged;
        signals.Clear();
        counts.Clear();
        dirty = true;
    }
    public void OnRemoved()
    {
        closed = true;
        ReleaseDisplay();
    }
    private void ReleaseDisplay()
    {
        if (display != null) display.LayoutChanged -= LayoutChanged;
        display = null;
        LayoutChanged();
    }
}
