using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Content;

/// <summary>One invocation. Before the main function, edits to Arguments reach the main function.
/// Afterwards, Result is its current return value. Return ends the entire call immediately.</summary>
public struct FunctionCall<TArgs, TResult>
{
    public TArgs Arguments;
    public TResult Result;
    public bool HasReturned { get; private set; }
    public void Return(TResult result) { Result = result; HasReturned = true; }
}

public delegate void FunctionHook<TArgs, TResult>(ref FunctionCall<TArgs, TResult> call);

/// <summary>Valid only inside the registration callback that opened it. Lower orders run first.
/// The main function has order zero. Equal orders have no guaranteed ordering.</summary>
public sealed class FunctionRegistration<TArgs, TResult>
{
    private readonly Action<FunctionHook<TArgs, TResult>, int> register;
    private readonly Action<Func<TArgs, TResult>> replace;
    internal FunctionRegistration(Action<FunctionHook<TArgs, TResult>, int> register, Action<Func<TArgs, TResult>> replace)
    { this.register = register; this.replace = replace; }

    public void Reg(FunctionHook<TArgs, TResult> hook, int order) => register(hook, order);
    public void RegBefore(FunctionHook<TArgs, TResult> hook, int order = -100) => Reg(hook, order);
    public void RegAfter(FunctionHook<TArgs, TResult> hook, int order = 100) => Reg(hook, order);
    public void Replace(Func<TArgs, TResult> main) => replace(main ?? throw new ArgumentNullException(nameof(main)));
}

internal abstract class FunctionPlan
{
    internal abstract HandlerSlot Slot { get; }
    internal abstract Action Prepare();
}

internal sealed class FunctionPlan<T, TArgs, TResult> : FunctionPlan where T : Delegate
{
    private readonly HandlerSlot<T> slot;
    internal override HandlerSlot Slot => slot;
    private readonly Func<T, Func<TArgs, TResult>> unpack;
    private readonly Func<Func<TArgs, TResult>, T> pack;
    private readonly List<(int Order, FunctionHook<TArgs, TResult> Hook)> steps = new();

    internal FunctionPlan(HandlerSlot<T> slot, Func<T, Func<TArgs, TResult>> unpack, Func<Func<TArgs, TResult>, T> pack)
    { this.slot = slot; this.unpack = unpack; this.pack = pack; }

    internal void Add(int order, FunctionHook<TArgs, TResult> hook) => steps.Add((order, hook));

    internal override Action Prepare()
    {
        var main = unpack(slot.Value) ?? throw new InvalidOperationException("The function binding returned no main handler.");
        steps.Add((0, MainStep(main)));
        steps.Sort((left, right) => left.Order.CompareTo(right.Order));
        var frozen = new FunctionHook<TArgs, TResult>[steps.Count];
        for (int i = 0; i < frozen.Length; i++) frozen[i] = steps[i].Hook;
        T bound = pack(Dispatch(frozen)) ?? throw new InvalidOperationException("The function binding returned no handler.");
        return () => slot.Value = bound;
    }

    private static FunctionHook<TArgs, TResult> MainStep(Func<TArgs, TResult> main) =>
        (ref FunctionCall<TArgs, TResult> call) => call.Result = main(call.Arguments);

    private static Func<TArgs, TResult> Dispatch(FunctionHook<TArgs, TResult>[] frozen) =>
        args =>
        {
            var call = new FunctionCall<TArgs, TResult> { Arguments = args };
            foreach (var step in frozen)
            {
                step(ref call);
                if (call.HasReturned) break;
            }
            return call.Result;
        };
}
