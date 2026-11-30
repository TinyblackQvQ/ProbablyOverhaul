using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Content;

/// <summary>One handler per load. Implement IDisposable for batch cleanup. Writers check context.RequireActive() before mutation.</summary>
public interface IContentFlowHandler<TWriter, TResult>
{
    TWriter OpenWriter(ContentContext context);
    TResult Complete();
}

/// <summary>Source-bound declaration window, closed as soon as ConfigureRegistration returns.</summary>
public sealed class RegistrationPlan
{
    private FlowSchedule schedule;
    public string Source { get; }
    internal RegistrationPlan(FlowSchedule schedule, string source) { this.schedule = schedule; Source = source; }
    internal FlowSchedule Schedule
    {
        get
        {
            if (schedule == null || !schedule.OnLoadThread)
                throw new InvalidOperationException("Declare flows on the loading thread during ConfigureRegistration.");
            return schedule;
        }
    }
    internal void Close() => schedule = null;

    public FlowOrdering Define<TWriter, TResult>(ContentFlow<TWriter, TResult> key,
        Func<IContentFlowHandler<TWriter, TResult>> create)
    {
        if (key == null) throw new ArgumentNullException(nameof(key));
        if (key.Id.Source != Source) throw new ArgumentException("Declare flows in your own namespace.", nameof(key));
        Schedule.Define(key, create);
        return new FlowOrdering(this, key);
    }

    public void OnRegister<TWriter, TResult>(ContentFlow<TWriter, TResult> key, Action<TWriter, FlowResults> action) =>
        Schedule.Subscribe(key, Source, false, action);
    public void OnPostRegister<TWriter, TResult>(ContentFlow<TWriter, TResult> key, Action<TWriter, FlowResults> action) =>
        Schedule.Subscribe(key, Source, true, action);
    public void OnRegister<TWriter, TResult>(ContentFlow<TWriter, TResult> key, Action<TWriter> action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));
        OnRegister(key, (writer, _) => action(writer));
    }
    public void OnPostRegister<TWriter, TResult>(ContentFlow<TWriter, TResult> key, Action<TWriter> action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));
        OnPostRegister(key, (writer, _) => action(writer));
    }
}

public sealed class FlowOrdering
{
    private readonly RegistrationPlan plan;
    private readonly ContentFlow key;
    internal FlowOrdering(RegistrationPlan plan, ContentFlow key) { this.plan = plan; this.key = key; }
    public FlowOrdering Before(ContentFlow later) { plan.Schedule.Order(key, later); return this; }
    public FlowOrdering After(ContentFlow earlier) { plan.Schedule.Order(earlier, key); return this; }
}

internal sealed class FlowSchedule : FlowSchedule<ContentContext>
{
    private sealed class Step<TWriter, TResult> : Step
    {
        private readonly Func<IContentFlowHandler<TWriter, TResult>> create;
        internal IContentFlowHandler<TWriter, TResult> Handler;
        internal Step(ContentFlow key, Func<IContentFlowHandler<TWriter, TResult>> create)
            : base(key) { this.create = create ?? throw new ArgumentNullException(nameof(create)); }
        internal override void Start() => Handler = create() ?? throw new InvalidOperationException("Missing handler: " + Key.Id);
        internal override object Complete() => Handler.Complete();
        internal override void Publish(FlowResults results)
        {
            if (Handler is IContentFlowPublisher publisher) publisher.Publish(results);
        }
        internal override void Release()
        {
            if (Handler is IDisposable disposable) disposable.Dispose();
        }
    }

    internal void Define<TWriter, TResult>(ContentFlow<TWriter, TResult> key,
        Func<IContentFlowHandler<TWriter, TResult>> create) => Add(new Step<TWriter, TResult>(key, create));

    internal void Subscribe<TWriter, TResult>(ContentFlow<TWriter, TResult> key, string source, bool post,
        Action<TWriter, FlowResults> action)
    {
        if (key == null) throw new ArgumentNullException(nameof(key));
        if (action == null) throw new ArgumentNullException(nameof(action));
        bindings.Add(() => {
            var step = (Step<TWriter, TResult>)Resolve(key);
            var callbacks = post ? step.Post : step.Register;
            callbacks.Add((source, context => action(step.Handler.OpenWriter(context), context.Results)));
        });
    }

}
