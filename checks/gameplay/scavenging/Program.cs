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
        Check(!item.TryGet<IPlayerItemUse>(out _) && !player.Get<PlayerProperties>().TryGet(ScavengingInjuries.Condition, out _));
        continue;
    }
    var use = item.Get<IPlayerItemUse>();
    player.Get<IScavengingInjuries>().Injure(7);
    var wound = player.Get<PlayerProperties>().GetProperty(ScavengingInjuries.Condition);
    Check(wound.Value.Fresh);
    wound.SetModifier(observer, new WoundCondition(7, false, true));
    Check(!use.CanUse(player) && !use.TryUse(player) && item.Lifecycle == ItemLifecycle.Alive && wound.BaseValue.Severity == 7);
    wound.SetModifier(observer, new WoundCondition(2, true));
    Check(!use.CanUse(player) && !use.TryUse(player) && item.Lifecycle == ItemLifecycle.Alive);
    using var restored = Player.Restore(content.Perks, player.SaveData());
    Check(restored.Get<PlayerProperties>().GetOrDefault(ScavengingInjuries.Condition).Severity == 7 && restored.Get<PlayerProperties>().GetOrDefault(ScavengingInjuries.Condition).Fresh);
    Check(restored.Get<IScavengingInjuries>().TryTreat(0) && !restored.Get<PlayerProperties>().GetOrDefault(ScavengingInjuries.Condition).Fresh);
    using var recovered = Player.Restore(content.Perks, restored.SaveData());
    var savedWound = recovered.Get<PlayerProperties>().GetOrDefault(ScavengingInjuries.Condition);
    Check(savedWound.Severity == 7 && savedWound.Stable && !savedWound.Fresh);
    wound.RemoveModifier(observer);
    observer.Blocked = true;
    Check(!use.CanUse(player) && !use.TryUse(player));
    observer.Blocked = false;
    Check(use.TryUse(player) && observer.Uses == 1 && item.Lifecycle == ItemLifecycle.Destroyed);
    Check(!use.CanUse(player) && !use.TryUse(player));
    Check(wound.Value.Stable && wound.Value.Severity == 6 && other.Get<PlayerProperties>().GetOrDefault(ScavengingInjuries.Condition).Severity == 0);
    foreach (var id in new[] { "shared", "late", "instance", "custom" })
    {
        using var dressing = content.ItemFactory.Create(ResourceId.Parse("observer::item/" + id));
        Check((dressing.Get<IPlayerItemUse>() is CustomUse) == (id == "custom"));
    }
}
var rolls = new RollSequence();
Check(new SearchPreview(false, 1, 5, 1, false, false).RollInjury(rolls) == 0 && rolls.Count == 0);
Check(new SearchPreview(false, 1, 5, 1, true, false).RollInjury(rolls) == 2 && rolls.Count == 1);
Check(new SearchPreview(false, 1, 5, 1, true, true).RollInjury(rolls) == 5 && rolls.Count == 3);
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
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            foreach (var name in new[] { "shared", "late", "instance", "custom" })
            {
                var d = new ItemDefinition(ResourceId.Parse("observer::item/" + name), ShapeGrid.Rectangle(1,1));
                if (name == "instance" || name == "late")
                {
                    d.AddCategory(w.Categories.Get(ResourceId.Parse("ps::category/wound_dressing")));
                    if (name == "instance") d.Extend(b => b.Add<IDressingMaterial>(new DressingMaterial(1)));
                }
                if (name == "custom") d.Extend(b => b.Add<IPlayerItemUse>(new CustomUse()));
                w.Register(d);
                if (name == "shared" || name == "custom") w.SetSharedComponent<IDressingMaterial>(d, new DressingMaterial(2));
            }
        });
        plan.OnPostRegister(BuiltInFlows.Items, w =>
        {
            var late = w.Items.Get(ResourceId.Parse("observer::item/late"));
            w.SetSharedComponent<IDressingMaterial>(late, new DressingMaterial(1));
            DressingUseRules.Attach(w, late);
            if (!w.Items.TryGetShared<DressingUseRules>(item, out var rules)) throw new Exception("Missing hooks");
            w.Edit(rules.CanUse).RegBefore((ref FunctionCall<(IGameItem, Player), bool> call) =>
            { if (Blocked) call.Return(false); });
            w.Edit(rules.TryUse).RegAfter((ref FunctionCall<(IGameItem, Player), bool> call) =>
            { if (call.Result) Uses++; });
        });
    }
}

sealed class CustomUse : ItemComponent, IPlayerItemUse
{
    public ProbablyOverhaul.Dialogue.DialogueText ActionName => ProbablyOverhaul.Dialogue.ItemActionText.Use;
    public bool CanUse(Player player) => false;
    public bool TryUse(Player player) => false;
}

sealed class RollSequence : Random
{
    private readonly double[] draws = { .01, .8, 0 };
    internal int Count { get; private set; }
    public override double NextDouble() => draws[Count++];
}
