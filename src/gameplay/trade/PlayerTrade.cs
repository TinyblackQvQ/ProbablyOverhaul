using System;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Players;

internal sealed class PlayerTrade : TradeAbility
{
    internal static void Register(Content.RegistrationPlan plan) =>
        plan.OnRegister(PlayerPropertyRegistration.Flow, w => w.OnPlayerCreated(p => p.Set<ITradeAbility>(new PlayerTrade(p))));

    private readonly Player player;
    internal PlayerTrade(Player player) { this.player = player; }
    public override long? Funds => player.Get<IPlayerWallet>().Balance;
    public override bool CanSell(TradeReceipt trade) => !trade.Item.TryGet<INotForResale>(out _) && trade.Price <= long.MaxValue - player.Get<IPlayerWallet>().Balance;
    protected override Action ApplyPurchase(TradeReceipt trade)
    {
        var wallet = player.Get<IPlayerWallet>();
        wallet.Add(-trade.Price);
        return () => wallet.Add(trade.Price);
    }
    protected override Action ApplySale(TradeReceipt trade)
    {
        var wallet = player.Get<IPlayerWallet>();
        wallet.Add(trade.Price);
        return () => wallet.Add(-trade.Price);
    }
}
