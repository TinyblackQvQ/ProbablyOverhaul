using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

public sealed partial class ShopCounterTrade
{
    private bool settlingCounterBarter;
    internal bool BarterSettling => settlingCounterBarter;

    /// <summary>Trade distinct counter payments for exactly the current visit's displayed barter goods.
    /// Their Completed state and both parties' ownership are final before possession and trade notifications.</summary>
    public bool TryAcceptCounterBarter(IReadOnlyList<IGameItem> payments = null, bool moveToCounter = true) =>
        TrySettleCounterBarter(() => payments ?? Array.Empty<IGameItem>(), moveToCounter);

    /// <summary>Evaluate the visitor's payment conditions inside the same guarded transaction. Return null to
    /// decline, an empty list for a free reward, or the distinct payment instances to exchange.</summary>
    public bool TrySettleCounterBarter(Func<IReadOnlyList<IGameItem>> selectPayments, bool moveToCounter = true)
    {
        if (selectPayments == null) throw new ArgumentNullException(nameof(selectPayments));
        shop.RequireSessionThread();
        if (CommittingTrade || shop.ChangingInventory) return false;
        shop.RequireServiceAccess();
        var visit = shop.CurrentVisit;
        var session = shop.ActiveTrade;
        List<Exception> errors = null;
        void Collect(Exception error) => (errors ??= new()).Add(error);
        void Attempt(Action action)
        {
            try { action(); }
            catch (Exception error) { Collect(error); }
        }

        settlingCounterBarter = true;
        try
        {
            if (visit == null || session == null || !shop.Get<ShopTravel>().TradingCounterOpen || !VisitAllowsTrade ||
                !visit.TryGet<ICounterBarterGoods>(out var goods) || !goods.CanSettle) return false;
            var settlement = goods.Settlement;
            if (settlement == null || settlement.Completed) return false;
            var payments = selectPayments();
            if (payments == null) return false;
            var staged = new List<(TradeReceipt Receipt, int Origin)>(payments.Count);
            var rewards = new List<IGameItem>();
            var distinct = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
            foreach (var item in payments)
            {
                if (item?.Lifecycle != ItemLifecycle.Alive || VisitTradeStock.Contains(shop.CurrentVisit, item) || !shop.Counter.Contains(item) ||
                    !ShopGrid.CanLift(item) || !distinct.Add(item)) return false;
                long value = TradeValue.Of(item);
                if (value < 0) return false;
                staged.Add((new TradeReceipt(visit, shop.Player, item, value), shop.Counter.Position(item).OriginIndex));
            }
            foreach (var item in goods.Items)
            {
                if (!IsBarterGood(item) || !distinct.Add(item)) return false;
                rewards.Add(item);
            }
            if (rewards.Count == 0 || !goods.CanSettle || !ReferenceEquals(goods.Settlement, settlement) ||
                shop.CurrentVisit != visit || shop.ActiveTrade != session ||
                !visit.TryGet<ICounterBarterGoods>(out var active) || !ReferenceEquals(active, goods)) return false;
            // Appraisal and eligibility call public policies. Recheck the actual titles and positions after those callbacks.
            foreach (var reward in rewards)
                if (!IsBarterGood(reward)) return false;
            foreach (var entry in staged)
                if (VisitTradeStock.Contains(shop.CurrentVisit, entry.Receipt.Item) || !shop.Counter.Contains(entry.Receipt.Item) ||
                    shop.Counter.Position(entry.Receipt.Item).OriginIndex != entry.Origin) return false;

            var frontRewards = moveToCounter ? rewards.FindAll(shop.FrontCounter.Contains) : null;
            var transfer = ItemPossession.BeginTransfer();
            bool committed = false;
            int attemptedPayments = 0;
            shop.ChangingInventory = true;
            try
            {
                bool exported = true;
                while (exported && attemptedPayments < staged.Count)
                    exported = shop.Counter.Export(staged[attemptedPayments++].Receipt.Item);
                if (exported)
                {
                    foreach (var entry in staged) visit.Get<VisitTrading>().Receive(entry.Receipt.Item, entry.Receipt.Price, shop.Day);
                    var stock = visit.Get<VisitTradeStock>();
                    foreach (var reward in rewards) stock.Release(reward);
                    settlement.Complete();
                    committed = true;
                    foreach (var entry in staged) entry.Receipt.Item.TransferOwnership(visit.OwnerId);
                    foreach (var reward in rewards) reward.TransferOwnership(shop.Player.OwnerId);
                    if (moveToCounter)
                    {
                        var frontItems = new List<IGameItem>();
                        foreach (var placement in shop.FrontCounter.Placed)
                            if (!VisitTradeStock.Contains(shop.CurrentVisit, placement.Item)) frontItems.Add(placement.Item);
                        foreach (var item in frontItems)
                            Attempt(() => MoveBarterItem(shop.FrontCounter, shop.Counter, item));
                        foreach (var reward in frontRewards)
                            Attempt(() => CollectBarterReward(reward));
                    }
                }
            }
            catch (Exception error) { Collect(error); }
            finally
            {
                if (!committed)
                {
                    foreach (var reward in rewards)
                        if (!VisitTradeStock.Contains(shop.CurrentVisit, reward) && reward.Lifecycle == ItemLifecycle.Alive)
                            Attempt(() => visit.Get<VisitTradeStock>().SetTerms(reward, default));
                    for (int i = attemptedPayments - 1; i >= 0; i--)
                    {
                        var entry = staged[i];
                        visit.Get<VisitTrading>().Purchases?.Remove(entry.Receipt.Item);
                        if (!entry.Receipt.Item.IsHeld() && entry.Receipt.Item.Lifecycle == ItemLifecycle.Alive)
                            Attempt(() => RestoreBarterItem(shop.Counter, entry.Receipt.Item, entry.Origin));
                    }
                }
                shop.ChangingInventory = false;
                try { transfer.Dispose(); }
                catch (Exception error) { Collect(error); }
            }
            if (!committed)
            {
                if (errors != null) throw new AggregateException("Counter barter could not be committed.", errors);
                return false;
            }

            // Observers may inspect or save the completed visit. Send each receipt to all subscribers.
            foreach (var entry in staged)
            {
                if (SaleSettled is { } settled)
                    foreach (Action<ShopVisit, TradeReceipt> listener in settled.GetInvocationList())
                        Attempt(() => listener(visit, entry.Receipt));
                session.UpdateItem(visit, entry.Receipt.Item, Collect);
            }
            foreach (var reward in rewards) session.UpdateItem(visit, reward, Collect);
        }
        finally { settlingCounterBarter = false; }

        if (shop.CurrentVisit == visit && visit.TryGet<ITradeConversation>(out var conversation))
            Attempt(() => conversation.Accepted(shop, TradeDirection.PlayerBuys));
        if (DealAccepted is { } accepted)
            foreach (Action<ShopVisit, TradeDirection> listener in accepted.GetInvocationList())
                Attempt(() => listener(visit, TradeDirection.PlayerBuys));
        if (errors != null) throw new AggregateException("Counter barter committed with callback errors.", errors);
        return true;
    }

    private void CollectBarterReward(IGameItem reward)
    {
        if (!shop.Catalog.CollectBarterReward.Value(shop, reward)) return;
        ShopGrid inventory;
        if (shop.Get<ShopTravel>().IsOutside) inventory = shop.Get<ShopTravel>().OutingGround;
        else inventory = shop.Accepts(reward, ShopArea.Storage) ? shop.Storage : null;
        if (inventory != null) MoveBarterItem(shop.Counter.Contains(reward) ? shop.Counter : shop.FrontCounter, inventory, reward);
    }

    private static void MoveBarterItem(ShopGrid source, ShopGrid destination, IGameItem item)
    {
        if (!source.Contains(item)) return;
        int origin = source.Position(item).OriginIndex;
        try
        {
            if (source.Export(item)) destination.PlaceInFirstSpace(item);
        }
        catch (Exception moveError)
        {
            try { RestoreDetachedItem(); }
            catch (Exception restoreError) { throw new AggregateException(moveError, restoreError); }
            throw;
        }
        RestoreDetachedItem();

        void RestoreDetachedItem()
        {
            if (!item.IsHeld() && item.Lifecycle == ItemLifecycle.Alive)
                RestoreBarterItem(source, item, origin);
        }
    }

    private static void RestoreBarterItem(ShopGrid grid, IGameItem item, int origin)
    {
        int x = origin % grid.Width, y = origin / grid.Width;
        try { grid.Place(item, x, y); }
        finally
        {
            if (!item.IsHeld() && item.Lifecycle == ItemLifecycle.Alive) grid.KeepPending(item, x, y);
        }
    }
}
