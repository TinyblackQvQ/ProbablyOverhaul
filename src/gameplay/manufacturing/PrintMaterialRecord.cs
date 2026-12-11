using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Records the actual manufacturing material unit counts apportioned to a printed item instance (reused by lossless disassembly and recycling).</summary>
public interface IPrintMaterialRecord : IItemComponent
{
    bool HasRecord { get; }
    IReadOnlyDictionary<ResourceId, int> Materials { get; }
    int GetCount(ResourceId itemId);
    void SetMaterials(IEnumerable<KeyValuePair<ResourceId, int>> entries);
    void CopyFrom(IPrintMaterialRecord source);
    void Clear();
}

/// <summary>Persistent per-instance material stamp mirroring upstream 101-rev2 PRINTED_MATERIALS_STRING.</summary>
public class PrintMaterialRecord : ItemComponent, IPrintMaterialRecord, IItemStateComponent
{
    private readonly Dictionary<ResourceId, int> materials = new();

    public bool HasRecord => materials.Count > 0;
    public IReadOnlyDictionary<ResourceId, int> Materials { get; }
    public PrintMaterialRecord() => Materials = new ReadOnlyDictionary<ResourceId, int>(materials);
    public int GetCount(ResourceId itemId) => materials.TryGetValue(itemId, out int count) ? count : 0;

    public void SetMaterials(IEnumerable<KeyValuePair<ResourceId, int>> entries)
    {
        Owner?.Runtime?.RequireMainThread();
        var next = new Dictionary<ResourceId, int>();
        if (entries != null)
        {
            foreach (var entry in entries)
                if (entry.Value > 0 && entry.Key.Kind == "item")
                    next[entry.Key] = next.TryGetValue(entry.Key, out int cur) ? checked(cur + entry.Value) : entry.Value;
        }
        materials.Clear();
        foreach (var entry in next) materials.Add(entry.Key, entry.Value);
        MarkDataChanged();
    }

    public void CopyFrom(IPrintMaterialRecord source)
    {
        if (source == null || ReferenceEquals(source, this) || !source.HasRecord) return;
        SetMaterials(source.Materials);
    }

    public void Clear()
    {
        Owner?.Runtime?.RequireMainThread();
        if (materials.Count == 0) return;
        materials.Clear();
        MarkDataChanged();
    }

    /// <summary>Distributes batch material totals evenly across <paramref name="totalOutputs"/> printed copies for 0-based output <paramref name="outputIndex"/>.</summary>
    public static void StampShare(IGameItem item, IReadOnlyDictionary<ResourceId, int> batchTotals, int outputIndex, int totalOutputs)
    {
        if (item == null || batchTotals == null || batchTotals.Count == 0 || totalOutputs <= 0 || outputIndex < 0) return;
        if (!item.TryGet<IPrintMaterialRecord>(out var record)) return;
        int remainderCutoff = outputIndex;
        var share = new List<KeyValuePair<ResourceId, int>>(batchTotals.Count);
        foreach (var entry in batchTotals)
        {
            if (entry.Value <= 0) continue;
            int portion = entry.Value / totalOutputs + (remainderCutoff < entry.Value % totalOutputs ? 1 : 0);
            if (portion > 0) share.Add(new KeyValuePair<ResourceId, int>(entry.Key, portion));
        }
        if (share.Count > 0) record.SetMaterials(share);
    }

    public string StateKey => "ps::component/print_material_record";
    public int SchemaVersion => 1;

    public JObject SaveData()
    {
        if (materials.Count == 0) return new JObject();
        var obj = new JObject();
        foreach (var entry in materials)
            obj[entry.Key.FullId] = entry.Value;
        return new JObject { ["materials"] = obj };
    }

    public void ReadData(JObject data, int version)
    {
        if (version != 1) throw new ArgumentException("Invalid print material record schema version.");
        var parsed = new Dictionary<ResourceId, int>();
        if (data?["materials"] is { } token && token.Type != JTokenType.Null)
        {
            if (token is not JObject obj) throw new ArgumentException("Invalid print material record payload.");
            foreach (var prop in obj.Properties())
            {
                if (prop.Value.Type != JTokenType.Integer)
                    throw new ArgumentException("Invalid print material record count.");
                int count = (int)prop.Value;
                if (count <= 0) throw new ArgumentException("Print material record count must be positive.");
                var id = ResourceId.Parse(prop.Name);
                if (id.Kind != "item") throw new ArgumentException("Print material record key must be an item ID.");
                parsed[id] = count;
            }
        }
        materials.Clear();
        foreach (var entry in parsed) materials[entry.Key] = entry.Value;
    }
}
