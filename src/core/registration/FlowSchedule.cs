using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Content;

internal interface IFlowExecution<TContext>
{
    FlowResults Results { get; }
    void EnterFlow(ContentFlow flow, ContentPhase phase);
    void Invoke(string source, Action<TContext> callback);
}

internal class FlowSchedule<TContext>
{
    private readonly Dictionary<ResourceId, Step> steps = new();
    private readonly int loadThread = Environment.CurrentManagedThreadId;
    internal bool OnLoadThread => loadThread == Environment.CurrentManagedThreadId;
    private readonly List<Step> declared = new();
    private readonly List<Step> ordered = new();
    protected readonly List<Action> bindings = new();

    protected abstract class Step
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
    protected void Add(Step step)
    {
        if (!steps.TryAdd(step.Key.Id, step)) throw new ArgumentException("Duplicate flow: " + step.Key.Id);
        declared.Add(step);
    }

    protected Step Resolve(ContentFlow key)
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
                registration.Results.Add(step.Key, step.Complete());
            }
            registration.EnterFlow(null, ContentPhase.Setup);
            setup();
            foreach (var step in ordered) step.Publish(registration.Results);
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
