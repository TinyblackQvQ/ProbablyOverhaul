using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Chemistry;

internal static class FinisherWindowText
{
    private static readonly string[] Fields =
    {
        "recipes", "match", "all_categories", "product", "volume", "base_value", "name", "preview",
        "purity", "unit_value", "total_value", "produce_count", "produce_all", "no_bottle", "empty", "output_full"
    };

    internal static void Add(ItemWriter writer, LaboratoryText texts)
    {
        var panel = new ResourceId(writer.Source, "interface", "chem_finisher");
        var catalog = writer.Texts.ForSource(panel.Source);
        foreach (string field in Fields) texts.Set(field, catalog.Bind(panel, field));
    }
}
