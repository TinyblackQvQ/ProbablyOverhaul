using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Players;

public static class PlayerPropertyRegistration
{
    public static ContentFlow<PlayerPropertyWriter, PlayerPropertyRegistry> Flow { get; } =
        new(ResourceId.Parse("ps::flow/player_properties"));
    internal static FlowOrdering DefineFlow(this PlayerPropertyRegistry registry, RegistrationPlan plan) =>
        plan.Define(Flow, context => new PlayerPropertyWriter(context), () => registry);

    internal static void RegisterPlayerCarryInventory(Content.RegistrationPlan plan) =>
        plan.OnRegister(PlayerPropertyRegistration.Flow, w =>
        {
            w.OnPlayerCreated(p => p.Set(new PlayerCarryInventory(p)));
            w.OnPlayerMounted(binding =>
            {
                if (!binding.Player.TryGet<PlayerCarryInventory>(out var carry)) return;
                binding.OnRelease(carry.Unmount);
                carry.Mount(binding.Runtime);
            });
        });

    internal static void RegisterPlayerReputation(Content.RegistrationPlan plan) =>
        plan.OnRegister(PlayerPropertyRegistration.Flow, w =>
        {
            var catalog = w.Shop;
            w.OnPlayerCreated(p => p.Set(new PlayerReputation(p, catalog.Factions)));
            w.OnPlayerMounted(binding =>
            {
                if (!binding.Player.TryGet<PlayerReputation>(out var reputation)) return;
                binding.OnRelease(reputation.Unmount);
                reputation.Mount();
            });
        });

    internal static void RegisterPlayerOuting(Content.RegistrationPlan plan) =>
        plan.OnRegister(PlayerPropertyRegistration.Flow, w =>
        {
            w.OnPlayerCreated(p => p.Set(new PlayerOuting(p)));
            w.OnPlayerMounted(binding =>
            {
                if (!binding.Player.TryGet<PlayerOuting>(out var outing)) return;
                binding.OnRelease(() => outing.Ground?.Unmount());
                outing.Ground?.Mount(binding.Runtime);
            });
        });
}
