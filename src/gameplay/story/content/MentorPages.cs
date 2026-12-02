using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Story.Content;

internal static class MentorPages
{
    internal static readonly string[] HandbookTopics = { "basic_trading", "food", "wholesale", "events", "barter", "contraband",
        "inspection", "display_case", "visual_inspection", "afterhours", "stolen", "upgrades", "commissary", "labels", "stamp" };
    private static ResourceId Id(string topic) => new("ps", "mentor_note", topic);
    internal static void Print(IGameItem page, string topic) => page.Get<HandwrittenNote>().Print(Id(topic));
    internal static IReadOnlyDictionary<ResourceId, NoteTemplate> Bind(I18n.I18n texts)
    {
        var result = new Dictionary<ResourceId, NoteTemplate>();
        var signature = texts.Bind(Id("signature"), "text");
        void BindTopic(string topic)
        {
            var id = Id(topic);
            var args = topic == "contraband" ? new object[] { TradeRestrictions.ContrabandMarkup(1), TradeRestrictions.ContrabandMarkup(2),
                TradeRestrictions.ContrabandMarkup(3), TradeRestrictions.ContrabandMarkup(4) } : System.Array.Empty<object>();
            result.Add(id, new NoteTemplate(id, texts.Bind(id, "title"), texts.Bind(id, "body"),
                topic == "appraisal" ? texts.Bind(id, "signature") : signature, args));
        }
        foreach (string topic in HandbookTopics) BindTopic(topic);
        BindTopic("appraisal");
        BindTopic("shotgun");
        BindTopic("scd");
        return result;
    }
}
