using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;

namespace Orchard;

/// <summary>An addon-defined shop capability with two functions and per-shop state.</summary>
public sealed class CounterUse : IComponent
{
    public int Uses { get; private set; }
    public sealed class Rules : ContentMod
    {
        public HandlerSlot<Func<CounterUse, bool>> CanUse { get; private set; }
        public HandlerSlot<Func<CounterUse, bool>> TryUse { get; private set; }
        public Rules() : base("counter_use", "ps") { }
        public override void ConfigureRegistration(RegistrationPlan plan) =>
            plan.OnRegister(BuiltInFlows.NightServices, writer =>
            {
                var canUse = CanUse = writer.DeclareFunction<Func<CounterUse, bool>>(counter => true);
                var tryUse = TryUse = writer.DeclareFunction<Func<CounterUse, bool>>(counter => { counter.Uses++; return true; });
                writer.OnShopCreated(shop => shop.Set(new CounterUse(canUse, tryUse)));
            });
    }

    private readonly HandlerSlot<Func<CounterUse, bool>> canUse, tryUse;
    private CounterUse(HandlerSlot<Func<CounterUse, bool>> canUse, HandlerSlot<Func<CounterUse, bool>> tryUse)
    { this.canUse = canUse; this.tryUse = tryUse; }
    public bool CanUse() => canUse.Value(this);
    public bool TryUse() => tryUse.Value(this);
}
