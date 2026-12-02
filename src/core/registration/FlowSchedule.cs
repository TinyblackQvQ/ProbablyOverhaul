using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Content;

internal interface IFlowExecution<TContext>
{
    void RequireLive();
    void EnterFlow(ContentFlow flow, ContentPhase phase);
    void Invoke(string source, Action<TContext> callback);
}

internal sealed class FlowSchedule<TContext>
{
    private readonly FlowResults results;
    internal FlowSchedule(FlowResults results) { this.results = results; }

    private readonly Dictionary<ResourceId, Step> steps = new();
    private readonly int loadThread = Environment.CurrentManagedThreadId;
    internal bool OnLoadThread => loadThread == Environment.CurrentManagedThreadId;
    private readonly List<Step> declared = new();
    private readonly List<Step> ordered = new();
    private readonly List<Action> bindings = new();

    private abstract class Step
    {
        internal readonly ContentFlow Key;
        internal readonly List<Step> Prerequisites = new();
        internal readonly List<(string Source, Action<TContext> Invoke)> Register = new(), Post = new();
        internal byte VisitState;
        protected Step(ContentFlow key) { Key = key; }
        internal abstract void Start();
        internal abstract object Complete();
        internal abstract void Publish(FlowResults results);
        internal abstract void Release();
    }
    private abstract class WriterStep<TWriter> : Step
    {
        protected WriterStep(ContentFlow key) : base(key) { }
        internal abstract TWriter OpenWriter(TContext context);
    }

    private sealed class HandlerStep<THandler, TWriter, TResult> : WriterStep<TWriter> where THandler : class
    {
        private readonly Func<THandler> create;
        private readonly Func<THandler, TContext, TWriter> openWriter;
        private readonly Func<THandler, TResult> complete;
        private THandler handler;

        internal HandlerStep(ContentFlow key, Func<THandler> create, Func<THandler, TContext, TWriter> openWriter,
            Func<THandler, TResult> complete) : base(key)
        {
            this.create = create ?? throw new ArgumentNullException(nameof(create));
            this.openWriter = openWriter;
            this.complete = complete;
        }
        internal override void Start() => handler = create() ?? throw new InvalidOperationException("Missing handler: " + Key.Id);
        internal override TWriter OpenWriter(TContext context) => openWriter(handler, context);
        internal override object Complete() => complete(handler);
        internal override void Publish(FlowResults results)
        {
            if (handler is IContentFlowPublisher publisher) publisher.Publish(results);
        }
        internal override void Release()
        {
            if (handler is IDisposable disposable) disposable.Dispose();
        }
    }

    internal void Define<TWriter, TResult, THandler>(ContentFlow<TWriter, TResult> key, Func<THandler> create,
        Func<THandler, TContext, TWriter> openWriter, Func<THandler, TResult> complete) where THandler : class =>
        Add(new HandlerStep<THandler, TWriter, TResult>(key, create, openWriter, complete));

    internal void Subscribe<TWriter, TResult>(ContentFlow<TWriter, TResult> key, string source, bool post,
        Action<TWriter, FlowResults> action)
    {
        if (key == null) throw new ArgumentNullException(nameof(key));
        if (action == null) throw new ArgumentNullException(nameof(action));
        bindings.Add(() => {
            var step = (WriterStep<TWriter>)Resolve(key);
            var callbacks = post ? step.Post : step.Register;
            callbacks.Add((source, context => action(step.OpenWriter(context), results)));
        });
    }

    private void Add(Step step)
    {
        if (!steps.TryAdd(step.Key.Id, step)) throw new ArgumentException("Duplicate flow: " + step.Key.Id);
        declared.Add(step);
    }

    private Step Resolve(ContentFlow key)
    {
        if (!steps.TryGetValue(key.Id, out var step)) throw new ArgumentException("Undeclared flow: " + key.Id);
        if (step.Key.GetType() != key.GetType()) throw new ArgumentException("Different flow contract: " + key.Id);
        return step;
    }
    internal void Order(ContentFlow earlier, ContentFlow later)
    {
        if (earlier == null || later == null) throw new ArgumentNullException(earlier == null ? nameof(earlier) : nameof(later));
        bindings.Add(() => Resolve(later).Prerequisites.Add(Resolve(earlier)));
    }
    internal void Run(IFlowExecution<TContext> registration, Action setup)
    {
        foreach (var bind in bindings) bind();
        foreach (var step in declared) Visit(step, ordered);
        Exception loadError = null;
        try
        {
            foreach (var step in ordered)
            {
                registration.EnterFlow(step.Key, ContentPhase.Register);
                step.Start();
                foreach (var callback in step.Register) registration.Invoke(callback.Source, callback.Invoke);
                registration.EnterFlow(step.Key, ContentPhase.PostRegister);
                foreach (var callback in step.Post) registration.Invoke(callback.Source, callback.Invoke);
                results.Add(step.Key, step.Complete());
            }
            registration.EnterFlow(null, ContentPhase.Setup);
            setup();
            foreach (var step in ordered)
            {
                registration.RequireLive();
                step.Publish(results);
            }
        }
        catch (Exception error) { loadError = error; throw; }
        finally
        {
            List<Exception> errors = null;
            for (int i = ordered.Count - 1; i >= 0; i--)
            {
                try { ordered[i].Release(); }
                catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
            }
            if (errors != null)
            {
                if (loadError != null) errors.Insert(0, loadError);
                throw new AggregateException("Failed to release content flow handlers.", errors);
            }
        }
    }

    private static void Visit(Step step, List<Step> ordered)
    {
        if (step.VisitState == 2) return;
        if (step.VisitState == 1) throw new InvalidOperationException("Cyclic flow dependency at " + step.Key.Id);
        step.VisitState = 1;
        foreach (var dependency in step.Prerequisites) Visit(dependency, ordered);
        step.VisitState = 2;
        ordered.Add(step);
    }
}
