using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using UnityEngine;
using static ProbablyOverhaul.Unity.RunSummaryWidgets;

namespace ProbablyOverhaul.Unity;

internal sealed partial class ShopRunSummary
{
    private void MoneyPage(SummaryLayout b)
    {
        b.BeginRow(14);
        Stat(b,T("total_sales","Total Sales"),Money(stats.TotalSales),Cream);
        Stat(b,T("stock_bought","Stock Bought"),Money(stats.StockSpent),Cream);
        Stat(b,shop.Text("Item","item_vending_machine_name"),Money(stats.VendingIncome),Cream);
        Stat(b,shop.Text("Item","item_vending_fountain_name"),Money(stats.FountainIncome),Cream);
        b.End();
        Chart(b,U("calendar_estimated_wealth"),stats.NetWorthByDay,stats.SeriesStartDay,Teal);
        Chart(b,M("mech_credits"),stats.CreditsByDay,stats.SeriesStartDay,Cream);
    }

    private IEnumerable<string> StoreHistory()
    {
        var tenancy = shop.Get<ShopTenancy>();
        bool owned = tenancy.Lease?.Purchased == true;
        if (stats.StoreBoughtDay >= 0 && !stats.StoreBoughtWithMortgage)
            yield return T("store_cash","Bought with cash on Day {0} for {1}",stats.StoreBoughtDay,Money(stats.StorePrice));
        else if (stats.MortgageTakenDay >= 0)
        {
            yield return owned
                ? T("store_mortgage_paid","Mortgage taken on Day {0} for a price of {1}, paid off on Day {2}",stats.MortgageTakenDay,Money(stats.StorePrice),stats.StoreBoughtDay)
                : T("store_mortgage_running","Mortgage taken on Day {0} for a price of {1}: {2} of {3} weekly payments made",stats.MortgageTakenDay,Money(stats.StorePrice),stats.MortgageWeeksPaid,stats.MortgageWeeks);
            yield return T("store_mortgage_total","Paid {0}: a {1} down payment and {2} weekly payments of {3}",Money(stats.MortgagePaid),Money(stats.MortgageDownPayment),stats.MortgageWeeksPaid,Money(stats.MortgageWeeklyPayment));
        }
        else if (!owned) yield return T("store_renting","Still renting. The store's price on the last day: {0}",Money(tenancy.PropertyPrice));
    }

    private void Expenses(SummaryLayout b)
    {
        b.BeginRow(14);
        Stat(b,T("rent_paid","Rent Paid to the Landlord"),Money(stats.RentPaid),Cream);
        Stat(b,M("service_power"),Money(stats.PowerSpent),Cream);
        Stat(b,M("service_janitorial"),Money(stats.JanitorialSpent),Cream);
        Stat(b,M("service_insurance"),Money(stats.InsuranceSpent),Cream);
        b.End();
        b.BeginRow(24);
        var rows = StoreHistory().ToArray();
        if (rows.Length > 0)
        {
            Box(b,588); Section(b,M("mech_end_buyout_reason"));
            foreach (var row in rows) Label(b,row,18,Grey);
            b.End();
        }
        Box(b,588);
        Section(b,shop.Text("Item","item_business_permit_name"));
        if (shop.Player.Get<StoryFlags>().Get<int>(BusinessPermit.BoughtDay) <= 0) Label(b,None,18,Grey);
        else if (stats.PermitBoughtDay >= 0)
            Label(b,T("permit_bought","Bought on Day {0} for {1}",stats.PermitBoughtDay,Money(stats.PermitPrice)),18,Grey);
        KeyValue(b,T("bribes","Bribes"),stats.PermitBribes > 0 ? Money(stats.PermitBribes) : None,18);
        Label(b,shop.Text("ClientName","name_trade_board_official"),16,Grey);
        b.End(); b.End();

        var costs = new (string Name,long Value,Color Color)[] {
            (T("stock_bought","Stock Bought"),stats.StockSpent,Teal), (M("mech_calendar_keyword_rent"),stats.RentPaid,Cream),
            (M("mech_end_buyout_reason"),stats.StoreBoughtDay >= 0 && !stats.StoreBoughtWithMortgage ? stats.StorePrice : 0,Gold),
            (M("event_mortgage_payment"),stats.MortgagePaid,Gold), (Location("dr_jackson"),stats.DrJacksonSpent,DarkTeal),
            (M("service_power"),stats.PowerSpent,Amber), (M("service_janitorial"),stats.JanitorialSpent,White),
            (M("service_insurance"),stats.InsuranceSpent,Rust), (U("inte_wild_network"),stats.WildNetworkSpent,Grey),
            (T("seg_permit","Permit and Bribes"),(long)System.Math.Min(long.MaxValue,(decimal)stats.PermitPrice + stats.PermitBribes),Red)
        };
        decimal total = costs.Where(r => r.Value > 0).Sum(r => (decimal)r.Value);
        if (total > 0)
        {
            b.BeginColumn(10); Expand(b.CurrentContainer);
            b.BeginRow(8,TextAnchor.LowerLeft);
            Section(b,T("where_money_went","Where the Money Went"));
            b.AddFlexibleSpace();
            Label(b,U("ui_nego_total"),18,Grey,wrap:false); Label(b,Money(total),18,Cream,wrap:false);
            b.End();
            Segments(b,costs,true); b.End();
        }
        b.BeginRow(36);
        decimal weeks = (decimal)stats.RentWeeksPaid + stats.RentWeeksMissed;
        string rent = stats.RentWeeksMissed == 0
            ? T("rent_weeks_value","{0} of {1}, none missed",stats.RentWeeksPaid,weeks)
            : T("rent_weeks_value_missed","{0} of {1}, {2} missed",stats.RentWeeksPaid,weeks,stats.RentWeeksMissed);
        Fact(b,T("rent_weeks","Rent Weeks Paid"),rent);
        Fact(b,U("inte_wild_network"),Number(stats.WildUpgradesBought)); b.End();
    }
}
