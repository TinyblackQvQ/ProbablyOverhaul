using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

internal static class SentinelIllness
{
    private static readonly ResourceId SentinelReport = new("ps", "night_report", "sentinel");

    internal static void Configure(RegistrationPlan plan) =>
        plan.OnRegister(BuiltInFlows.PlayerProperties, writer =>
            writer.OnShopCreated(shop => shop.NightSettling.Subscribe(Settle)));

    private static void Settle(ShopNightSettling night)
    {
        var shop = night.Shop;
        if (!shop.Player.Properties.TryGet(ShopPlayerProperties.Sentinel,out bool active) || !active) return;
        int days = shop.Player.Properties.Get(ShopPlayerProperties.DaysSinceInjection) + 1;
        int DamageAt(int day) => day >= 14 ? 3 : day >= 10 ? 2 : day >= 7 ? 1 : 0;
        int damage = shop.Player.Properties.Get(ShopPlayerProperties.SentinelDamage) + DamageAt(days);
        shop.Player.Properties.Set(ShopPlayerProperties.DaysSinceInjection,days);
        shop.Player.Properties.Set(ShopPlayerProperties.SentinelDamage,damage);
        if (days >= 6) shop.Get<ShopNightServices>().AddNightReportLine(shop.Texts.Bind(SentinelReport,
            days >= 14 ? "critical" : days >= 10 ? "severe" : days >= 7 ? "moderate" : "mild"));
        if (damage >= 20) { shop.FinishRun("sentinel"); return; }
        if (damage > 0 && damage + DamageAt(Math.Max(days+1,7)) >= 20)
            shop.Get<ShopNightServices>().AddNightReportLine(shop.Texts.Bind(SentinelReport, "collapse_lethal"));
        else if (damage > 0 && days >= 6)
            shop.Get<ShopNightServices>().AddNightReportLine(shop.Texts.Bind(SentinelReport, damage >= 15 ? "collapse_final" :
                damage >= 10 ? "collapse_advanced" : "collapse_light"));
    }
}
