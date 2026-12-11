using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

internal static class CassettePlaybackChecks
{
    private static readonly ResourceId Tape = ResourceId.Parse("audio_test::item/tape");
    private static readonly ResourceId Track = ResourceId.Parse("audio_test::sound/track");

    private sealed class TestTape : IMusicCassette, ISharableComponent
    {
        ResourceId IMusicCassette.Track => Track;
    }

    private sealed class Deck : ContentMod
    {
        internal Deck() : base("ps") {}
        public override void ConfigureRegistration(RegistrationPlan plan) => ShopCassettePlayer.Register(plan);
    }

    private sealed class Contributor : ContentMod
    {
        internal Contributor() : base("audio_test", "ps") {}
        public override void ConfigureRegistration(RegistrationPlan plan) =>
            plan.OnRegister(BuiltInFlows.Items, writer => writer.Register(new ItemDefinition(Tape, ShapeGrid.SingleCell,
                builder => builder.Add<IMusicCassette>(new TestTape()))));
    }

    internal static void Run()
    {
        using var events = new EventBus(error => throw error);
        var content = new ContentRegistration(new ItemRegistry(), events);
        content.Load(new ContentMod[] { new Deck(), new Contributor() });
        using var player = Player.CreateNew(content);
        using var initial = new ShopSession(player, content.ItemFactory, content.Shop);
        initial.AddStartingItem(Tape, ShopArea.CassetteStorage);
        initial.AddStartingItem(Tape, ShopArea.Counter);
        var source = initial.Counter.Placed.Single();
        Check(initial.TryStow(ShopArea.Counter, source.OriginIndex % initial.Counter.Width,
            source.OriginIndex / initial.Counter.Width, ShopArea.CassetteDeck), "Insert an externally defined cassette.");
        var deck = initial.Get<ShopCassettePlayer>();
        deck.TogglePlay();
        Check(deck.State == CassettePlayback.Playing && deck.Track.Equals(Track), "Playback must use the cassette's declared track.");

        using var secondOwner = Player.CreateNew(content);
        using var second = new ShopSession(secondOwner, content.ItemFactory, content.Shop);
        second.ReadData(initial.SaveData());
        var playing = second.Get<ShopCassettePlayer>();
        Check(playing.State == CassettePlayback.Playing && playing.Track.Equals(Track), "Playing state must survive reload.");
        playing.TogglePlay();

        using var thirdOwner = Player.CreateNew(content);
        using var restored = new ShopSession(thirdOwner, content.ItemFactory, content.Shop);
        restored.ReadData(second.SaveData());
        var playback = restored.Get<ShopCassettePlayer>();
        Check(playback.State == CassettePlayback.Paused && playback.Track.Equals(Track), "Restore the paused track without restarting it.");
        playback.TogglePlay();
        var slot = restored.GetGrid(ShopArea.CassetteDeck);
        var storage = restored.GetGrid(ShopArea.CassetteStorage);
        var active = slot.Placed.Single();
        var existing = storage.Placed.Single();
        int x = active.OriginIndex % slot.Width, y = active.OriginIndex / slot.Width;
        int occupiedX = existing.OriginIndex % storage.Width, occupiedY = existing.OriginIndex / storage.Width;
        Check(!restored.TryMove(ShopArea.CassetteDeck, x, y, ShopArea.CassetteStorage, occupiedX, occupiedY) &&
            ReferenceEquals(slot.GetItem(x,y), active.Item) && ReferenceEquals(storage.GetItem(occupiedX,occupiedY), existing.Item) &&
            playback.State == CassettePlayback.Playing, "An occupied cell must preserve both tapes and the playing track.");
        Check(restored.TryStow(ShopArea.CassetteDeck, x, y, ShopArea.CassetteStorage) &&
            !slot.Placed.Any() && storage.Contains(active.Item) && storage.Contains(existing.Item), "Return the last tape to an available cell.");
        playback.Step(true);
        Check(playback.State == CassettePlayback.Stopped, "After removal, the deck cannot advance or keep playing.");
        playback.TogglePlay();
        Check(playback.State == CassettePlayback.Stopped, "An empty deck cannot start playback.");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
