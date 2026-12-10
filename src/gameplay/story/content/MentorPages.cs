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
            var sig = topic == "appraisal" ? texts.Bind(id, "signature") : signature;
            if (topic == "contraband")
            {
                result.Add(id, new NoteTemplate(id, texts.Bind(id, "title"), texts.Bind(id, "body"), sig, static item =>
                {
                    var session = SalvageContent.ShopHolder(item)?.Session ??
                        (item?.Components.Possession?.Owner as Players.Player)?.Inventory?.Session;
                    decimal mult = session?.Difficulty?.ContrabandMarkupMultiplier ?? 1m;
                    return new object[]
                    {
                        TradeRestrictions.ContrabandMarkup(1, mult),
                        TradeRestrictions.ContrabandMarkup(2, mult),
                        TradeRestrictions.ContrabandMarkup(3, mult),
                        TradeRestrictions.ContrabandMarkup(4, mult)
                    };
                }));
                return;
            }
            result.Add(id, new NoteTemplate(id, texts.Bind(id, "title"), texts.Bind(id, "body"), sig));
        }
        foreach (string topic in HandbookTopics) BindTopic(topic);
        BindTopic("appraisal");
        BindTopic("shotgun");
        BindTopic("scd");
        return result;
    }
}
