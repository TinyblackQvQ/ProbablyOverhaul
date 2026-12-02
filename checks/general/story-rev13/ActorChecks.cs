using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Trading;

internal static partial class Program
{
    private sealed class Wallet : TradeAbility, IItemComponent
    {
        private long balance;
        internal Wallet(long balance) { this.balance = balance; }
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

    private static void CheckActorContracts(ContentRegistration content, GameRun initial)
    {
        var seller = new ComponentHost();
        var buyer = new ComponentHost();
        seller.Set<ITradeAbility>(new Wallet(0));
        buyer.Set<ITradeAbility>(new Wallet(14));
        var buying = buyer.Get<ITradeAbility>();
        var selling = seller.Get<ITradeAbility>();
        using var merchantItem = content.ItemFactory.Create(Id("item/check_trader"));
        Check(merchantItem.Get<ITradeAbility>().Funds == 20, "items can register the same cross-host capability");
        using var item = content.ItemFactory.Create(Id("item/scav_token"));
        bool deliver = false;
        var session = new TradeSession(seller, buyer, receipt => deliver && receipt.Item == item);
        int completed = 0, sold = 0;
        session.Completed += _ => completed++;
        using var listener = selling.Sold.Subscribe(receipt => {
            Check(receipt.Buyer == buyer && receipt.Seller == seller && receipt.Item == item && receipt.Price == 12 &&
                buying.Funds == 2 && selling.Funds == 12, "actor receipt carries final state and both real hosts");
            sold++;
        });
        Check(!TradeSystem.TryTrade(session, buyer, item, 12) && buying.Funds == 14 && selling.Funds == 0 &&
            completed == 0 && sold == 0, "rejected delivery restores both parties without publishing");
        deliver = true;
        Check(!TradeSystem.TryTrade(session, buyer, item, 12, expectedPrice: 13) &&
            TradeSystem.TryTrade(session, buyer, item, 12) && completed == 1 && sold == 1, "two non-item hosts settle independently of a shop");
        session.Close();
        Check(!TradeSystem.TryTrade(session, seller, item, 1), "closed interaction rejects further settlement");

        var flags = initial.Player.Get<StoryFlags>();
        flags.Set("stage", DayOfWeek.Tuesday);
        var snapshot = initial.SaveData();
        Check((string)snapshot["player"]["components"]["flags"]["stage"] == "Tuesday", "one flat player flag table with a plain key");
        using var restored = GameRun.Restore(snapshot, content);
        Check(restored.Player.Get<StoryFlags>().Get<DayOfWeek>("stage") == DayOfWeek.Tuesday, "another reader can retrieve the same typed flag after loading");
    }
}
