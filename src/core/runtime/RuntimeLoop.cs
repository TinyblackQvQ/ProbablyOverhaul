using System;

namespace ProbablyOverhaul.Runtime;

/// <summary>A prebound frame, fixed-step and late-frame recipient.</summary>
public interface IRuntimeUpdates : IUpdatable, IFixedUpdatable, ILateUpdatable { }

/// <summary>One main-thread simulation clock per running application. Times are in seconds.</summary>
public sealed class RuntimeLoop
{
    public const int MaxTicksPerFrame = 8;
    private const int MaxScaledTicksPerFrame = 256;
    private readonly RuntimeContext runtime;
    private readonly double baselineRate, baselineStep;
    private IRuntimeUpdates simulation, presentation;
    private double pendingSeconds, period, sampleSeconds, sampleOverrun;
    private long sampleTicks, sampleFrames;
    private int requestedSteps;
    private double simulationFrameSeconds;
    private bool updating;
    private uint rootRevision;

    internal RuntimeLoop(RuntimeContext runtime, double initialRate)
    {
        this.runtime = runtime;
        ValidateRate(initialRate);
        baselineRate = initialRate;
        baselineStep = 1 / initialRate;
        SetTickRate(initialRate);
    }

    public double BaselineTicksPerSecond => baselineRate;
    public double TargetTicksPerSecond { get; private set; }
    /// <summary>Simulation speed multiplier relative to baseline fixed rate.</summary>
    public double SimulationSpeed => TargetTicksPerSecond / baselineRate;
    /// <summary>Completed ticks due in the last whole unscaled second (or seconds after a stall).</summary>
    public double? ActualTicksPerSecond { get; private set; }
    public double? ActualFramesPerSecond { get; private set; }
    public bool IsPaused { get; private set; }
    /// <summary>True while <see cref="RuntimeLoop"/> is dispatching a frame update.</summary>
    public bool IsUpdating => updating;
    /// <summary>True while <see cref="RuntimeLoop"/> is executing the per-frame fixed-step batch.</summary>
    public bool IsInFixedStep { get; private set; }
    /// <summary>Unscaled wall seconds supplied to the current or most recent frame update.</summary>
    public double RealFrameSeconds { get; private set; }
    public event Action SampleCompleted;
    public event Action TickRateChanged;

    public void SetPaused(bool paused)
    {
        runtime.RequireMainThread();
        if (IsPaused == paused) return;
        IsPaused = paused;
        requestedSteps = 0;
        pendingSeconds = 0;
    }

    /// <summary>Advance this many fixed ticks across upcoming frames, remaining paused afterwards.</summary>
    public void Step(int count = 1)
    {
        runtime.RequireMainThread();
        if (!IsPaused) throw new InvalidOperationException("Pause the simulation before stepping.");
        if (count <= 0 || count > int.MaxValue - requestedSteps) throw new ArgumentOutOfRangeException(nameof(count));
        requestedSteps += count;
    }

    internal static void ValidateRate(double rate)
    {
        if (!(rate > 0) || double.IsInfinity(rate) || double.IsInfinity(1 / rate))
            throw new ArgumentOutOfRangeException(nameof(rate), "TPS must have a finite positive rate and period.");
    }

    /// <summary>Set the runtime rate. Higher TPS runs more fixed simulation ticks per wall second at baseline step size.</summary>
    public void SetTickRate(double ticksPerSecond)
    {
        runtime.RequireMainThread();
        ValidateRate(ticksPerSecond);
        double speed = ticksPerSecond / baselineRate;
        if (!(speed > 0) || double.IsInfinity(speed))
            throw new ArgumentOutOfRangeException(nameof(ticksPerSecond), "TPS produces an invalid simulation speed multiplier.");
        if (TargetTicksPerSecond == ticksPerSecond) return;
        TargetTicksPerSecond = ticksPerSecond;
        period = 1 / ticksPerSecond;
        TickRateChanged?.Invoke();
    }

    internal void Bind(IRuntimeUpdates root, IRuntimeUpdates display)
    {
        runtime.RequireMainThread();
        if (simulation != null) throw new InvalidOperationException("The runtime loop already has a root.");
        simulation = root ?? throw new ArgumentNullException(nameof(root));
        presentation = display;
    }

    internal void ResetPending(IRuntimeUpdates root)
    {
        if (ReferenceEquals(root, simulation))
        {
            rootRevision++;
            pendingSeconds = 0;
            requestedSteps = 0;
            simulationFrameSeconds = 0;
        }
    }

    internal void Stop()
    {
        runtime.RequireMainThread();
        simulation = presentation = null;
        pendingSeconds = sampleSeconds = sampleOverrun = 0;
        sampleTicks = sampleFrames = 0;
        requestedSteps = 0;
        IsPaused = false;
        IsInFixedStep = false;
        RealFrameSeconds = 0;
        simulationFrameSeconds = 0;
        ActualTicksPerSecond = null;
        ActualFramesPerSecond = null;
        TickRateChanged = null;
        SampleCompleted = null;
    }

    internal void Update(double gameSeconds, double realSeconds, bool active)
    {
        runtime.RequireMainThread();
        if (simulation == null) return;
        if (updating) throw new InvalidOperationException("Cannot reenter the runtime loop.");
        if (!(gameSeconds >= 0) || double.IsInfinity(gameSeconds)) throw new ArgumentOutOfRangeException(nameof(gameSeconds));
        if (!(realSeconds >= 0) || double.IsInfinity(realSeconds)) throw new ArgumentOutOfRangeException(nameof(realSeconds));
        // The host reports at frame boundaries. Keep the part past the last whole second
        // for the next TPS bucket, while FPS uses the actual interval between reports.
        sampleSeconds += realSeconds;
        sampleFrames++;
        double wallSeconds = sampleOverrun + sampleSeconds;
        const double boundaryTolerance = 1e-12;
        double wholeSeconds = wallSeconds >= 1 - boundaryTolerance ? Math.Floor(wallSeconds + boundaryTolerance) : 0;
        double overrun = wholeSeconds > 0 ? wallSeconds - wholeSeconds : 0;
        if (overrun < boundaryTolerance) overrun = 0;
        double gameAfterBoundary = overrun > 0 ? gameSeconds * Math.Min(1, overrun / realSeconds) : 0;
        int nextSampleTicks = 0;
        RealFrameSeconds = realSeconds;
        updating = true;
        try
        {
            bool pausedAtStart = IsPaused;
            uint frameRevision = rootRevision;
            double currentSpeed = SimulationSpeed;
            int frameBudget = pausedAtStart
                ? MaxTicksPerFrame
                : (int)Math.Clamp(Math.Ceiling(MaxTicksPerFrame * currentSpeed), MaxTicksPerFrame, MaxScaledTicksPerFrame);
            double steppedSeconds = 0;
            simulationFrameSeconds = 0;
            if (!active)
            {
                pendingSeconds = 0;
                requestedSteps = 0;
            }
            else if (pausedAtStart || gameSeconds > 0)
            {
                double tickPeriod = period;
                double elapsed = baselineStep;
                // Retain at most one further frame's catch-up budget after this frame.
                if (!pausedAtStart) pendingSeconds = Math.Min(pendingSeconds + gameSeconds, tickPeriod * (2 * frameBudget));
                IsInFixedStep = true;
                try
                {
                    for (int i = 0; i < frameBudget && simulation != null; i++)
                    {
                        if (pausedAtStart != IsPaused) break;
                        if (pausedAtStart)
                        {
                            if (requestedSteps == 0) break;
                            requestedSteps--;
                        }
                        else
                        {
                            // Repeated subtraction can put an exact boundary a few ulps below its period.
                            if (tickPeriod - pendingSeconds > tickPeriod * 1e-12) break;
                            pendingSeconds = Math.Max(0, pendingSeconds - tickPeriod);
                        }
                        // After consuming this tick, pendingSeconds is its distance from frame end
                        // in game time. Manual steps happen at dispatch and have no scheduled time.
                        bool afterBoundary = overrun > 0 &&
                            (pausedAtStart || pendingSeconds + tickPeriod * 1e-12 < gameAfterBoundary);
                        uint revision = rootRevision;
                        simulation.OnFixedUpdate(elapsed);
                        if (revision != rootRevision || simulation == null) break;
                        presentation?.OnFixedUpdate(elapsed);
                        if (revision != rootRevision || simulation == null) break;
                        steppedSeconds += elapsed;
                        sampleTicks++;
                        if (afterBoundary) nextSampleTicks++;
                    }
                }
                finally { IsInFixedStep = false; }
            }
            if (frameRevision == rootRevision && active)
            {
                if (pausedAtStart || IsPaused) simulationFrameSeconds = steppedSeconds;
                else
                {
                    double maxFrameSim = frameBudget * baselineStep;
                    double scaled = gameSeconds * currentSpeed;
                    simulationFrameSeconds = !(scaled >= 0) || double.IsInfinity(scaled)
                        ? maxFrameSim
                        : Math.Min(scaled, maxFrameSim);
                }
            }
            simulation?.OnUpdate(simulationFrameSeconds);
            presentation?.OnUpdate(realSeconds);
        }
        finally
        {
            updating = false;
            if (wholeSeconds > 0 && simulation != null)
            {
                double rate = (sampleTicks - nextSampleTicks) / wholeSeconds;
                ActualFramesPerSecond = sampleFrames / sampleSeconds;
                sampleOverrun = overrun;
                sampleSeconds = 0;
                sampleTicks = nextSampleTicks;
                sampleFrames = 0;
                if (ActualTicksPerSecond != rate)
                {
                    ActualTicksPerSecond = rate;
                    TickRateChanged?.Invoke();
                }
                SampleCompleted?.Invoke();
            }
        }
    }

    internal void LateUpdate(double realSeconds)
    {
        runtime.RequireMainThread();
        RealFrameSeconds = realSeconds;
        simulation?.OnLateUpdate(simulationFrameSeconds);
        presentation?.OnLateUpdate(realSeconds);
    }
}
