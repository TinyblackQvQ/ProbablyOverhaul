using System;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>A directory call may open directly at the service choices.</summary>
public delegate IConversation PhoneCall(ShopSession shop, bool quickDial = false);

public sealed class PhoneContactDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public long Number { get; }
    public PhoneCall Answer { get; }
    public DialogueText DirectoryName { get; set; }
    /// <summary>Days until ready after a successful call. Null hides the contact from the directory.</summary>
    public Func<ShopSession, int?> DirectoryCooldown { get; set; }
    private readonly string dialedKey;

    public IConversation Dial(ShopSession shop, bool quickDial = false)
    {
        var conversation = Answer(shop, quickDial);
        if (conversation != null) shop.Player.Get<Story.StoryFlags>().Set(dialedKey, true);
        return conversation;
    }
    public int? DirectoryEntry(ShopSession shop) => DirectoryName != null &&
        shop.Player.Get<Story.StoryFlags>().Get<bool>(dialedKey) ? DirectoryCooldown?.Invoke(shop) : null;
    public PhoneContactDefinition(ResourceId id, long number, PhoneCall answer)
    {
        if (id.Kind != "phone_contact") throw new ArgumentException("Expected a phone contact id.", nameof(id));
        if (number <= 0 || number > 999999999) throw new ArgumentOutOfRangeException(nameof(number));
        dialedKey = id.FullId + ":dialed";
        Id = id; Number = number; Answer = answer ?? throw new ArgumentNullException(nameof(answer));
    }
}
