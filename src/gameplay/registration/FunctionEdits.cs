using System;
using System.Runtime.CompilerServices;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Content;

public static class FunctionEdits
{
    /// <summary>Declare a function for a mod-owned object in the current flow. Share the returned handle
    /// with consumers and invoke Value from the object's operation. The name is diagnostic only.</summary>
    public static HandlerSlot<T> DeclareFunction<T>(this ContentContext c, T main, [CallerMemberName] string name = null) where T : Delegate
    {
        c.RequireActive();
        var flow = c.Registration.CurrentFlow ?? throw new InvalidOperationException("Declare functions in their owning content flow.");
        return new HandlerSlot<T>(flow, c.Registration.FunctionBatch, name, main ?? throw new ArgumentNullException(nameof(main)));
    }

    public static FunctionRegistration<TArgs, TResult> Edit<TArgs, TResult>(this ContentContext c, HandlerSlot<Func<TArgs, TResult>> slot) =>
        Bind<Func<TArgs, TResult>, TArgs, TResult>(c, slot, static f => f, static f => f);

    public static FunctionRegistration<ValueTuple, TResult> Edit<TResult>(this ContentContext c, HandlerSlot<Func<TResult>> slot) =>
        Bind<Func<TResult>, ValueTuple, TResult>(c, slot, static f => _ => f(), static f => () => f(default));

    public static FunctionRegistration<(T1 First, T2 Second), TResult> Edit<T1, T2, TResult>(this ContentContext c, HandlerSlot<Func<T1, T2, TResult>> slot) =>
        Bind<Func<T1, T2, TResult>, (T1, T2), TResult>(c, slot, static f => a => f(a.Item1, a.Item2), static f => (a, b) => f((a, b)));

    public static FunctionRegistration<(T1 First, T2 Second), ValueTuple> Edit<T1, T2>(this ContentContext c, HandlerSlot<Action<T1, T2>> slot) =>
        Bind<Action<T1, T2>, (T1, T2), ValueTuple>(c, slot, static f => a => { f(a.Item1, a.Item2); return default; }, static f => (a, b) => f((a, b)));

    // New functions use Func<TArgs,TResult>; custom delegate signatures may supply their binding once at the declaration site.
    public static FunctionRegistration<TArgs, TResult> Bind<T, TArgs, TResult>(this ContentContext c, HandlerSlot<T> slot,
        Func<T, Func<TArgs, TResult>> unpack, Func<Func<TArgs, TResult>, T> pack) where T : Delegate
    {
        if (unpack == null || pack == null) throw new ArgumentNullException(unpack == null ? nameof(unpack) : nameof(pack));
        c.RequireFunction(slot);
        return new FunctionRegistration<TArgs, TResult>((hook, order) =>
        {
            c.RequireFunction(slot);
            if (hook == null) throw new ArgumentNullException(nameof(hook));
            var plan = c.Registration.PlanFunction(slot, unpack, pack);
            plan.Add(order, hook);
        }, main =>
        {
            c.RequireFunction(slot);
            var handler = pack(main) ?? throw new InvalidOperationException("The function binding returned no handler.");
            c.Record(slot.DiagnosticOwner, slot.DiagnosticOwner, "Slot:" + slot.Key, receiver: slot.ConflictReceiver);
            slot.Value = handler;
        });
    }
}
