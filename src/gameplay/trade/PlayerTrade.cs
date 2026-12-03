using System;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Players;

internal sealed class PlayerTrade : TradeAbility
{
    internal static void Register(Content.RegistrationPlan plan) =>
        plan.OnRegister(PlayerPropertyRegistration.Flow, w => w.OnPlayerCreated(p => p.Set<ITradeAbility>(new PlayerTrade(p))));

    private readonly Player player;
    internal PlayerTrade(Player player) { this.player = player; }
    public override long? Funds => player.Credits;
    public override bool CanSell(TradeReceipt trade) => !trade.Item.TryGet<INotForResale>(out _) && trade.Price <= long.MaxValue - player.Credits;
    protected override Action ApplyPurchase(TradeReceipt trade)
    {
        player.AddCredits(-trade.Price);
        return () => player.AddCredits(trade.Price);
    }
    protected override Action ApplySale(TradeReceipt trade)
    {
        player.AddCredits(trade.Price);
        return () => player.AddCredits(-trade.Price);
    }
}
