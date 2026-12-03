using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;

namespace ProbablyOverhaul.Shop;

public sealed class ShopTenancy : IComponent
{
    private readonly ShopSession shop;
    private ShopTenancy(ShopSession shop) => this.shop = shop;
    public ShopLease Lease { get; private set; }
    public long PropertyPrice => (shop.Difficulty?.PropertyBasePrice ?? 12000) +
        Math.Min(shop.Difficulty?.PropertyIncreaseCap ?? 5000, Math.Max(0L, shop.Day - 50L) * (shop.Difficulty?.PropertyDailyStep ?? 50));

    public void StartLease(ShopLease lease)
    {
        shop.RequireSessionThread();
        if (Lease != null) throw new InvalidOperationException("The shop already has a lease.");
        Lease = lease ?? throw new ArgumentNullException(nameof(lease));
    }

    internal static void Configure(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.Customers, writer =>
    {
        writer.RegisterShopState(static shop => new ShopTenancy(shop),
            static (tenancy, data) => { if (tenancy.Lease != null) data["lease"] = tenancy.Lease.Save(); },
            static (tenancy, data) => tenancy.Lease = data["lease"] == null ? null : ShopLease.Restore((JObject)data["lease"]));
        writer.Edit(writer.Shop.CanSettleDay).RegBefore(static (ref FunctionCall<ShopSession, bool> call) =>
        {
            if (call.Arguments.GetLease()?.Due(call.Arguments.Day) == true) call.Return(false);
        });
    });
}

public static class ShopTenancyAccess
{
    public static ShopLease GetLease(this ShopSession shop) => shop.TryGet<ShopTenancy>(out var tenancy) ? tenancy.Lease : null;
    public static bool CanResumeAfterPurchase(this ShopSession shop) => shop.GetLease()?.Purchased == true &&
        (shop.Ending == "buyout" || shop.Ending == ShopLease.MortgagePaid.FullId);
    public static bool ResumeAfterPurchase(this ShopSession shop) => shop.CanResumeAfterPurchase() && shop.TryResumeEnding(shop.Ending);
}
