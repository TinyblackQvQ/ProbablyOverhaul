using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Cassette track ID formatting, cross-storage ownership lookup (including cassette player and parked hidden stash), and 3-tier unowned selection matching upstream 101-rev4 <c>CassetteHelper</c>.</summary>
public static class CassetteCatalog
{
    public static int TrackCount => 14;
    public const int StatePristine = 0;
    public const int StateDamaged = 1;
    public const int StateCorrupted = 2;
    public static int InventorUnownedDamagedChance => 4;
    public static int InventorUnownedPristineChance => 2;
    public static int SupplierUnownedDamagedChance => 20;
    public static int SupplierUnownedPristineChance => 10;

    public static string GetCassetteId(int track, int state) =>
        "cassette" + track.ToString(System.Globalization.CultureInfo.InvariantCulture) + state switch
        {
            StateCorrupted => "d",
            StateDamaged => "l",
            _ => string.Empty
        };

    internal static IReadOnlyList<CassetteTrackDefinition> StandardTracks { get; } = Array.AsReadOnly(
        Enumerable.Range(1, TrackCount).Select(track => new CassetteTrackDefinition(
            new ResourceId("ps", "cassette_track", GetCassetteId(track, StatePristine)),
            StockItem.Item(GetCassetteId(track, StatePristine)), StockItem.Item(GetCassetteId(track, StateDamaged)),
            StockItem.Item(GetCassetteId(track, StateCorrupted)))).ToArray());

    public static HashSet<ResourceId> GetOwnedCassettes(ShopSession shop)
    {
        var owned = new HashSet<ResourceId>();
        if (shop == null) return owned;
        void Collect(IGameItem item)
        {
            if (item.TryGet<IMusicCassette>(out _)) owned.Add(item.Definition.Id);
        }
        foreach (var item in shop.OwnedItems()) Collect(item);
        shop.CollectStoredPlayerItems(Collect);
        return owned;
    }

    public static HashSet<string> GetOwnedCassetteIds(ShopSession shop) =>
        GetOwnedCassettes(shop).Where(id => id.Source == ResourceId.VanillaSource)
            .Select(id => id.Id).ToHashSet(StringComparer.Ordinal);

    public static ResourceId? PickCassette(ShopSession shop, int state, bool allowDuplicates, Random random = null) =>
        PickCassette(shop?.Catalog.Results.Get(BuiltInFlows.CassetteTracks) ?? StandardTracks,
            shop?.Catalog.Results.Get(BuiltInFlows.Items), shop, state, allowDuplicates, random);

    internal static ResourceId? PickCassette(IReadOnlyList<CassetteTrackDefinition> tracks, IItemRegistry items,
        ShopSession shop, int state, bool allowDuplicates, Random random)
    {
        var owned = GetOwnedCassettes(shop);
        var candidates = new List<ResourceId>();
        int best = allowDuplicates ? 3 : 2;
        foreach (var track in tracks)
        {
            if (track.Variant(state) is not {} item || items != null && !items.TryGet(item, out _)) continue;
            int rank = owned.Contains(item) ? 3 : 0;
            if (rank == 0)
                for (int other = StatePristine; other <= StateCorrupted; other++)
                    if (other != state && track.Variant(other) is {} alternate && owned.Contains(alternate))
                        rank = Math.Max(rank, other < state ? 2 : 1);
            if (rank > best) continue;
            if (rank < best) candidates.Clear();
            best = rank;
            candidates.Add(item);
        }
        return candidates.Count == 0 ? null : candidates[(random ?? GameplayRandom.Current).Next(candidates.Count)];
    }

    private static string Format(ResourceId? item) => item is not {} id ? null :
        id.Source == ResourceId.VanillaSource ? id.Id : id.FullId;

    public static string PickUnownedCassetteId(ShopSession shop, int state, Random random = null) =>
        Format(PickCassette(shop, state, false, random));

    public static string PickOrRandomCassetteId(ShopSession shop, int state, Random random = null) =>
        Format(PickCassette(shop, state, true, random));

    public static bool RollUnownedCassetteForSale(ShopSession shop, int chance, int state, Random random = null)
    {
        if (shop == null || chance <= 0) return false;
        var rng = random ?? GameplayRandom.Current;
        return (chance >= 100 || rng.Next(100) < chance) && PickCassette(shop, state, false, rng) is {} item &&
            shop.OfferCounterItem(item);
    }
}
