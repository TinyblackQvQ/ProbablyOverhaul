using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Story.Content;

internal sealed class CounterShotDialogue : ICounterShotDialogue
{
    internal static readonly CounterShotDialogue Instance = new();
    private static readonly ResourceId id = new("ps", "dialogue", "security/shooting");
    private static readonly string[] arrival = { "arrival", "check", "pause", "pause" };
    private static readonly string[] aug = { "aug_identified", "aug_reward", "aug_departure" };
    private static readonly string[] innocent = { "no_aug", "innocent", "arrest", "sentence", "departure" };
    private static readonly string[] capture = { "no_aug", "recognition", "warning", "bounty" };

    internal static void RegisterText(TextCatalog texts)
    {
        using var stream = typeof(CounterShotDialogue).Assembly.GetManifestResourceStream("ProbablyOverhaul.Story.CounterShotText.json");
        using var reader = new StreamReader(stream);
        using var json = new JsonTextReader(reader);
        var tables = JsonSerializer.CreateDefault().Deserialize<Dictionary<string, Dictionary<string, string>>>(json);
        foreach (var table in tables) texts.Register(table.Key, table.Value);
    }

    public IConversation OpenArrival(ShopSession shop, ShopVisit visit, SecurityOutcome outcome, string first) => Lines(shop, visit, first, arrival);

    public IConversation OpenShot(ShopSession shop, ShopVisit visit, SecurityOutcome outcome, string first) => outcome switch
    {
        SecurityOutcome.Aug => Lines(shop, visit, first, aug),
        SecurityOutcome.Innocent => Lines(shop, visit, first, innocent),
        SecurityOutcome.WantedCapture => Lines(shop, visit, first, capture),
        _ => null
    };

    private static IConversation Lines(ShopSession shop, ShopVisit visit, string first, string[] fields) =>
        new Conversation(first, cursor =>
        {
            int index = int.Parse(cursor, CultureInfo.InvariantCulture);
            string field = fields[index];
            var binding = shop.Texts.Bind(id, field);
            DialogueText text = binding;
            if (field == "recognition")
            {
                var name = visit.TryGet<WantedNoticeReference>(out var posted) ? shop.Catalog.GetNotice(posted.NoticeId).Name : shop.CurrentCustomer.LocalizedName;
                text = binding.Format(name?.Resolve(shop.Text) ?? shop.CurrentCustomer.Name);
            }
            string next = index + 1 < fields.Length ? (index + 1).ToString(CultureInfo.InvariantCulture) : null;
            return new DialogueLine("SEC", text, next);
        });
}
