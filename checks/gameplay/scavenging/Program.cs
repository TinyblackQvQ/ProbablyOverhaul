using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Medical;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scavenging;

var bandage = ResourceId.Parse("ps::item/hemostatic_bandage_item");
foreach (bool installInjuries in new[] { false, true })
{
    using var bus = new EventBus(e => throw e);
    var content = new ContentRegistration(new ItemRegistry(), bus);
    var observer = new Observer(bandage, installInjuries);
    content.Load(new ContentMod[] { new Stock(installInjuries), observer });
    using var item = content.ItemFactory.Create(bandage);
    using var player = Player.CreateNew(content.Perks);
    using var other = Player.CreateNew(content.Perks);
    Check(item.Get<IDressingMaterial>().Healing == 1);
    if (!installInjuries)
    {
        Check(!item.TryGet<IPlayerItemUse>(out _) && !player.Properties.TryGet(ScavengingInjuries.Condition, out _));
        continue;
    }
    var use = item.Get<IPlayerItemUse>();
    ScavengingInjuries.Injure(player, 7);
    var wound = player.Properties.GetProperty(ScavengingInjuries.Condition);
    wound.SetModifier(observer, new WoundCondition(2, true));
    Check(!use.CanUse(player) && !use.TryUse(player) && item.Lifecycle == ItemLifecycle.Alive);
    using var restored = Player.Restore(content.Perks, player.SaveData());
    Check(ScavengingInjuries.Read(restored).Severity == 7 && !ScavengingInjuries.Read(restored).Stable);
    wound.RemoveModifier(observer);
    observer.Blocked = true;
    Check(!use.CanUse(player) && !use.TryUse(player));
    observer.Blocked = false;
    Check(use.TryUse(player) && observer.Uses == 1 && item.Lifecycle == ItemLifecycle.Destroyed);
    Check(wound.Value.Stable && wound.Value.Severity == 6 && ScavengingInjuries.Read(other).Severity == 0);
}
Console.WriteLine("Scavenging PASS independent medical stock, injury ownership, save/restore, modifiers and registration hooks.");

static void Check(bool condition)
{
    if (!condition) throw new Exception("Scavenging contract failed.");
}

sealed class Stock : ContentMod
{
    private readonly bool injuries;
    internal Stock(bool injuries) : base(ResourceId.VanillaSource) => this.injuries = injuries;
    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Categories, w => w.RegisterCategory("medical"));
        DressingMaterials.Configure(plan);
        if (injuries) ScavengingInjuries.Configure(plan);
    }
}

sealed class Observer : ContentMod
{
    private readonly ResourceId item;
    private readonly bool enabled;
    internal bool Blocked;
    internal int Uses;
    internal Observer(ResourceId item, bool enabled) : base("observer", ResourceId.VanillaSource)
    { this.item = item; this.enabled = enabled; }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        if (!enabled) return;
        plan.OnPostRegister(BuiltInFlows.Items, w =>
        {
            if (!w.Items.TryGetShared<DressingUseRules>(item, out var rules)) throw new Exception("Missing hooks");
            w.Edit(rules.CanUse).RegBefore((ref FunctionCall<(IGameItem, Player), bool> call) =>
            { if (Blocked) call.Return(false); });
            w.Edit(rules.TryUse).RegAfter((ref FunctionCall<(IGameItem, Player), bool> call) =>
            { if (call.Result) Uses++; });
        });
    }
}
