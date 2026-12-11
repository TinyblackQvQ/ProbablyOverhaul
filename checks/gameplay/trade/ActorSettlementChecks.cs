using System;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Trading;

internal static class ActorSettlementChecks
{
    private sealed class Wallet : TradeAbility, IItemComponent
    {
        private long balance;
        internal Wallet(long openingBalance) => balance = openingBalance;
        public override long? Funds => balance;
        protected override Action ApplyPurchase(TradeReceipt trade)
        {
            balance -= trade.Price;
            return () => balance += trade.Price;
        }
        protected override Action ApplySale(TradeReceipt trade)
        {
            balance += trade.Price;
            return () => balance -= trade.Price;
        }
    }

    internal static void Run(IItemFactory factory, ResourceId stock)
    {
        var registry = new ItemRegistry();
        var merchant = new ItemDefinition(ResourceId.Parse("trade_test::item/merchant"), ShapeGrid.SingleCell,
            b => b.Add<ITradeAbility>(new Wallet(20)));
        registry.Register(merchant);
        using var trader = new ItemFactory(registry).Create(merchant);
        Check(trader.Get<ITradeAbility>().Funds == 20, "The same trade capability must be available on an item host.");
        using var item = factory.Create(stock);
        var seller = new ComponentHost();
        var buyer = new ComponentHost();
        var paying = new Wallet(14);
        var receiving = new Wallet(0);
        buyer.Set<ITradeAbility>(paying);
        seller.Set<ITradeAbility>(receiving);
        bool canDeliver = false;
        var session = new TradeSession(seller, buyer, receipt => canDeliver && ReferenceEquals(receipt.Item, item));
        int settled = 0, notified = 0;
        session.Completed += _ => settled++;
        using var subscription = receiving.Sold.Subscribe(receipt =>
        {
            Check(receipt.Buyer == buyer && receipt.Seller == seller && receipt.Item == item &&
                receipt.Price == 12 && paying.Funds == 2 && receiving.Funds == 12, "Sale notification saw an incomplete settlement.");
            notified++;
        });
        Check(!session.TryTrade(buyer, item, 12) && paying.Funds == 14 && receiving.Funds == 0 &&
            settled == 0 && notified == 0, "Failed delivery must refund both parties and suppress receipts.");
        canDeliver = true;
        Check(!session.TryTrade(buyer, item, 12, expectedPrice: 13) && paying.Funds == 14 && receiving.Funds == 0,
            "A stale quote must leave both balances intact.");
        Check(session.TryTrade(buyer, item, 12) && settled == 1 && notified == 1, "A subsequent valid settlement must notify exactly once.");
        session.Close();
        Check(!session.TryTrade(seller, item, 1) && settled == 1 && notified == 1, "A closed interaction must not settle again.");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
