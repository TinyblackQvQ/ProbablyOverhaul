using System;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Groups the available condition variants of one track for stock and loot selection.</summary>
public sealed class CassetteTrackDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public ResourceId? Pristine { get; }
    public ResourceId? Damaged { get; }
    public ResourceId? Corrupted { get; }

    public CassetteTrackDefinition(ResourceId id, ResourceId? pristine, ResourceId? damaged, ResourceId? corrupted)
    {
        if (id.Kind != "cassette_track") throw new ArgumentException("Expected a cassette_track ID.", nameof(id));
        Id = id;
        Pristine = Item(pristine);
        Damaged = Item(damaged);
        Corrupted = Item(corrupted);
    }

    public ResourceId? Variant(int state) => state switch
    {
        CassetteCatalog.StatePristine => Pristine,
        CassetteCatalog.StateDamaged => Damaged,
        CassetteCatalog.StateCorrupted => Corrupted,
        _ => null
    };

    private static ResourceId? Item(ResourceId? id) => id == null || id.Value.Kind == "item" ? id
        : throw new ArgumentException("A cassette variant must be an item ID.");
}
