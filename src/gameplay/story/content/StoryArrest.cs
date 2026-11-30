using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Story.Content;

internal sealed class StoryArrest : IArrestConversation
{
    private readonly string[] fields;
    internal StoryArrest(string[] fields) => this.fields = fields;
    public IConversation OpenArrest(ShopSession shop, ShopVisit visit, SecurityOutcome outcome, string cursor) =>
        new Conversation(cursor, key =>
        {
            if (key == "alarm") return new DialogueLine("SEC", "", "0", () => visit.Data["arrest.line"] = "0");
            int index = int.Parse(key);
            string field = fields[index];
            var speaker = field.Contains("client") ? shop.CurrentCustomer.LocalizedName ?? (DialogueText)shop.CurrentCustomer.Name : "SEC";
            return Line(shop, visit, speaker, field, index, fields.Length);
        });

    internal static DialogueLine Line(ShopSession shop, ShopVisit visit, DialogueText speaker, string field, int index, int count, ResourceId? textOwner = null)
    {
        string next = index + 1 < count ? (index + 1).ToString() : null;
        return new DialogueLine(speaker, shop.Texts.Bind(textOwner ?? visit.Customer, field), next,
            next == null ? null : () => visit.Data["arrest.line"] = next);
    }
}

internal sealed class StoryShot : IShotConversation
{
    private readonly int count;
    private readonly bool customerSpeaks;
    private readonly ResourceId? textOwner;
    internal StoryShot(int count, bool customerSpeaks = false, ResourceId? textOwner = null)
    { this.count = count; this.customerSpeaks = customerSpeaks; this.textOwner = textOwner; }

    public IConversation OpenShot(ShopSession shop, ShopVisit visit, SecurityOutcome outcome, string cursor) =>
        new Conversation(cursor, key =>
        {
            int index = int.Parse(key);
            var speaker = customerSpeaks ? shop.CurrentCustomer.LocalizedName ?? (DialogueText)shop.CurrentCustomer.Name : "SEC";
            return StoryArrest.Line(shop, visit, speaker, "shot_" + (index + 1), index, count, textOwner);
        });
}
