using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Story;

public enum StoryStatus { Inactive, Active, Finished }

/// <summary>Run-owned progress. An object stores active local data, null stores a completion.</summary>
public sealed class StoryProgress : Components.IHostComponentLifetime
{
    private readonly Dictionary<ResourceId, JObject> records = new();
    private StoryEventHost host;
    public StoryStatus Status(ResourceId id) => !records.TryGetValue(id, out var state) ? StoryStatus.Inactive :
        state == null ? StoryStatus.Finished : StoryStatus.Active;

    public StoryEventHost Mount(StoryCatalog catalog, ResourceId scene, object sceneContext, ItemRuntimeContext runtime)
    {
        if (host != null) throw new InvalidOperationException("Unmount the active story host before changing scenes.");
        if (catalog?.IsReady != true || scene.Kind != "scene" || sceneContext == null || runtime == null)
            throw new ArgumentException("Expected a published catalog, scene, scene context and runtime.");
        runtime.RequireMainThread();
        host = new StoryEventHost(this, catalog, scene, sceneContext, runtime);
        try { host.Initialize(); return host; }
        catch (Exception mountError)
        {
            try { host.Dispose(); }
            catch (Exception cleanupError) { throw new AggregateException(mountError, cleanupError); }
            throw;
        }
    }

    internal bool Activate(StoryEventDefinition definition)
    {
        var status = Status(definition.Id);
        if (status == StoryStatus.Active || status == StoryStatus.Finished && !definition.Repeatable) return false;
        records[definition.Id] = new JObject();
        return true;
    }
    internal JObject State(ResourceId id) => records[id];
    internal void Finish(ResourceId id) => records[id] = null;
    // A departed Mod instance may still hold its old JObject reference.
    internal void Detach(ResourceId id) => records[id] = (JObject)State(id).DeepClone();
    internal void Release() => host = null;
    internal void RequireIdle() => host?.RequireIdle();
    void Components.IHostComponentLifetime.OnRemoved() => Close();
    internal void Close() => host?.Dispose();

    public JObject SaveData()
    {
        RequireIdle();
        var result = new JObject();
        foreach (var pair in records) result[pair.Key.FullId] = pair.Value?.DeepClone() ?? JValue.CreateNull();
        return result;
    }
    internal void ReadSnapshot(JObject snapshot)
    {
        if (snapshot == null) return;
        foreach (var entry in snapshot.Properties())
        {
            var id = ResourceId.Parse(entry.Name);
            if (id.Kind != "story" || entry.Value.Type != JTokenType.Null && entry.Value.Type != JTokenType.Object)
                throw new ArgumentException("Invalid saved story event " + entry.Name);
            records.Add(id, entry.Value is JObject data ? (JObject)data.DeepClone() : null);
        }
    }
}
