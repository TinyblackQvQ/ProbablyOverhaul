using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

/// <summary>The posted identity is shared by every visit of this person. A visit may have a different current bounty.</summary>
public sealed class WantedNotice : IContentDefinition
{
    public ResourceId Id { get; }
    public DialogueText Name { get; }
    public string PrintedReward { get; }
    public ShopSpriteReference Portrait { get; }
    public WantedNotice(ResourceId id, DialogueText name, string printedReward = null, ShopSpriteReference portrait = null)
    {
        if (id.Kind != "wanted_notice") throw new ArgumentException("Invalid wanted notice.");
        Id = id; Name = name ?? throw new ArgumentNullException(nameof(name)); PrintedReward = printedReward; Portrait = portrait;
    }
}

/// <summary>Optional link to the printed notice to cross out after capture.</summary>
public sealed class WantedNoticeReference : IComponent
{
    public ResourceId NoticeId { get; }
    public WantedNoticeReference(ResourceId id)
    {
        if (id.Kind != "wanted_notice") throw new ArgumentException("Expected a wanted notice ID.", nameof(id));
        NoticeId = id;
    }
}
