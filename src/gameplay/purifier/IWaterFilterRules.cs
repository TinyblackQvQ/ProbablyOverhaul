using System.Collections.Generic;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Gameplay;

/// <summary>Read-only inspection contract exposing a water filter cartridge's pore-size threshold and active rules.</summary>
public interface IWaterFilterRules : IItemComponent
{
    /// <summary>Minimum particle size captured when constructed from a pore-size threshold, if defined.</summary>
    int? MinimumParticleSize { get; }

    /// <summary>Ordered per-substance filtration rules evaluated by this filter, or null when derived solely from <see cref="MinimumParticleSize"/>.</summary>
    IReadOnlyList<WaterFilterRule> Rules { get; }
}
