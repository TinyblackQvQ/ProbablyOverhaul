using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Chemistry;

public static class ChemicalDocumentSections
{
    private sealed class ChemicalIds : ItemDocumentSection<ChemicalDocumentTable, ChemicalCatalog>
    {
        internal ChemicalIds() : base("chemicalIds") { }
        public override ChemicalDocumentTable Create(ChemicalCatalog catalog) => new(catalog);
        public override ChemicalDocumentTable Read(ChemicalCatalog catalog, JToken header)
        {
            if (header != null && header is not JArray) throw new ArgumentException("Expected a chemicalIds array.");
            return new ChemicalDocumentTable(catalog, (JArray)header);
        }
        public override JToken Write(ChemicalDocumentTable table) => table.SaveIds();
    }
    private static readonly ChemicalIds ids = new();

    public static ChemicalDocumentTable UseChemicals(this ItemDataDocument document, ChemicalCatalog catalog)
    {
        if (catalog == null || !catalog.IsReady) throw new ArgumentException("A published chemical catalog is required.", nameof(catalog));
        var table = document.Use(ids, catalog);
        if (!ReferenceEquals(table.Catalog, catalog)) throw new ArgumentException("One chemical catalog is used per item document.", nameof(catalog));
        return table;
    }
}
