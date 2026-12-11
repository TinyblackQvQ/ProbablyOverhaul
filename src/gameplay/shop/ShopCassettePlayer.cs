using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Items;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Shop;

public enum CassettePlayback { Stopped, Playing, Paused }

/// <summary>Playback belongs to the shop's cassette deck. A mounted audio presenter plays the requested track.</summary>
public sealed class ShopCassettePlayer : IHostStateComponent
{
    private static readonly ResourceId SnapshotId = new("probablystolen", "component", "cassette_playback");
    ResourceId IHostStateComponent.StateId => SnapshotId;

    internal static void Register(Content.RegistrationPlan plan)
    {
        plan.OnRegister(Content.BuiltInFlows.Audio, writer =>
            writer.OnShopCreated(static shop => shop.Set(new ShopCassettePlayer(shop.GetGrid(ShopArea.CassetteDeck)))));
        plan.OnRegister(Content.BuiltInFlows.Items, writer =>
        {
            writer.Edit(writer.Shop.AreaAdmission(ShopArea.CassetteDeck)).Replace(static item => item.TryGet<IMusicCassette>(out _));
            writer.Edit(writer.Shop.AreaAdmission(ShopArea.CassetteStorage)).Replace(static item => item.TryGet<IMusicCassette>(out _));
        });
    }

    private readonly ShopGrid cassettes;
    private int version = -1, index;
    private IGameItem[] cassettesBySlot = Array.Empty<IGameItem>();
    internal IGameItem PlayingCassette => State == CassettePlayback.Stopped ? null : cassettesBySlot[index];
    public CassettePlayback State { get; private set; }
    public Resources.ResourceId Track { get; private set; }
    internal int PlayRequest { get; private set; }

    internal ShopCassettePlayer(ShopGrid cassettes) => this.cassettes = cassettes;

    internal void Refresh()
    {
        if (version == cassettes.PlacementVersion) return;
        version = cassettes.PlacementVersion;
        var previous = index < cassettesBySlot.Length ? cassettesBySlot[index] : null;
        cassettesBySlot = cassettes.Placed.Select(p => p.Item).ToArray();
        if (State == CassettePlayback.Stopped) return;
        int found = previous == null ? -1 : Array.IndexOf(cassettesBySlot,previous);
        if (found < 0 && index < cassettesBySlot.Length && cassettesBySlot[index].Get<IMusicCassette>().Track.Equals(Track)) found=index;
        if (found < 0) found = Array.FindIndex(cassettesBySlot,tape => tape.Get<IMusicCassette>().Track.Equals(Track));
        if (cassettesBySlot.Length == 0) Stop();
        else if (found >= 0) index = found;
        else Select(Math.Min(index, cassettesBySlot.Length - 1), State);
    }

    public void TogglePlay()
    {
        Refresh();
        if (State == CassettePlayback.Stopped) { if (cassettesBySlot.Length > 0) Select(0, CassettePlayback.Playing); }
        else State = State == CassettePlayback.Playing ? CassettePlayback.Paused : CassettePlayback.Playing;
    }

    public void Step(bool forward)
    {
        Refresh();
        if (State != CassettePlayback.Stopped)
            Select((index + (forward ? 1 : cassettesBySlot.Length - 1)) % cassettesBySlot.Length, CassettePlayback.Playing);
    }

    public void Stop() => State = CassettePlayback.Stopped;

    private void Select(int number, CassettePlayback state)
    {
        index = number;
        Track = cassettesBySlot[index].Get<IMusicCassette>().Track;
        State = state;
        PlayRequest++;
    }

    JObject IHostStateComponent.SaveState(IItemFactory factory)
    {
        Refresh();
        return State == CassettePlayback.Stopped ? null : new JObject { ["track"] = Track.FullId, ["index"] = index, ["playing"] = State == CassettePlayback.Playing };
    }

    void IHostStateComponent.RestoreState(JObject data, IItemFactory factory)
    {
        State = CassettePlayback.Stopped;
        Track = default;
        index = 0; version = -1;
        PlayRequest++;
        if (data == null) return;
        State = data.Value<bool>("playing") ? CassettePlayback.Playing : CassettePlayback.Paused;
        Track = Resources.ResourceId.Parse((string)data["track"]);
        index = Math.Max(0, data.Value<int>("index"));
        Refresh();
    }
}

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

    public static HashSet<string> GetOwnedCassetteIds(ShopSession shop)
    {
        var owned = new HashSet<string>(StringComparer.Ordinal);
        if (shop == null) return owned;
        foreach (var item in shop.OwnedItems())
            if (item.TryGet<IMusicCassette>(out _))
                owned.Add(item.Definition.Id.Id);
        if (shop.TryGet<Scavenging.DumpingGroundStashHost>(out var host))
            foreach (var item in host.EnumerateParkedItemsRecursive(includeActiveOutingStash: true))
                if (item.TryGet<IMusicCassette>(out _))
                    owned.Add(item.Definition.Id.Id);
        return owned;
    }

    public static string PickUnownedCassetteId(ShopSession shop, int state, Random random = null)
    {
        var owned = GetOwnedCassetteIds(shop);
        var unownedTrack = new List<string>();
        var worseOnly = new List<string>();
        var betterOwned = new List<string>();
        int tracks = TrackCount;
        for (int track = 1; track <= tracks; track++)
        {
            string candidate = GetCassetteId(track, state);
            if (owned.Contains(candidate)) continue;
            bool hasBetter = false;
            bool hasWorse = false;
            for (int other = StatePristine; other <= StateCorrupted; other++)
            {
                if (other == state || !owned.Contains(GetCassetteId(track, other))) continue;
                if (other < state) hasBetter = true;
                else hasWorse = true;
            }
            if (hasBetter) betterOwned.Add(candidate);
            else if (hasWorse) worseOnly.Add(candidate);
            else unownedTrack.Add(candidate);
        }
        var bucket = unownedTrack.Count > 0 ? unownedTrack : worseOnly.Count > 0 ? worseOnly : betterOwned;
        if (bucket.Count == 0) return null;
        return bucket[(random ?? Gameplay.GameplayRandom.Current).Next(bucket.Count)];
    }

    public static string PickOrRandomCassetteId(ShopSession shop, int state, Random random = null)
    {
        var rng = random ?? Gameplay.GameplayRandom.Current;
        return PickUnownedCassetteId(shop, state, rng) ?? GetCassetteId(rng.Next(1, TrackCount + 1), state);
    }

    public static bool RollUnownedCassetteForSale(ShopSession shop, int chance, int state, Random random = null)
    {
        if (shop == null || chance <= 0) return false;
        var rng = random ?? Gameplay.GameplayRandom.Current;
        if (chance < 100 && rng.Next(100) >= chance) return false;
        string picked = PickUnownedCassetteId(shop, state, rng);
        if (string.IsNullOrEmpty(picked)) return false;
        var id = Gameplay.StockItem.Item(picked);
        if (!shop.Catalog.Results.Get(Content.BuiltInFlows.Items).TryGet(id, out _)) return false;
        shop.OfferCounterItem(id);
        return true;
    }
}
