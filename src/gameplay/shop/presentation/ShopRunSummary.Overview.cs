using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static ProbablyOverhaul.Unity.RunSummaryWidgets;

namespace ProbablyOverhaul.Unity;

internal sealed partial class ShopRunSummary
{
    private void Overview(SummaryLayout b)
    {
        var definitions = shop.Catalog.Results.Get(BuiltInFlows.Perks).Definitions;
        var perks = shop.StartingPerks.Select(id => definitions.FirstOrDefault(p => p.Id.Equals(id))).Where(p => p?.Starting != null).ToArray();
        if (perks.Length > 0)
        {
            b.BeginColumn(10); Expand(b.CurrentContainer);
            Section(b,shop.Text("MainMenu","main_starting_perk"));
            var (width, spacing) = PerkRowMetrics(perks.Length);
            b.BeginRow(spacing);
            foreach (var perk in perks) Perk(b,perk,width);
            b.End(); b.End();
        }
        b.BeginRow(14);
        Stat(b,T("days_survived","Days Survived"),Number(shop.Day),Cream);
        long worth = stats.NetWorthByDay.Count == 0 ? shop.Get<IShopRunStatistics>().EstimateNetWorth(shop) : stats.NetWorthByDay[stats.NetWorthByDay.Count - 1];
        Stat(b,U("calendar_estimated_wealth"),Money(worth),Cream);
        if (shop.Get<ShopTenancy>().Lease?.Purchased == true && stats.StorePrice > 0)
            Stat(b,M("mech_end_buyout_reason"),Money(stats.StorePrice),Gold);
        else Stat(b,T("customers_served","Customers Served"),Number(stats.CustomersServed),Cream);
        Stat(b,T("total_sales","Total Sales"),Money(stats.TotalSales),Cream);
        b.End();

        var facts = new List<(string Title,string Body)>();
        void Highlight(string key, string caption, string format, params object[] args) =>
            facts.Add((T("hl_" + key, caption), T("hl_" + key + "_text",format,args)));
        if (stats.BestDay >= 0 && stats.BestDaySales > 0)
            Highlight("best_day","Best Day","Day {0}: {1} of goods sold",stats.BestDay,Money(stats.BestDaySales));
        if (stats.BestFlipDay >= 0)
            Highlight("best_flip","Best Flip","{0}: bought for {1}, sold for {2}",stats.BestFlipItem,Money(stats.BestFlipBought),Money(stats.BestFlipSold));
        if (stats.BiggestSaleDay >= 0)
            Highlight("biggest_sale","Biggest Sale","{0} to {1}: {2}",stats.BiggestSaleItem,stats.BiggestSaleClient,Money(stats.BiggestSaleValue));
        if (stats.BestFindDay >= 0)
            Highlight("best_find","Best Find","{0}, worth {1} (Day {2})",stats.BestFindItem,Money(stats.BestFindValue),stats.BestFindDay);
        if (stats.WorstBurglaryDay >= 0)
            Highlight("worst_night","Worst Night","Burglary on Day {0}: {1} of stock taken",stats.WorstBurglaryDay,Money(stats.WorstBurglaryValue));
        if (stats.ClosestCallDay >= 0)
            Highlight("closest_call","Closest Call","Paid on Day {0} with {1} to spare",stats.ClosestCallDay,Money(stats.ClosestCallCredits));
        if (facts.Count == 0) return;
        b.BeginColumn(12); Expand(b.CurrentContainer);
        Section(b,T("highlights","Highlights"));
        for (int i = 0; i < facts.Count; i++)
        {
            if (i % 3 == 0) b.BeginRow(36);
            b.BeginColumn(2); Width(b.CurrentContainer,376); Expand(b.CurrentContainer);
            Label(b,facts[i].Title,16,Teal);
            Label(b,facts[i].Body,20,Grey);
            b.End();
            if (i % 3 == 2 || i == facts.Count - 1) b.End();
        }
        b.End();
    }

    internal static (float Width, float Spacing) PerkRowMetrics(int count)
    {
        const float available = 1200, normalWidth = 120, normalSpacing = 28, minimumSpacing = 8;
        if (count <= 1 || count * normalWidth + (count - 1) * normalSpacing <= available)
            return (normalWidth, normalSpacing);
        float gap = (float)Math.Floor((available - count * normalWidth) / (count - 1));
        if (gap >= minimumSpacing) return (normalWidth, gap);
        float width = (float)Math.Floor((available - (count - 1) * minimumSpacing) / count);
        return (Math.Max(64, width), minimumSpacing);
    }

    private void Perk(SummaryLayout b, PerkDefinition perk, float width)
    {
        b.BeginColumn(8,TextAnchor.UpperCenter);
        Width(b.CurrentContainer,width);
        var slot = Rect(b.CurrentContainer,"perk_slot");
        SummaryLayout.Plate(slot,b.Art("perk_slot_normal"));
        Width(slot,64);
        var size = Size(slot);
        size.minHeight = size.preferredHeight = 72;
        Sprite art = perk.Starting.Icon is ProbablyOverhaul.Resources.ResourceId graphic ? visuals.Assets.GetSprite(graphic) :
            b.Art("perk/" + perk.Id.Id) ?? b.Art("perk/default");
        if (art)
        {
            var icon = Center(slot,"icon",0,0,64,64);
            float scale = Mathf.Max(1,Mathf.Floor(64 / Mathf.Max(art.rect.width,art.rect.height)));
            icon.sizeDelta = art.rect.size * scale;
            var image = SummaryLayout.Plate(icon,art);
            image.color = perk.Starting.Disposition switch { PerkDisposition.Positive => Green, PerkDisposition.Negative => Red, _ => Amber };
        }
        var name = Label(b,perk.Starting.Title?.Value ?? perk.Id.Id,16,Grey);
        name.alignment = TextAlignmentOptions.Top;
        name.enableAutoSizing = true;
        name.fontSizeMin = 11;
        name.fontSizeMax = 16;
        Width(name.rectTransform,width); Size(name.rectTransform).preferredHeight = 40;
        b.End();
    }
}
