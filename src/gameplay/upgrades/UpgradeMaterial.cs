using System;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Upgrades;

/// <summary>Settle an installed upgrade material while it is still in its source inventory.</summary>
public static class UpgradeMaterial
{
    public static readonly PlayerPropertyKey<int> RetentionPercent = new("ps::player_property/upgrade_material_retention");

    public static void Consume(IGameItem material)
    {
        if (material == null) throw new ArgumentNullException(nameof(material));
        material.Runtime?.RequireMainThread();
        var holder = material.Components.Possession?.Owner;
        if (holder != null && holder.TryGet<PlayerProperties>(out var properties) &&
            properties.TryGet(RetentionPercent, out int chance) &&
            chance > 0 && (chance >= 100 || GameplayRandom.Current.Next(100) < chance)) return;
        material.Destroy();
    }
}
