using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>A directory call may open directly at the service choices.</summary>
public class PhoneContactDefinition : FunctionDefinition
{
    private DialogueText directoryName;

    public long Number { get; }
    public HandlerSlot<Func<ShopSession, bool, IConversation>> Answer { get; }
    public DialogueText DirectoryName { get => directoryName; set { RequireEditable(); directoryName = value; } }
    /// <summary>Days until ready after a successful call. Null hides the contact from the directory.</summary>
    public HandlerSlot<Func<ShopSession, int?>> DirectoryCooldown { get; }
    private readonly string dialedKey;

    public IConversation Dial(ShopSession shop, bool quickDial = false)
    {
        var conversation = Answer.Value(shop, quickDial);
        if (conversation != null) shop.Player.Get<Story.StoryFlags>().Set(dialedKey, true);
        return conversation;
    }
    public int? DirectoryEntry(ShopSession shop) => DirectoryName != null &&
        shop.Player.Get<Story.StoryFlags>().Get<bool>(dialedKey) ? DirectoryCooldown.Value(shop) : null;
    public PhoneContactDefinition(ResourceId id, long number, Func<ShopSession, bool, IConversation> answer, Func<ShopSession, int?> directoryCooldown = null) : base(id)
    {
        if (id.Kind != "phone_contact") throw new ArgumentException("Expected a phone contact id.", nameof(id));
        if (number <= 0 || number > 999999999) throw new ArgumentOutOfRangeException(nameof(number));
        dialedKey = id.FullId + ":dialed";
        Number = number;
        Answer = DefineFunction(answer ?? throw new ArgumentNullException(nameof(answer)), nameof(Answer));
        DirectoryCooldown = DefineFunction<Func<ShopSession, int?>>(directoryCooldown ?? (static _ => null), nameof(DirectoryCooldown));
    }
}
