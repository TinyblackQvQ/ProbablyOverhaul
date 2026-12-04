using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

var registry = new ItemRegistry();
var definition = new ItemDefinition(ResourceId.Parse("test::item/reference_target"), ShapeGrid.SingleCell);
registry.Register(definition);
var factory = new ItemFactory(registry);
using var target = factory.Create(definition);
using var host = new SnapshotHost();
var permanent = new LinkedItem { Target = target };
host.Set<ILink>(permanent);
using var overlay = host.Override<ILink>(new LinkedItem());
var save = factory.WithSharedReferences(snapshot =>
{
    var data = host.Save(snapshot);
    data["target"] = snapshot.Save(target);
    return data;
});
if (permanent.Writes != 1) throw new Exception("The snapshot missed the hidden permanent component.");

using var restoredHost = new SnapshotHost();
var restored = new LinkedItem();
restoredHost.Set<ILink>(restored);
using var restoredOverlay = restoredHost.Override<ILink>(new LinkedItem());
using var restoredTarget = factory.WithSharedReferences(snapshot =>
{
    restoredHost.Restore(save, snapshot);
    return snapshot.Restore((JObject)save["target"]);
});
if (!ReferenceEquals(restored.Reference?.Target, restoredTarget))
    throw new Exception("Host state and its target must share the same restore scope.");
Console.WriteLine("Base host snapshot and item reference passed.");

sealed class SnapshotHost : StatefulComponentHost
{
    public JObject Save(IItemFactory snapshot)
    {
        var data = new JObject();
        WriteComponentState(data, snapshot);
        return data;
    }

    public void Restore(JObject data, IItemFactory snapshot) => ReadComponentState(data["components"], snapshot);
}

interface ILink : IComponent { }

sealed class LinkedItem : ILink, IHostStateComponent
{
    private static readonly ResourceId SnapshotId = new("test", "component", "link");
    ResourceId IHostStateComponent.StateId => SnapshotId;
    public IGameItem Target { get; set; }
    public ItemReference Reference { get; private set; }
    public int Writes { get; private set; }

    public JObject SaveState(IItemFactory factory)
    {
        Writes++;
        return new JObject { ["target"] = factory.WriteReference(Target) };
    }

    public void RestoreState(JObject data, IItemFactory factory) => Reference = factory.ReadReference(data["target"]);
}
