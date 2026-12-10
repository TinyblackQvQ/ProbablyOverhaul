using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Printer chip guaranteed while unowned once the player holds the specified firearm permit level (1..3) or custom network upgrade.</summary>
public class PermitGuaranteedChipDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public int PermitLevel { get; }
    public ResourceId ChipId { get; }
    public ResourceId? RequiredUpgrade { get; }

    public PermitGuaranteedChipDefinition(ResourceId id, int permitLevel, ResourceId chipId, ResourceId? requiredUpgrade = null)
    {
        if (id.Kind != "permit_guaranteed_chip")
            throw new ArgumentException("Expected a permit_guaranteed_chip resource ID.", nameof(id));
        if (permitLevel < 1 && !requiredUpgrade.HasValue)
            throw new ArgumentOutOfRangeException(nameof(permitLevel), "Permit level must be at least 1 unless RequiredUpgrade is provided.");
        if (chipId.Kind != "item")
            throw new ArgumentException("Expected an item resource ID for ChipId.", nameof(chipId));
        if (requiredUpgrade is { } upgrade && upgrade.Kind != "network_upgrade")
            throw new ArgumentException("Expected a network_upgrade resource ID for RequiredUpgrade.", nameof(requiredUpgrade));
        Id = id;
        PermitLevel = permitLevel;
        ChipId = chipId;
        RequiredUpgrade = requiredUpgrade;
    }
}
