using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Generated;
using SeedPacks;

namespace Orchard;

public sealed class OrchardMod : ContentMod
{
    public PackWriter RetainedWriter { get; private set; }
    public OrchardMod() : base("orchard", "packs") { }
    // A mod can drive a recipe unlock from an item definition supplied by another mod.
    public static IDisposable WatchIngredient(Player player, ItemDefinition ingredient, Action<bool> setRecipeAvailable) =>
        player.HeldItems.Observe(ingredient, setRecipeAvailable);

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        ContentEntries.AddTo(plan);
        plan.OnRegister(SeedPacksMod.Packs, packs => RetainedWriter = packs);
        plan.OnPostRegister(SeedPacksMod.Packs, (packs, _) => {
            if (packs.Count != 1) throw new InvalidOperationException("Post must see all registrations.");
            packs.Add("late", 7);
        });
    }
}
