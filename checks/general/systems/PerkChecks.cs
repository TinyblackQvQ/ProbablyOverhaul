using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

static class PerkChecks
{
    private static readonly ResourceId upperLevel = ResourceId.Parse("ps::faction/upper_level");
    private static readonly ResourceId security = ResourceId.Parse("ps::faction/security");
    private static readonly ResourceId sycophant = ResourceId.Parse("ps::perk/sycophant");
    private static readonly ResourceId observer = ResourceId.Parse("test::perk/observer");
    private static readonly ResourceId broken = ResourceId.Parse("test::perk/broken");

    internal static void Run()
    {
        using var events = new EventBus(error => throw error);
        var runtime = new ItemRuntimeContext(events);
        var registration = new ContentRegistration(new ItemRegistry(), events);
        var addon = new Addon();
        Verify.Throws<InvalidOperationException>(() => Player.CreateNew(registration.Perks));
        registration.Load(new ContentMod[] { addon, new BaseContent() });
        Verify.That(registration.Perks.IsReady && registration.Perks.Definitions.Count == 3, "publish perks after their Register/Post phases");
        Verify.Throws<InvalidOperationException>(() => addon.Context.Register(new PerkDefinition(broken)));

        CheckPerkLifecycle(registration.Perks, runtime, addon);
        CheckRollback(registration.Perks, runtime, addon);
        VerifyCleanupRetry(registration.Perks, runtime, addon);
        Console.WriteLine("PERK PASS new game, save/restore, acquired/removed, mounted subscriptions and partial binding rollback.");
    }

    private static void CheckPerkLifecycle(PerkRegistry perks, ItemRuntimeContext runtime, Addon addon)
    {
        using var player = Player.CreateNew(perks, new[] { sycophant, observer, sycophant });
        var marker = player.Get<OwnerMarker>();
        Verify.That(marker.Active && marker.AttachCount == 1 && marker.CreditsAtAttach == 600, "ownership attaches before mounting, once per selected perk");
        var standing = player.Get<PlayerReputation>().ForFaction(upperLevel);
        Verify.That(player.Get<PlayerPerks>().Owned.Count == 2 && standing.Amount == 15, "new-game effects run once per selected perk");
        runtime.Events.Publish(new Probe(player));
        Verify.That(addon.Notifications == 0, "private creation has no runtime subscription");

        player.Mount(runtime);
        player.Mount(runtime);
        standing.Change(8);
        standing.Change(-2);
        var securityStanding = player.Get<PlayerReputation>().ForFaction(security);
        securityStanding.Change(8);
        runtime.Events.Publish(new Probe(player));
        Verify.That(standing.Amount == 23 && securityStanding.Amount == 8 && addon.Notifications == 1,
            "mount binds only upper-level positive changes and subscribes once");

        player.Get<IPlayerWallet>().Add(42);
        var data = player.SaveData();
        using var restored = Player.Restore(perks, JObject.Parse(data.ToString()));
        var restoredMarker = restored.Get<OwnerMarker>();
        Verify.That(marker != restoredMarker && restoredMarker.AttachCount == 1 && restoredMarker.CreditsAtAttach == 642,
            "loading attaches the definition to its new owner after restoring player data");
        var restoredStanding = restored.Get<PlayerReputation>().ForFaction(upperLevel);
        Verify.That(JToken.DeepEquals(data, restored.SaveData()) && restoredStanding.Amount == 23 && !restored.IsMounted,
            "restore keeps settled reputation and perk IDs without reapplying initial awards");
        restored.Mount(runtime);
        restoredStanding.Change(8);
        Verify.That(restoredStanding.Amount == 33 && standing.Amount == 23, "restored gain effects bind per player");
        Verify.That(restored.Get<PlayerPerks>().TryRemove(sycophant) && !restored.Get<PlayerPerks>().TryRemove(sycophant), "remove a selected effect once");
        restoredStanding.Change(8);
        Verify.That(restoredStanding.Amount == 41, "removed multiplier stops applying without changing saved reputation");
        Verify.That(restored.Get<PlayerPerks>().TryAdd(sycophant) && !restored.Get<PlayerPerks>().TryAdd(sycophant), "a newly acquired perk binds once");
        restoredStanding.Change(8);
        Verify.That(restoredStanding.Amount == 51, "runtime grant binds the multiplier without a new-game award");

        runtime.Events.Publish(new Probe(restored));
        restored.Unmount();
        runtime.Events.Publish(new Probe(restored));
        restored.Mount(runtime);
        restoredStanding.Change(8);
        runtime.Events.Publish(new Probe(restored));
        Verify.That(restoredStanding.Amount == 61 && addon.Notifications == 3,
            "unmount releases modifiers and subscriptions before remounting them once");
        Verify.That(restored.Get<PlayerPerks>().TryRemove(observer), "remove listener perk while mounted");
        runtime.Events.Publish(new Probe(restored));
        Verify.That(addon.Notifications == 3, "removal releases the event subscription");
        Verify.That(restoredMarker.AttachCount == 1 && restoredMarker.DetachCount == 1 && marker.Active,
            "runtime transitions preserve ownership and removal affects only that owner");
        restored.Dispose();
        Verify.That(restoredMarker.DetachCount == 1, "removed perk is not detached again");
        player.Dispose();
        Verify.That(marker.DetachCount == 1 && !marker.Active, "destroying a player releases its owned perk");
    }

    private static void VerifyCleanupRetry(PerkRegistry perks, ItemRuntimeContext runtime, Addon addon)
    {
        using var player = Player.CreateNew(perks, new[] { observer });
        addon.FailRelease = true;
        player.Mount(runtime);
        int before = addon.Notifications;
        Verify.Throws<AggregateException>(player.Unmount);
        runtime.Events.Publish(new Probe(player));
        Verify.That(addon.Notifications == before && player.Runtime == runtime,
            "a failed external disposer leaves the retryable binding but releases the other listener");
        player.Unmount();
        Verify.That(player.Runtime == null, "the failed disposer can complete on retry");
    }

    private static void CheckRollback(PerkRegistry perks, ItemRuntimeContext runtime, Addon addon)
    {
        using var player = Player.CreateNew(perks, new[] { observer });
        player.Mount(runtime);
        int before = addon.Notifications;
        Verify.Throws<InvalidOperationException>(() => player.Get<PlayerPerks>().TryAdd(broken));
        var standing = player.Get<PlayerReputation>().ForFaction(upperLevel);
        standing.Change(8);
        runtime.Events.Publish(new Probe(player));
        Verify.That(player.Get<PlayerPerks>().Owned.Count == 1 && standing.Amount == 8 && addon.Notifications == before + 1,
            "failed addition rolls back acquired handles and keeps existing effects");

        using var incomplete = Player.CreateNew(perks, new[] { observer, broken });
        Verify.Throws<InvalidOperationException>(() => incomplete.Mount(runtime));
        runtime.Events.Publish(new Probe(incomplete));
        Verify.That(incomplete.Runtime == null && addon.Notifications == before + 1,
            "failed mount rolls back all subscriptions and leaves the player detached");
    }

    private readonly struct Probe
    {
        internal Player Actor { get; }
        internal Probe(Player actor) => Actor = actor;
    }

    private sealed class BaseContent : ContentMod
    {
        internal BaseContent() : base("ps") { }
        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnRegister(BuiltInFlows.Perks, RegisterPerks);
        }

        private void RegisterPerks(DefinitionWriter<PerkDefinition> context) => context.Register(new PerkDefinition(sycophant,
            bindEffects: effect => effect.Own(effect.Player.Get<PlayerReputation>().ForFaction(upperLevel).AddGainMultiplier(1.25)),
            initializeNew: player => player.Get<PlayerReputation>().ForFaction(upperLevel).ChangeRaw(15)));
    }

    private sealed class OwnerMarker : IComponent
    {
        internal int AttachCount, DetachCount;
        internal long CreditsAtAttach;
        internal bool Active => AttachCount > DetachCount;
    }

    private sealed class ObserverPerk : PerkDefinition
    {
        internal ObserverPerk(Action<PerkBinding> bind) : base(observer, bind) { }
        protected override void OnAttach(Player owner)
        {
            if (!owner.TryGet<OwnerMarker>(out var marker)) owner.Set(marker = new OwnerMarker());
            marker.AttachCount++;
            marker.CreditsAtAttach = owner.Get<IPlayerWallet>().Balance;
        }
        protected override void OnDetach(Player owner) => owner.Get<OwnerMarker>().DetachCount++;
    }

    private sealed class Addon : ContentMod
    {
        internal DefinitionWriter<PerkDefinition> Context { get; private set; }
        internal int Notifications { get; private set; }
        internal bool FailRelease { get; set; }
        internal Addon() : base("test") { }

        public override void ConfigureRegistration(RegistrationPlan plan)
        {
            plan.OnPostRegister(BuiltInFlows.Perks, PostPerkRegister);
        }

        private void PostPerkRegister(DefinitionWriter<PerkDefinition> context)
        {
            Context = context;
            Verify.That(context.Perks.Get(sycophant).Id.Equals(sycophant), "post stage sees earlier definitions");
            context.Register(new ObserverPerk(Subscribe));
            context.Register(new PerkDefinition(broken, effect => {
                effect.Own(effect.Player.Get<PlayerReputation>().ForFaction(upperLevel).AddGainMultiplier(2));
                Subscribe(effect);
                throw new InvalidOperationException("Binding fixture failure.");
            }));
        }

        private void Subscribe(PerkBinding effect)
        {
            effect.Own(effect.Runtime.Events.Subscribe<Probe>(probe =>
            {
                if (ReferenceEquals(probe.Actor, effect.Player)) Notifications++;
            }));
            if (FailRelease)
                effect.OnRelease(() =>
                {
                    if (!FailRelease) return;
                    FailRelease = false;
                    throw new InvalidOperationException("Transient external cleanup failure.");
                });
        }
    }
}
