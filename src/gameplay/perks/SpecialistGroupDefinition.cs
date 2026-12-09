using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Perks;

/// <summary>Profession group used by the Specialist perk to classify owned and out-of-profession network upgrades.</summary>
public class SpecialistGroupDefinition : FunctionDefinition
{
    public ISet<ResourceId> OwnerScenarios { get; }
    public ISet<ResourceId> Upgrades { get; }

    public SpecialistGroupDefinition(ResourceId id, IEnumerable<ResourceId> ownerScenarios = null, IEnumerable<ResourceId> upgrades = null)
        : base(id)
    {
        if (id.Kind != "specialist_group")
            throw new ArgumentException("Expected a specialist_group resource ID.", nameof(id));
        OwnerScenarios = ownerScenarios == null ? new HashSet<ResourceId>() : new HashSet<ResourceId>(ownerScenarios);
        Upgrades = upgrades == null ? new HashSet<ResourceId>() : new HashSet<ResourceId>(upgrades);
    }
}
