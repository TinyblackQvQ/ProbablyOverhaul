using System;
using System.Diagnostics;
using ProbablyOverhaul.Runtime;

var runtime = new RuntimeContext(20);
var loop = runtime.Loop;
var logic = new Probe();
var display = new Probe();
loop.Bind(logic, display);
Check(!loop.ActualTicksPerSecond.HasValue, "no completed sample at startup");
loop.Update(.03, .06, true);
Check(logic.Ticks == 0 && logic.FrameSeconds == .03 && display.FrameSeconds == .06, "independent frame times");
loop.SetTickRate(25);
loop.Update(.01, .02, true);
Check(logic.Ticks == 1 && display.Ticks == 1 && logic.Step == .05 && Math.Abs(logic.FrameSeconds - .0125) < 1e-12,
    "rate change preserves elapsed seconds and scales step count with baseline step");
loop.LateUpdate(.02);
Check(logic.LateFrames == 1 && display.LateFrames == 1, "late flush once per frame");
loop.Update(.12, .92, true);
Check(logic.Ticks == 4 && loop.ActualTicksPerSecond == 4, "real seconds measure completed ticks, including multi-tick frames");
loop.Update(0, 1, true);
Check(loop.ActualTicksPerSecond == 0 && display.Frames == 4, "paused simulation still updates frames and reports zero");

loop.SetTickRate(100);
int budgetAt100 = (int)Math.Ceiling(RuntimeLoop.MaxTicksPerFrame * (100d / 20d));
int before = logic.Ticks;
loop.Update(30, 30, true);
Check(logic.Ticks == before + budgetAt100, "stall has bounded work");
loop.Update(0, 1, true);
Check(logic.Ticks == before + budgetAt100, "pending work stays paused");
loop.Update(.001, .001, true);
loop.Update(.001, .001, true);
Check(logic.Ticks == before + 2 * budgetAt100, "bounded debt resumes on the next running frame");
loop.Update(0, .2, false);
before = logic.Ticks;
logic.DuringTick = () => loop.ResetPending(logic);
int rendered = display.Ticks;
loop.Update(.08, .08, true);
Check(logic.Ticks == before + 1 && display.Ticks == rendered, "root transition clears debt and skips stale display");
logic.DuringTick = null;
loop.Update(.009, .009, true);
Check(logic.Ticks == before + 1, "no old-scene time enters the next scene");

foreach (double rate in new[] { -1d, 0, double.NaN, double.PositiveInfinity, double.Epsilon })
{
    try { loop.SetTickRate(rate); throw new Exception("accepted invalid target"); }
    catch (ArgumentOutOfRangeException) { }
}
Check(loop.TargetTicksPerSecond == 100, "invalid writes leave target intact");
loop.Update(0, 1, false);
logic.DuringTick = () => throw new FormatException("fixture");
try { loop.Update(.01, 1, true); throw new Exception("expected dispatch failure"); }
catch (FormatException) { }
Check(loop.ActualTicksPerSecond == 0, "partial tick excluded from measured rate");
logic.DuringTick = null;

int samples = 0;
loop.SampleCompleted += () => samples++;
loop.SetPaused(true);
before = logic.Ticks;
loop.Update(1, 1, true);
Check(logic.Ticks == before && logic.FrameSeconds == 0 && loop.ActualFramesPerSecond == 1 &&
    loop.ActualTicksPerSecond == 0 && samples == 1, "paused clock measures frames independently");
loop.Step(11);
loop.Update(0, .5, true);
Check(logic.Ticks == before + 8 && Math.Abs(logic.FrameSeconds - .40) < 1e-10, "manual steps use per-frame budget at baseline step");
loop.Update(.5, .5, true);
loop.LateUpdate(.5);
Check(logic.Ticks == before + 11 && Math.Abs(logic.LateSeconds - .15) < 1e-10 && loop.ActualTicksPerSecond == 8 &&
    loop.ActualFramesPerSecond == 2 && loop.IsPaused, "step advances the same scaled frame and late clock");
loop.Step(2);
loop.ResetPending(logic);
loop.Update(1, 1, true);
Check(logic.Ticks == before + 11 && loop.ActualTicksPerSecond == 3,
    "remaining three completed steps belong to the next wall second and outstanding requests stay with their scene");
loop.Step();
loop.SetPaused(false);
loop.Update(.01, .01, true);
Check(logic.Ticks == before + 12, "resume discards pending commands and paused wall time");
try { loop.Step(); throw new Exception("stepped unpaused"); } catch (InvalidOperationException) { }

loop.SetPaused(true);
loop.Step(3);
logic.DuringTick = () => loop.SetPaused(false);
before = logic.Ticks;
loop.Update(.25, .25, true);
loop.LateUpdate(.25);
Check(logic.Ticks == before + 1 && Math.Abs(logic.FrameSeconds - .05) < 1e-10 && Math.Abs(logic.LateSeconds - .05) < 1e-10,
    "resuming inside a manual tick preserves its frame time and cancels the remaining steps");
logic.DuringTick = () => loop.SetPaused(true);
loop.Update(.25, .25, true);
loop.SetPaused(false);
loop.LateUpdate(.25);
Check(logic.Ticks == before + 2 && Math.Abs(logic.FrameSeconds - .05) < 1e-10 && Math.Abs(logic.LateSeconds - .05) < 1e-10,
    "a pause inside a running tick keeps the completed time consistent through LateUpdate");
logic.DuringTick = null;

loop.SetTickRate(50);
for (int i = 0; i < 10000; i++) loop.Update(.02, .02, true);
var watch = new Stopwatch();
long allocated = GC.GetAllocatedBytesForCurrentThread();
before = logic.Ticks;
watch.Start();
for (int i = 0; i < 100000; i++) loop.Update(.02, .02, true);
watch.Stop();
long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
Check(bytes == 0 && logic.Ticks == before + 100000 && Math.Abs(loop.ActualTicksPerSecond.Value - 50) < .00001,
    "steady dispatch count, measured rate and allocation");
Console.WriteLine($"Offline runtime loop: 100000 frames/ticks, two recipients, {watch.Elapsed.TotalMilliseconds:F2} ms, {bytes} B.");
loop.Stop();
before = logic.Ticks;
loop.Update(1, 1, true);
Check(logic.Ticks == before && !loop.ActualTicksPerSecond.HasValue, "stop releases the loop");

foreach (double fps in new[] { 363.5, 59.94, 29.97 })
{
    var clock = new RuntimeContext(50).Loop;
    var probe = new Probe();
    clock.Bind(probe, null);
    double frame = (float)(1 / fps);
    int seconds = 0;
    clock.SampleCompleted += () =>
    {
        seconds++;
        Check(clock.ActualTicksPerSecond == 50, $"50 completed ticks in wall second {seconds} at {fps} FPS");
        Check(Math.Abs(clock.ActualFramesPerSecond.Value - fps) < .001, "FPS keeps the real frame interval");
    };
    for (int i = 0; i < Math.Ceiling(10 * fps) + 1; i++) clock.Update(frame, frame, true);
    Check(seconds == 10 && probe.Ticks >= seconds * 50, "every reported tick was dispatched");
}

var slowClock = new RuntimeContext(50).Loop;
slowClock.Bind(new Probe(), null);
for (int i = 0; i < 364; i++) slowClock.Update(.5 / 363.5, 1 / 363.5, true);
Check(slowClock.ActualTicksPerSecond == 25, "half-speed simulation measures 25 TPS against real time");
slowClock = new RuntimeContext(50).Loop;
slowClock.Bind(new Probe(), null);
slowClock.Update(2, 2, true);
Check(slowClock.ActualTicksPerSecond == RuntimeLoop.MaxTicksPerFrame / 2d, "a stall reports only completed work");

var speedProbe = new Probe();
var speedClock = new RuntimeContext(50).Loop;
speedClock.Bind(speedProbe, null);
speedClock.SetTickRate(200);
double simAccumulated = 0;
speedProbe.DuringTick = () => simAccumulated += speedProbe.Step;
for (int i = 0; i < 50; i++) speedClock.Update(.02, .02, true);
Check(speedProbe.Ticks == 200 && Math.Abs(simAccumulated - 4.0) < 1e-10 && speedClock.ActualTicksPerSecond == 200,
    "raising TPS to 200 on a 50 Hz baseline runs simulation lifecycles at 4x speed");

// H5: Reject TPS that overflows SimulationSpeed relative to a tiny baselineRate, and clamp OnUpdate/OnLateUpdate delta when frameBudget saturates.
var tinyBase = new RuntimeContext(1e-200).Loop;
tinyBase.Bind(new Probe(), null);
try { tinyBase.SetTickRate(1e200); throw new Exception("accepted rate overflowing SimulationSpeed"); }
catch (ArgumentOutOfRangeException) { }

var clampProbe = new Probe();
var clampClock = new RuntimeContext(50).Loop;
clampClock.Bind(clampProbe, null);
clampClock.SetTickRate(1e10);
clampClock.Update(1.0, 1.0, true);
clampClock.LateUpdate(1.0);
Check(clampProbe.Ticks == 256 && double.IsFinite(clampProbe.FrameSeconds) && Math.Abs(clampProbe.FrameSeconds - 256.0 / 50.0) < 1e-9 &&
    clampProbe.LateSeconds == clampProbe.FrameSeconds,
    "frameBudget cap clamps OnUpdate and OnLateUpdate simulationFrameSeconds consistently");

// L1: Mid-frame SetTickRate inside OnFixedUpdate uses consistent start-of-frame speed for OnUpdate.
var midProbe = new Probe();
var midClock = new RuntimeContext(20).Loop;
midClock.Bind(midProbe, null);
midProbe.DuringTick = () => midClock.SetTickRate(200);
midClock.Update(0.05, 0.05, true);
Check(Math.Abs(midProbe.FrameSeconds - 0.05) < 1e-12, "mid-frame SetTickRate keeps consistent start-of-frame speed for OnUpdate");

// High-TPS frames still report unscaled realSeconds and isolate IsInFixedStep strictly to the fixed-step batch.
var uiClock = new RuntimeContext(50).Loop;
var uiProbe = new Probe();
bool sawFixedInsideTick = true, sawFixedInsideUpdate = false, sawUpdatingInsideUpdate = false;
double seenRealInUpdate = -1;
uiProbe.DuringTick = () => sawFixedInsideTick &= uiClock.IsInFixedStep && uiClock.IsUpdating;
uiProbe.DuringUpdate = () =>
{
    sawFixedInsideUpdate = uiClock.IsInFixedStep;
    sawUpdatingInsideUpdate = uiClock.IsUpdating;
    seenRealInUpdate = uiClock.RealFrameSeconds;
};
uiClock.Bind(uiProbe, null);
uiClock.SetTickRate(1000);
uiClock.Update(0.02, 0.02, true);
Check(uiProbe.Ticks == 20 && sawFixedInsideTick && !sawFixedInsideUpdate && sawUpdatingInsideUpdate &&
    !uiClock.IsUpdating && !uiClock.IsInFixedStep && Math.Abs(seenRealInUpdate - 0.02) < 1e-12 && uiProbe.FrameSeconds > 0.39,
    "high-TPS update separates real frame seconds and fixed-step flag from scaled simulation time");
uiProbe.DuringTick = () => throw new InvalidOperationException("boom");
try { uiClock.Update(0.02, 0.02, true); throw new Exception("expected fixed-step failure"); }
catch (InvalidOperationException) { }
Check(!uiClock.IsInFixedStep && !uiClock.IsUpdating, "fixed-step and update flags reset after exception");

static void Check(bool passed, string message)
{
    if (!passed) throw new Exception(message);
}

sealed class Probe : IRuntimeUpdates
{
    internal int Ticks, Frames, LateFrames;
    internal double Step, FrameSeconds, LateSeconds;
    internal Action DuringTick, DuringUpdate;
    public void OnFixedUpdate(double elapsed) { Ticks++; Step = elapsed; DuringTick?.Invoke(); }
    public void OnUpdate(double elapsed) { Frames++; FrameSeconds = elapsed; DuringUpdate?.Invoke(); }
    public void OnLateUpdate(double elapsed) { LateFrames++; LateSeconds = elapsed; }
}
