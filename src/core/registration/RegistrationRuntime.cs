using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Content;

/// <summary>A contributor and its declared dependencies for one registration run.</summary>
public abstract class RegistrationModule
{
    public string Source { get; }
    public IReadOnlyList<string> Dependencies { get; }

    protected RegistrationModule(string source, params string[] dependencies)
    {
        Source = ResourceId.NormalizeSource(source);
        var copy = new string[dependencies.Length];
        for (int i = 0; i < copy.Length; i++) copy[i] = ResourceId.NormalizeSource(dependencies[i]);
        Dependencies = Array.AsReadOnly(copy);
    }
}

internal interface IRegistrationDomain<TModule, TContext>
{
    TContext OpenContext(string source);
    void Setup(TModule module, TContext context);
    void Prepare();
    bool FinishPreparation();
    void Publish();
    void Published();
    void Release();
}

/// <summary>One owner-thread lifetime, from contributor intake to publication, activation and shutdown.</summary>
internal sealed class RegistrationRuntime<TModule, TContext> : IFlowExecution<TContext>, IDisposable
    where TModule : RegistrationModule where TContext : class
{
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly List<TModule> contributions = new();
    private readonly IRegistrationDomain<TModule, TContext> domain;
    private readonly string rootSource;
    private bool advancing, released;
    private Action deactivate;
    internal bool OnLoadThread => thread == Environment.CurrentManagedThreadId;
    internal bool IsActive { get; private set; }
    internal ContentPhase Phase { get; private set; }
    internal ContentFlow CurrentFlow { get; private set; }
    internal TContext ActiveContext { get; private set; }
    public FlowResults Results { get; } = new();

    internal RegistrationRuntime(IRegistrationDomain<TModule, TContext> domain, string rootSource = null)
    {
        this.domain = domain ?? throw new ArgumentNullException(nameof(domain));
        this.rootSource = rootSource;
    }

    private void RequireThread()
    {
        if (!OnLoadThread) throw new InvalidOperationException("Use the registration runtime on its owning thread.");
    }

    internal void RequireOpen()
    {
        RequireThread();
        if (Phase != ContentPhase.NotStarted) throw new InvalidOperationException("Contributor registration has closed.");
    }

    internal void Register(TModule module)
    {
        RequireOpen();
        contributions.Add(module ?? throw new ArgumentNullException(nameof(module)));
    }

    internal void Begin(Action<FlowSchedule<TContext>> define, Action<FlowSchedule<TContext>, TModule> configure,
        IEnumerable<TModule> additional = null, Func<TModule, bool> sharedSource = null,
        Action<IReadOnlyList<TModule>> initialize = null)
    {
        RequireOpen();
        Phase = ContentPhase.Configuring;
        advancing = true;
        try
        {
            if (additional != null) contributions.AddRange(additional);
            initialize?.Invoke(contributions.AsReadOnly());
            RequireLive();
            var ordered = Order(sharedSource);
            var schedule = new FlowSchedule<TContext>(Results);
            define(schedule);
            foreach (var module in ordered)
            {
                RequireLive();
                configure(schedule, module);
            }
            RequireLive();
            schedule.Run(this, () =>
            {
                foreach (var module in ordered)
                    Invoke(module.Source, context => domain.Setup(module, context));
            });
            RequireLive();
            domain.Prepare();
            RequireLive();
            Phase = ContentPhase.PreparingAssets;
        }
        catch (Exception error) { Fail(error); throw; }
        finally { contributions.Clear(); advancing = false; }
    }

    /// <summary>Pending preparation returns immediately. Published definitions precede activation of consumers.</summary>
    internal bool TryActivate(Action beforeActivation = null, Action activate = null, Action deactivate = null)
    {
        RequireThread();
        if (advancing || Phase != ContentPhase.PreparingAssets)
            throw new InvalidOperationException("Registration is not awaiting publication.");
        advancing = true;
        try
        {
            bool ready = domain.FinishPreparation();
            RequireLive();
            if (!ready) return false;
            domain.Publish();
            RequireLive();
            Phase = ContentPhase.Published;
            domain.Published();
            RequireLive();
            beforeActivation?.Invoke();
            RequireLive();
            this.deactivate = deactivate;
            IsActive = true;
            activate?.Invoke();
            RequireLive();
            return true;
        }
        catch (Exception error) { Fail(error); throw; }
        finally { advancing = false; }
    }

    private List<TModule> Order(Func<TModule, bool> sharedSource)
    {
        var bySource = new Dictionary<string, List<TModule>>(StringComparer.Ordinal);
        foreach (var module in contributions)
        {
            if (module == null) throw new ArgumentException("Missing registration module.");
            if (!bySource.TryGetValue(module.Source, out var group)) bySource.Add(module.Source, group = new());
            else if (module.Source == rootSource || sharedSource?.Invoke(group[0]) != true || !sharedSource(module) || group.Contains(module))
                throw new ArgumentException($"Duplicate normalized mod source '{module.Source}'.");
            group.Add(module);
        }
        if (rootSource != null && !bySource.ContainsKey(rootSource))
            throw new ArgumentException("Missing required content source: " + rootSource);
        var visited = new Dictionary<string, byte>(StringComparer.Ordinal);
        var ordered = new List<TModule>(contributions.Count);
        void Visit(string source)
        {
            if (visited.TryGetValue(source, out byte state))
            {
                if (state == 1) throw new InvalidOperationException("Cyclic Mod dependency: " + source);
                return;
            }
            if (!bySource.TryGetValue(source, out var group)) throw new InvalidOperationException("Missing Mod dependency: " + source);
            visited[source] = 1;
            if (rootSource != null && source != rootSource) Visit(rootSource);
            foreach (var module in group)
                foreach (string dependency in module.Dependencies) Visit(dependency);
            visited[source] = 2;
            ordered.AddRange(group);
        }
        foreach (var module in contributions) Visit(module.Source);
        return ordered;
    }

    void IFlowExecution<TContext>.EnterFlow(ContentFlow flow, ContentPhase phase)
    {
        RequireLive();
        CurrentFlow = flow;
        Phase = phase;
    }

    void IFlowExecution<TContext>.Invoke(string source, Action<TContext> action) => Invoke(source, action);

    private void Invoke(string source, Action<TContext> action)
    {
        RequireLive();
        var context = domain.OpenContext(source);
        ActiveContext = context;
        try { action(context); }
        finally { ActiveContext = null; }
        RequireLive();
    }

    private void RequireLive()
    {
        if (Phase == ContentPhase.Stopped) throw new ObjectDisposedException(nameof(RegistrationRuntime<TModule, TContext>));
    }

    private void Fail(Exception cause)
    {
        if (Phase != ContentPhase.Stopped) Phase = ContentPhase.Failed;
        try { Release(); }
        catch (Exception cleanup) { throw new AggregateException("Registration and its cleanup failed.", cause, cleanup); }
    }

    public void Dispose()
    {
        RequireThread();
        if (released) return;
        Phase = ContentPhase.Stopped;
        IsActive = false;
        ActiveContext = null;
        if (!advancing) Release();
    }

    private void Release()
    {
        if (released) return;
        released = true;
        IsActive = false;
        CurrentFlow = null;
        ActiveContext = null;
        contributions.Clear();
        var stop = deactivate;
        deactivate = null;
        try { stop?.Invoke(); }
        finally
        {
            Results.Clear();
            domain.Release();
        }
    }
}
