using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Items;

internal interface IItemSimulationRate
{
    double Speed { get; }
}

// A temperature-bearing component may also need to react at intermediate temperatures.
internal interface ISimulatedItemUpdate
{
    IItemSimulationRate Rate { get; }
    void AdvanceSimulation(double seconds);
}

/// <summary>Optional physical heat exchange for an IItemTemperature provider. The temperature owner applies the energy budget.</summary>
public interface IThermalExchangeBody
{
    void ObserveEnvironment(TemperatureConditions? conditions);
    bool ExchangeTo(double nextTemperature);
    bool ExchangeHeat(double sourceTemperature, double heatMillijoules);
}

internal interface IInventoryTemperatureRoot
{
    ItemTemperatureScope TemperatureScope { get; }
    IComponentHost EnvironmentHost { get; }
}

/// <summary>One physical session, independent of item title. A moved body's index is updated at handoff.</summary>
internal sealed class ItemTemperatureScope
{
    internal IEnvironmentTemperature Environment { get; set; }
    internal IItemSimulationRate Rate { get; }
    private readonly List<ItemHeatExchange> bodies = new();
    internal ItemTemperatureScope(IEnvironmentTemperature environment, IItemSimulationRate rate)
    {
        Environment = environment ?? throw new ArgumentNullException(nameof(environment));
        Rate = rate;
    }
    internal int Add(ItemHeatExchange body)
    {
        bodies.Add(body);
        return bodies.Count - 1;
    }
    internal void Remove(int index)
    {
        var last = bodies[bodies.Count - 1];
        bodies[index] = last;
        last.ScopeIndex = index;
        bodies.RemoveAt(bodies.Count - 1);
    }
    internal void AdvanceSeconds(int seconds)
    {
        if (bodies.Count == 0) return;
        var active = new List<ItemHeatExchange>(bodies.Count);
        foreach (var body in bodies)
            if (body.HasThermalMass) active.Add(body);
        if (active.Count == 0) return;
        // Use the same fixed update as daytime, keeping bodies in chronological order.
        for (int second = 0; second < seconds; second++)
            foreach (var body in active)
                if (body.Scope == this) body.OnFixedUpdate(1);
    }
}

/// <summary>Created only for an explicitly registered temperature capability. All provider lookups by
/// component type on a GameItem happen on placement. Mutable hosts and provider values are sampled on the thermal second.</summary>
internal sealed class ItemHeatExchange : IFixedUpdatable
{
    private const int MaxThermalStepsPerUpdate = 360;
    private readonly IItemTemperature body;
    private readonly IFixedUpdatable clock;
    private readonly ISimulatedItemUpdate simulation;
    private IEnvironmentTemperature local;
    private IComponentHost mutableHost;
    internal ItemTemperatureScope Scope { get; private set; }
    internal int ScopeIndex;
    private int slot;
    private double elapsed, reactionFraction, settledAt = double.NaN;
    private bool released;
    internal bool HasThermalMass => body.HasThermalMass;

    internal ItemHeatExchange(IItemTemperature body)
    {
        this.body = body;
        clock = body as IFixedUpdatable;
        simulation = body as ISimulatedItemUpdate;
    }
    internal void Bind(IComponentHost host, int origin, ItemTemperatureScope scope)
    {
        local = host?.TryGet<IEnvironmentTemperature>(out var provider) == true ? provider : null;
        mutableHost = host is GameItem ? null : host;
        slot = origin;
        settledAt = double.NaN;
        if (Scope != scope)
        {
            Scope?.Remove(ScopeIndex);
            Scope = scope;
            if (scope != null) ScopeIndex = scope.Add(this);
        }
        if (body is IThermalExchangeBody exchange)
            exchange.ObserveEnvironment(local?.AtSlot(slot) ?? scope?.Environment.AtSlot(-1));
    }
    internal void Release()
    {
        released = true;
        Bind(null, -1, null);
    }

    public void OnFixedUpdate(double seconds)
    {
        double rate = (simulation?.Rate ?? Scope?.Rate)?.Speed ?? 1;
        double simulatedSeconds = seconds * rate;
        if ((local == null && mutableHost == null && Scope == null) || !body.HasThermalMass)
        {
            elapsed = reactionFraction = 0;
            if (simulation != null) simulation.AdvanceSimulation(simulatedSeconds);
            else clock?.OnFixedUpdate(seconds);
            return;
        }

        // Advance reactions up to each sampled temperature. If a long frame hits the cap,
        // both the heat and its unprocessed reaction time stay pending in chronological order.
        elapsed += simulatedSeconds;
        int steps = (int)Math.Min(MaxThermalStepsPerUpdate, Math.Floor(elapsed));
        for (int step = 0; step < steps && !released; step++)
        {
            elapsed -= 1;
            AdvanceTemperature();
            if (!released) simulation?.AdvanceSimulation(1 - reactionFraction);
            reactionFraction = 0;
        }
        if (released) return;
        if (simulation == null) clock?.OnFixedUpdate(seconds);
        else if (elapsed < 1 && elapsed > reactionFraction)
        {
            simulation.AdvanceSimulation(elapsed - reactionFraction);
            reactionFraction = elapsed;
        }
    }

    private void AdvanceTemperature()
    {
        if (body.HasThermalMass)
        {
            if (mutableHost != null) mutableHost.TryGet(out local);
            var conditions = local?.AtSlot(slot) ?? Scope?.Environment.AtSlot(-1);
            if (body is IThermalExchangeBody bodyExchange) bodyExchange.ObserveEnvironment(conditions);
            if (conditions is { } c)
            {
                double current = body.Temperature;
                if (current != settledAt || c.Target != settledAt)
                {
                    double next;
                    if (c.DegreesPerSecond == 0)
                    {
                        double retention = body.AmbientRetentionPerSecond;
                        next = c.Target + (current - c.Target) * retention;
                        // Floating-point rounding can leave an exchanging body just short of its target forever.
                        if (next == current && retention < 1 && Math.Abs(current - c.Target) < 1e-9) next = c.Target;
                    }
                    else next = current + Math.Clamp(c.Target - current, -c.DegreesPerSecond, c.DegreesPerSecond);
                    settledAt = next == c.Target ? next : double.NaN;
                    if (next != current || (c.HeatMillijoulesPerSecond > 0 && current != c.Target))
                    {
                        if (body is IThermalExchangeBody exchange)
                        {
                            if (c.HeatMillijoulesPerSecond > 0) exchange.ExchangeHeat(c.Target, c.HeatMillijoulesPerSecond);
                            else exchange.ExchangeTo(next);
                            if (body.Temperature != c.Target) settledAt = double.NaN;
                        }
                        else if (next != current) body.SetTemperature(next);
                    }
                }
            }
        }
    }
}
