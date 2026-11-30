using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Document-local identity binding. Runtime catalog indices are never persisted.</summary>
public sealed class ChemicalDocumentTable
{
    private readonly int[] writeIndices;
    private readonly List<string> writeIds;
    private readonly Chemical[] readBindings;
    private readonly ResourceId[] readIds;
    public ChemicalCatalog Catalog { get; }
    internal ChemicalDocumentTable(ChemicalCatalog catalog)
    {
        Catalog = catalog;
        writeIndices = new int[catalog.Count]; Array.Fill(writeIndices, -1);
        writeIds = new List<string>();
    }
    internal ChemicalDocumentTable(ChemicalCatalog catalog, JArray ids)
    {
        Catalog = catalog;
        readBindings = ids == null ? Array.Empty<Chemical>() : new Chemical[ids.Count];
        readIds = new ResourceId[readBindings.Length];
        for (int i = 0; i < readBindings.Length; i++)
        {
            if (ids[i].Type != JTokenType.String) throw new ArgumentException("Chemical identities must be strings.");
            readIds[i] = ResourceId.Parse(ids[i].Value<string>());
            catalog.TryGet(readIds[i], out readBindings[i]);
        }
    }
    public int GetOrAdd(Chemical chemical)
    {
        if (writeIndices == null) throw new InvalidOperationException("This table is read-only.");
        int index = Catalog.GetIndex(chemical);
        if (writeIndices[index] >= 0) return writeIndices[index];
        int local = writeIds.Count; writeIds.Add(chemical.Id.FullId); writeIndices[index] = local;
        return local;
    }
    public Chemical Resolve(int localIndex)
    {
        if (readBindings == null) throw new InvalidOperationException("This table is write-only.");
        if ((uint)localIndex >= (uint)readBindings.Length) throw new ArgumentException("Invalid document-local chemical index.", nameof(localIndex));
        return readBindings[localIndex] ?? throw new KeyNotFoundException("Saved chemical is unavailable: " + readIds[localIndex].FullId);
    }
    internal JArray SaveIds()
    {
        if (writeIds == null) throw new InvalidOperationException("This table is read-only.");
        return new JArray(writeIds);
    }
}
