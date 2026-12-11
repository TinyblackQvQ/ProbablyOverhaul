using System;
using System.Runtime.CompilerServices;

namespace ProbablyOverhaul.Content;

/// <summary>Common function operations for registration writers. The host supplies scope and ownership checks.</summary>
public abstract class FunctionWriter
{
    private protected FunctionWriter() { }
    internal abstract FunctionBatch Functions { get; }
    internal abstract ContentFlow CurrentFunctionFlow { get; }
    internal abstract void RequireFunction(HandlerSlot slot);
    internal abstract void RecordReplacement(HandlerSlot slot);
    public abstract void RequireActive();

    /// <summary>Declare a function for a mod-owned object in the current flow. Share the returned handle
    /// with consumers and invoke Value from the object's operation. The name is diagnostic only.</summary>
    public HandlerSlot<T> DeclareFunction<T>(T main, [CallerMemberName] string name = null) where T : Delegate
    {
        RequireActive();
        var flow = CurrentFunctionFlow ?? throw new InvalidOperationException("Declare functions in their owning content flow.");
        return new HandlerSlot<T>(flow, Functions.Identity, name, main ?? throw new ArgumentNullException(nameof(main)));
    }

    public void ReplaceMain<T>(HandlerSlot<T> slot, T main) where T : Delegate
    {
        slot = slot?.ForWriter(this);
        RequireFunction(slot);
        if (main == null) throw new ArgumentNullException(nameof(main));
        RecordReplacement(slot);
        slot.Value = main;
    }

    public FunctionRegistration<TArgs, TResult> Edit<TArgs, TResult>(HandlerSlot<Func<TArgs, TResult>> slot) =>
        Bind<Func<TArgs, TResult>, TArgs, TResult>(slot, static f => f, static f => f);

    public FunctionRegistration<ValueTuple, TResult> Edit<TResult>(HandlerSlot<Func<TResult>> slot) =>
        Bind<Func<TResult>, ValueTuple, TResult>(slot, static f => _ => f(), static f => () => f(default));

    public FunctionRegistration<(T1 First, T2 Second), TResult> Edit<T1, T2, TResult>(HandlerSlot<Func<T1, T2, TResult>> slot) =>
        Bind<Func<T1, T2, TResult>, (T1, T2), TResult>(slot, static f => a => f(a.Item1, a.Item2), static f => (a, b) => f((a, b)));

    public FunctionRegistration<T, ValueTuple> Edit<T>(HandlerSlot<Action<T>> slot) =>
        Bind<Action<T>, T, ValueTuple>(slot, static f => a => { f(a); return default; }, static f => a => f(a));

    public FunctionRegistration<(T1 First, T2 Second), ValueTuple> Edit<T1, T2>(HandlerSlot<Action<T1, T2>> slot) =>
        Bind<Action<T1, T2>, (T1, T2), ValueTuple>(slot, static f => a => { f(a.Item1, a.Item2); return default; }, static f => (a, b) => f((a, b)));

    public FunctionRegistration<(T1 First, T2 Second, T3 Third), ValueTuple> Edit<T1, T2, T3>(HandlerSlot<Action<T1, T2, T3>> slot) =>
        Bind<Action<T1, T2, T3>, (T1, T2, T3), ValueTuple>(slot, static f => args =>
        {
            f(args.Item1, args.Item2, args.Item3);
            return default;
        }, static f => (first, second, third) => f((first, second, third)));

    // New functions use Func<TArgs,TResult>; custom delegate signatures may supply their binding once at the declaration site.
    public FunctionRegistration<TArgs, TResult> Bind<T, TArgs, TResult>(HandlerSlot<T> slot,
        Func<T, Func<TArgs, TResult>> unpack, Func<Func<TArgs, TResult>, T> pack) where T : Delegate
    {
        if (unpack == null || pack == null) throw new ArgumentNullException(unpack == null ? nameof(unpack) : nameof(pack));
        slot = slot?.ForWriter(this);
        RequireFunction(slot);
        return new FunctionRegistration<TArgs, TResult>((hook, order) =>
        {
            RequireFunction(slot);
            if (hook == null) throw new ArgumentNullException(nameof(hook));
            var plan = Functions.Plan(slot, unpack, pack);
            plan.Add(order, hook);
        }, main =>
        {
            RequireFunction(slot);
            var handler = pack(main) ?? throw new InvalidOperationException("The function binding returned no handler.");
            RecordReplacement(slot);
            slot.Value = handler;
        });
    }
}
