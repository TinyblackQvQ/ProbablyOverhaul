using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Maps a disposable keycard item ID to its <see cref="CrateLockType"/> and tooltip display order on <see cref="BuiltInFlows.KeycardLockMappings"/>.</summary>
public class KeycardLockMappingDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public ResourceId CardItemId { get; }
    public CrateLockType LockType { get; }
    public int DisplayOrder { get; }

    public KeycardLockMappingDefinition(ResourceId id, ResourceId cardItemId, CrateLockType lockType, int displayOrder = 100)
    {
        if (id.Kind != "keycard_lock_mapping")
            throw new ArgumentException("Expected a keycard_lock_mapping resource ID.", nameof(id));
        if (cardItemId.Kind != "item")
            throw new ArgumentException("Expected an item resource ID for CardItemId.", nameof(cardItemId));
        Id = id;
        CardItemId = cardItemId;
        LockType = lockType ?? throw new ArgumentNullException(nameof(lockType));
        DisplayOrder = displayOrder;
    }
}
