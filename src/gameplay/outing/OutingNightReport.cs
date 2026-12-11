using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

internal static class OutingNightReport
{
    private static readonly ResourceId Report = new("ps", "night_report", "outing");

    internal static void Configure(RegistrationPlan plan) =>
        plan.OnRegister(BuiltInFlows.PlayerProperties, writer =>
            writer.OnShopCreated(shop => shop.NightSettling.Subscribe(Settle)));

    private static void Settle(ShopNightSettling night)
    {
        var shop = night.Shop;
        int lastOuting = shop.Player.Get<PlayerOuting>().LastOutingDay;
        if (shop.Get<ShopTravel>().OutingRestNightsLeft == 1 && lastOuting < shop.Day)
            shop.Get<ShopNightServices>().AddNightReportLine(shop.Texts.Bind(Report, "ready"));
        if (lastOuting == shop.Day && !shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.WaiveOutingPenalty))
            shop.Get<ShopNightServices>().AddNightReportLine(shop.Texts.Bind(Report, "attendance_penalty"));
    }
}
