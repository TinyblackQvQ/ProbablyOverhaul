using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

var domain = new Domain();
using var runtime = new RegistrationRuntime<Module, string>(domain);
var value = new ContentFlow<List<string>, int>(ResourceId.Parse("library::flow/value"));
runtime.Register(new Module("consumer", "library"));
runtime.Register(new Module("library"));
var writers = new List<string>();

runtime.Begin(schedule => schedule.Define(value, () => writers, static (writer, _) => writer, static writer => writer.Count), (schedule, module) =>
{
    Check(runtime.Phase == ContentPhase.Configuring, "Configure phase");
    Reject(() => runtime.Register(new Module("late")), "registering during configure");
    schedule.Subscribe(value, module.Source, false, (writer, _) =>
    {
        Check(runtime.CurrentFlow == value && runtime.ActiveContext == module.Source, "active registration scope");
        writer.Add(module.Source);
    });
    schedule.Subscribe(value, module.Source, true, (writer, _) => writer.Add("post-" + module.Source));
});
Check(writers.SequenceEqual(new[] { "library", "consumer", "post-library", "post-consumer" }), "module and flow order");
Check(runtime.ActiveContext == null && runtime.Results.Get(value) == 4, "completed flow and closed writer scope");
Reject(() => runtime.Register(new Module("late")), "registering during preparation");
Check(!runtime.TryActivate() && !runtime.IsActive && domain.Publishes == 0, "pending preparation");

domain.Ready = true;
bool started = false, stopped = false;
Check(runtime.TryActivate(() => Check(runtime.Phase == ContentPhase.Published && !runtime.IsActive, "published before activation"),
    () => started = runtime.IsActive && runtime.Results.Get(value) == 4,
    () => stopped = !runtime.IsActive && domain.Releases == 0), "ready publication");
Check(started && domain.Publishes == 1, "start exactly once with published content");
Reject(() => runtime.TryActivate(), "repeated activation");
runtime.Dispose();
runtime.Dispose();
Check(stopped && runtime.Phase == ContentPhase.Stopped && domain.Releases == 1, "deactivate before releasing domain");

var broken = new Domain { Ready = true, RejectPublish = true };
using var failed = new RegistrationRuntime<Module, string>(broken);
failed.Begin(_ => { }, (_, _) => { });
bool ran = false;
try { failed.TryActivate(activate: () => ran = true); throw new Exception("Expected publication failure."); }
catch (FormatException) { }
failed.Dispose();
Check(!ran && failed.Phase == ContentPhase.Failed && !failed.IsActive && broken.Releases == 1, "failed publication cleanup");

var waiting = new Domain();
using var cancelled = new RegistrationRuntime<Module, string>(waiting);
cancelled.Begin(_ => { }, (_, _) => { });
cancelled.Dispose();
Reject(() => cancelled.TryActivate(), "activation after cancellation");
Check(waiting.Publishes == 0 && waiting.Releases == 1, "stopped during preparation");

var partial = new Domain { Ready = true };
using var activating = new RegistrationRuntime<Module, string>(partial);
activating.Begin(_ => { }, (_, _) => { });
int unwound = 0;
try { activating.TryActivate(activate: () => throw new FormatException(), deactivate: () => unwound++); }
catch (FormatException) { }
Check(!activating.IsActive && unwound == 1 && partial.Releases == 1, "partially started consumer cleanup");

var closing = new Domain();
using var interrupted = new RegistrationRuntime<Module, string>(closing);
var last = new ContentFlow<List<string>, int>(ResourceId.Parse("library::flow/last"));
bool lastPublished = false;
Reject(() => interrupted.Begin(schedule =>
{
    schedule.Define(value, () => new Publisher(interrupted.Dispose), (_, _) => writers, _ => 1);
    schedule.Define(last, () => new Publisher(() => lastPublished = true), (_, _) => writers, _ => 2);
    schedule.Order(value, last);
}, (_, _) => { }), "continuing a batch stopped by its publisher");
Check(!lastPublished && closing.Releases == 1 && interrupted.Phase == ContentPhase.Stopped, "shutdown during flow publication");
Console.WriteLine("Core registration lifecycle passed.");

static void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
}

static void Reject(Action run, string name)
{
    try { run(); }
    catch (InvalidOperationException) { return; }
    throw new Exception("Accepted " + name);
}

sealed class Module : RegistrationModule
{
    internal Module(string source, params string[] dependencies) : base(source, dependencies) { }
}

sealed class Publisher : IContentFlowPublisher
{
    private readonly Action publish;
    internal Publisher(Action publish) => this.publish = publish;
    public void Publish(FlowResults results) => publish();
}

sealed class Domain : IRegistrationDomain<Module, string>
{
    internal bool Ready, RejectPublish;
    internal int Publishes, Releases;
    public string OpenContext(string source) => source;
    public void Setup(Module module, string context) { }
    public void Prepare() { }
    public bool FinishPreparation() => Ready;
    public void Publish()
    {
        if (RejectPublish) throw new FormatException();
        Publishes++;
    }
    public void Published() { }
    public void Release() => Releases++;
}
