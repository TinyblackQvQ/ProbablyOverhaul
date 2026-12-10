using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Trading;

namespace ProbablyOverhaul.Shop;

public partial class ShopSession
{
    private bool settlingCounterBarter;

    /// <summary>Trade distinct payments on the weighing counter for the visitor's unpriced offers.</summary>
    public bool TryAcceptCounterBarter(IReadOnlyList<IGameItem> payments = null, bool moveToCounter = true) =>
        TryAcceptCounterBarter(payments, moveToCounter, null);

    internal bool TryAcceptCounterBarter(IReadOnlyList<IGameItem> payments, bool moveToCounter, Action markCommitted)
    {
        RequireSessionThread();
        if (committingTrade) return false;
        RequireServiceAccess();
        var visit = CurrentVisit;
        var session = ActiveTrade;
        if (visit == null || session == null || !TradingCounterOpen) return false;
        var staged = new List<(TradeReceipt Receipt, int Origin)>(payments?.Count ?? 0);
        var rewards = new List<IGameItem>();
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
            if (!VisitAllowsTrade) return false;
            var distinct = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
            if (payments != null)
                foreach (var item in payments)
                {
                    if (item?.Lifecycle != ItemLifecycle.Alive || IsCustomerStock(item) || !Counter.Contains(item) ||
                        !ShopGrid.CanLift(item) || !distinct.Add(item)) return false;
                    long value = TradeValue.Of(item);
                    if (value < 0) return false;
                    staged.Add((new TradeReceipt(visit, Player, item, value), Counter.Position(item).OriginIndex));
                }
            foreach (var item in consigned.Keys)
                if (item.Lifecycle == ItemLifecycle.Alive && item != CommissionWorkpiece && !IsPricedStock(item))
                    rewards.Add(item);
            if (rewards.Count == 0 || CurrentVisit != visit || ActiveTrade != session) return false;

            var transfer = ItemPossession.BeginTransfer();
            bool committed = false;
            int attemptedPayments = 0;
            changing = true;
            try
            {
                bool exported = true;
                while (exported && attemptedPayments < staged.Count)
                    exported = Counter.Export(staged[attemptedPayments++].Receipt.Item);
                if (exported)
                {
                    foreach (var entry in staged) visit.Receive(entry.Receipt.Item, entry.Receipt.Price, Day);
                    foreach (var reward in rewards) RemoveStockTitle(reward);
                    markCommitted?.Invoke();
                    committed = true;
                    if (moveToCounter)
                        foreach (var reward in rewards)
                            if (FrontCounter.Contains(reward)) Attempt(() => MoveBarterReward(reward));
                }
            }
            catch (Exception error) { Collect(error); }
            finally
            {
                if (!committed)
                {
                    foreach (var reward in rewards)
                        if (!IsCustomerStock(reward) && reward.Lifecycle == ItemLifecycle.Alive)
                            Attempt(() => SetStock(reward, null));
                    for (int i = attemptedPayments - 1; i >= 0; i--)
                    {
                        var entry = staged[i];
                        visit.Purchases?.Remove(entry.Receipt.Item);
                        if (!entry.Receipt.Item.IsHeld() && entry.Receipt.Item.Lifecycle == ItemLifecycle.Alive)
                            Attempt(() => RestoreBarterItem(Counter, entry.Receipt.Item, entry.Origin));
                    }
                }
                changing = false;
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

        if (CurrentVisit == visit && visit.TryGet<ITradeConversation>(out var conversation))
            Attempt(() => conversation.Accepted(this, TradeDirection.PlayerBuys));
        if (DealAccepted is { } accepted)
            foreach (Action<ShopVisit, TradeDirection> listener in accepted.GetInvocationList())
                Attempt(() => listener(visit, TradeDirection.PlayerBuys));
        if (errors != null) throw new AggregateException("Counter barter committed with callback errors.", errors);
        return true;
    }

    private void MoveBarterReward(IGameItem reward)
    {
        int origin = FrontCounter.Position(reward).OriginIndex;
        try
        {
            if (FrontCounter.Export(reward)) Counter.PlaceInFirstSpace(reward);
        }
        catch (Exception moveError)
        {
            try { RestoreDetachedReward(); }
            catch (Exception restoreError) { throw new AggregateException(moveError, restoreError); }
            throw;
        }
        RestoreDetachedReward();

        void RestoreDetachedReward()
        {
            if (!reward.IsHeld() && reward.Lifecycle == ItemLifecycle.Alive)
                RestoreBarterItem(FrontCounter, reward, origin);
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
