using System;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Content;

/// <summary>One handler per load. Implement IDisposable for batch cleanup. Writers check context.RequireActive() before mutation.</summary>
public interface IContentFlowHandler<TWriter, TResult>
{
    TWriter OpenWriter(ContentContext context);
    TResult Complete();
}

internal static class ContentHandlerBinding
{
    internal static void Define<TWriter, TResult>(this FlowSchedule<ContentContext> schedule,
        ContentFlow<TWriter, TResult> key, Func<IContentFlowHandler<TWriter, TResult>> create) =>
        schedule.Define(key, create, static (handler, context) => handler.OpenWriter(context), static handler => handler.Complete());
}

/// <summary>Source-bound declaration window, closed as soon as ConfigureRegistration returns.</summary>
public sealed class RegistrationPlan
{
    private FlowSchedule<ContentContext> schedule;
    private readonly ContentMod module;
    public string Source { get; }
    internal RegistrationPlan(FlowSchedule<ContentContext> schedule, string source, ContentMod module = null)
    { this.schedule = schedule; Source = source; this.module = module; }
    internal FlowSchedule<ContentContext> Schedule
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

    public FlowOrdering Define<TWriter, TResult>(ContentFlow<TWriter, TResult> key,
        Func<ContentContext, TWriter> open, Func<TResult> complete, Action publish = null)
    {
        if (open == null || complete == null) throw new ArgumentNullException(open == null ? nameof(open) : nameof(complete));
        return Define(key, () => new Handler<TWriter, TResult>(open, complete, publish));
    }

    private sealed class Handler<TWriter, TResult> : IContentFlowHandler<TWriter, TResult>, IContentFlowPublisher
    {
        private readonly Func<ContentContext, TWriter> open;
        private readonly Func<TResult> complete;
        private readonly Action publish;
        internal Handler(Func<ContentContext, TWriter> open, Func<TResult> complete, Action publish)
        { this.open = open; this.complete = complete; this.publish = publish; }
        public TWriter OpenWriter(ContentContext context) => open(context);
        public TResult Complete() => complete();
        public void Publish(FlowResults results) => publish?.Invoke();
    }

    public void OnRegister<TWriter, TResult>(ContentFlow<TWriter, TResult> key, Action<TWriter, FlowResults> action) =>
        Schedule.Subscribe(key, Source, false, Wrap<TWriter, TResult>(action));
    public void OnPostRegister<TWriter, TResult>(ContentFlow<TWriter, TResult> key, Action<TWriter, FlowResults> action) =>
        Schedule.Subscribe(key, Source, true, Wrap<TWriter, TResult>(action));

    private Action<TWriter, FlowResults> Wrap<TWriter, TResult>(Action<TWriter, FlowResults> action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));
        if (module == null) return action;
        return (writer, results) =>
        {
            var reg = writer is ContentContext ctx ? ctx.Registration : null;
            var prev = reg?.CurrentMod;
            var previousControls = Presentation.SettingControlRegistry.Current;
            Presentation.SettingControlRegistry.Current = (writer as SettingsWriter)?.Settings.Controls;
            if (reg != null) reg.CurrentMod = module;
            try { action(writer, results); }
            finally
            {
                Presentation.SettingControlRegistry.Current = previousControls;
                if (reg != null) reg.CurrentMod = prev;
            }
        };
    }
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
    internal ContentFlow Key { get; }
    internal FlowOrdering(RegistrationPlan plan, ContentFlow key) { this.plan = plan; Key = key; }
    public FlowOrdering Before(ContentFlow later) { plan.Schedule.Order(Key, later); return this; }
    public FlowOrdering After(ContentFlow earlier) { plan.Schedule.Order(earlier, Key); return this; }
}
