using System;
using ProbablyOverhaul.Components;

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
Console.WriteLine("Core component lifecycle passed.");

interface IPrimary : IComponent { }
interface IAlias : IComponent { }

sealed class Binding : IPrimary, IAlias, IHostComponentLifetime
{
    public int Releases { get; private set; }
    public void OnRemoved() => Releases++;
}
