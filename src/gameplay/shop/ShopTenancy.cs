using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Items;
using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;

namespace ProbablyOverhaul.Shop;

public sealed class ShopTenancy : IHostStateComponent, IHostComponentLifetime
{
    private static readonly ResourceId SnapshotId = new("probablystolen", "component", "tenancy");
    ResourceId IHostStateComponent.StateId => SnapshotId;

    private readonly ShopSession shop;
    private ShopTenancy(ShopSession shop) => this.shop = shop;
    JObject IHostStateComponent.SaveState(IItemFactory factory) => Lease?.Save();
    void IHostStateComponent.RestoreState(JObject data, IItemFactory factory)
    {
        var restored = ShopLease.Restore(data);
        if (Lease != null) Lease.Shop = null;
        Lease = restored;
        Lease.Shop = shop;
    }

    void IHostComponentLifetime.OnRemoved()
    {
        if (Lease != null) Lease.Shop = null;
    }
    public ShopLease Lease { get; private set; }
    public long PropertyPrice => (shop.Get<RunOpening>().Difficulty?.PropertyBasePrice ?? 12000) +
        Math.Min(shop.Get<RunOpening>().Difficulty?.PropertyIncreaseCap ?? 5000, Math.Max(0L, shop.Day - 50L) * (shop.Get<RunOpening>().Difficulty?.PropertyDailyStep ?? 50));

    public void StartLease(ShopLease lease)
    {
        shop.RequireSessionThread();
        if (Lease != null) throw new InvalidOperationException("The shop already has a lease.");
        if (lease?.Shop != null) throw new InvalidOperationException("The lease already belongs to a shop.");
        Lease = lease ?? throw new ArgumentNullException(nameof(lease));
        lease.Shop = shop;
    }

    internal static void Configure(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.Customers, writer =>
    {
        writer.OnShopCreated(static shop => shop.Set(new ShopTenancy(shop)));
        writer.Edit(writer.Shop.CanSettleDay).RegBefore(static (ref FunctionCall<ShopSession, bool> call) =>
        {
            if (call.Arguments.GetLease()?.Due(call.Arguments.Day) == true) call.Return(false);
        });
    });
}

public static class ShopTenancyAccess
{
    public static ShopLease GetLease(this ShopSession shop) => shop.TryGet<ShopTenancy>(out var tenancy) ? tenancy.Lease : null;
    public static bool OwnsPremises(this ShopSession shop) => shop.GetLease()?.Purchased == true;
    public static bool CanResumeAfterPurchase(this ShopSession shop) => shop.GetLease()?.Purchased == true &&
        (shop.Get<RunOutcome>().Ending is "buyout" or "ps::ending/buyout" || shop.Get<RunOutcome>().Ending == ShopLease.Buyout.FullId || shop.Get<RunOutcome>().Ending == ShopLease.MortgagePaid.FullId);
    public static bool ResumeAfterPurchase(this ShopSession shop) => shop.CanResumeAfterPurchase() && shop.Get<RunOutcome>().TryResume(shop.Get<RunOutcome>().Ending);
}
