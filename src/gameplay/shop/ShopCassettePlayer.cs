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
        plan.OnRegister(Content.BuiltInFlows.CassetteTracks, writer =>
        {
            foreach (var track in CassetteCatalog.StandardTracks) writer.Register(track);
        });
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
