using System;
using ProbablyOverhaul.Components;

if (args.Length != 0)
{
    if (args.Length != 1 || args[0] != "--performance")
        throw new ArgumentException("Use --performance to run the isolated cached-read probe.");
    ModifiablePropertyChecks.MeasureReads();
    return;
}
ModifiablePropertyChecks.Run();

using var host = new LayeredComponentHost();
var basis = new Binding();
var temporary = new Binding();
host.Set<IPrimary>(basis);
host.Set<IAlias>(basis);
var lower = host.Override<IPrimary>(temporary);
var upper = host.Override<IPrimary>(temporary);
lower.Dispose();
if (!ReferenceEquals(host.Get<IPrimary>(), temporary) || temporary.Releases != 0)
    throw new Exception("Releasing a lower override detached the active instance.");
if (!host.Remove<IPrimary>(basis) || basis.Releases != 0 || !ReferenceEquals(host.Get<IAlias>(), basis))
    throw new Exception("Removing a permanent contract detached its other alias.");
host.Dispose();
upper.Dispose();
if (basis.Releases != 1 || temporary.Releases != 1 || host.TryGet<IPrimary>(out _) || host.TryGet<IAlias>(out _))
    throw new Exception("Disposal must release each component exactly once and invalidate its handles.");
IWritableBaseProperty<int, decimal> property = new ModifiableProperty<int, decimal>(10,
    static (basis, current, fraction) => checked(current + (int)(basis * fraction)));
var left = new object();
var right = new object();
int publications = 0;
property.Changed += (old, current) => publications++;
property.SetModifier(left, .2m);
property.SetModifier(right, .2m);
property.SetBase(50);
if (property.BaseValue != 50 || property.Value != 70 || publications != 3)
    throw new Exception("Each attached modifier must see the same updated base.");
try { property.SetModifier(left, decimal.MaxValue); throw new Exception("Expected overflowing source replacement to fail."); }
catch (OverflowException) { }
property.RemoveModifier(right);
if (property.Value != 60 || property.ModifierCount != 1 || publications != 4)
    throw new Exception("A rejected modifier leaked into the next committed value.");
Console.WriteLine("Core component lifecycle and independent modifiers passed.");

interface IPrimary : IComponent { }
interface IAlias : IComponent { }

sealed class Binding : IPrimary, IAlias, IHostComponentLifetime
{
    public int Releases { get; private set; }
    public void OnRemoved() => Releases++;
}
