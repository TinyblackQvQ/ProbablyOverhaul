using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

internal static class SubstanceNightReport
{
    private static readonly ResourceId Alcohol = new("ps", "night_report", "alcohol");
    private static readonly ResourceId Nicotine = new("ps", "night_report", "nicotine");
    private static readonly ResourceId Narcotic = new("ps", "night_report", "narcotic");

    internal static void Configure(RegistrationPlan plan) =>
        plan.OnRegister(BuiltInFlows.PlayerProperties, writer =>
            writer.OnShopCreated(shop => shop.NightSettling.Subscribe(Settle)));

    private static void Settle(ShopNightSettling night)
    {
        var shop = night.Shop;
        ReportWithdrawal(shop, Alcohol, ShopPlayerProperties.AlcoholDependence, ShopPlayerProperties.DaysSinceAlcoholUse);
        ReportWithdrawal(shop, Nicotine, ShopPlayerProperties.NicotineDependence, ShopPlayerProperties.DaysSinceNicotineUse);
        ReportWithdrawal(shop, Narcotic, ShopPlayerProperties.NarcoticDependence, ShopPlayerProperties.DaysSinceNarcoticUse);
    }

    private static void ReportWithdrawal(ShopSession shop, ResourceId report, PlayerPropertyKey<bool> dependent, PlayerPropertyKey<int> daysKey)
    {
        if (!shop.Player.Properties.TryGet(dependent,out bool active) || !active) return;
        int days = shop.Player.Properties.Get(daysKey) + 1;
        if (days >= 20) shop.Get<ShopNightServices>().AddNightReportLine(shop.Texts.Bind(report, "recovery"));
        else if (days >= 3 && (daysKey != ShopPlayerProperties.DaysSinceNarcoticUse ||
            shop.Player.Properties.Get(ShopPlayerProperties.DaysSinceNarcoticRelief) >= 2))
            shop.Get<ShopNightServices>().AddNightReportLine(shop.Texts.Bind(report, "withdrawal"));
    }
}
