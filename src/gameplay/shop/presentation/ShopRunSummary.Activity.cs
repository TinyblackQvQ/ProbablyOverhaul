using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using UnityEngine;
using static ProbablyOverhaul.Unity.RunSummaryWidgets;

namespace ProbablyOverhaul.Unity;

internal sealed partial class ShopRunSummary
{
    private void Station(SummaryLayout b)
    {
        b.BeginRow(14); Stat(b,T("customers_served","Customers Served"),Number(stats.CustomersServed),Cream); b.End();
        Box(b,-1); Section(b,shop.Text("ClientName","name_georgio")); b.BeginRow(24);
        Cell(b,273,T("visits","Visits"),Number(stats.GeorgioVisits),Cream);
        Cell(b,273,T("georgio_bought","Bought from Him"),Money(stats.GeorgioBoughtFrom),Cream);
        bool lent = stats.GeorgioLent > 0;
        Cell(b,273,T("georgio_lent","Lent to Him"),lent ? Money(stats.GeorgioLent) : None,lent ? Cream : Grey);
        if (lent) Cell(b,273,T("georgio_paid","Paid Back"),stats.GeorgioPaidBack > 0 ? "+" + Money(stats.GeorgioPaidBack) : None,stats.GeorgioPaidBack > 0 ? Green : Grey);
        b.End(); b.End();
        b.BeginColumn(10); Expand(b.CurrentContainer); Section(b,T("reputation","Reputation"));
        var factions = shop.Catalog.Factions.Where(f => f.Visible.Value(shop)).ToArray();
        for (int i = 0; i < factions.Length; i++)
        {
            if (i % 3 == 0) b.BeginRow(14);
            var faction = factions[i];
            int standing = (int)shop.Player.Get<PlayerReputation>().ForFaction(faction.Id).Amount;
            b.BeginPanel(390.66666f,-1,TextAnchor.UpperLeft,12);
            Expand(b.CurrentContainer); Padding(b.CurrentContainer,18,12);
            Label(b,faction.Name.Resolve(shop.Text),16,Grey,wrap:false);
            b.BeginRow(8,TextAnchor.LowerLeft);
            Label(b,M(ShopReputationWindow.Status(standing)),20,Cream,bold:true,wrap:false);
            b.AddFlexibleSpace();
            Label(b,standing.ToString("+0;-0;0", CultureInfo.InvariantCulture),24,standing > 0 ? Green : standing < 0 ? Red : Grey,bold:true,wrap:false);
            b.End(); b.End();
            if (i % 3 == 2 || i == factions.Length - 1) b.End();
        }
        b.End();
    }

    private OutsideDestinationDefinition Destination(string id) =>
        shop.Catalog.OutsideDestinations.FirstOrDefault(d => d.Id.Source == ResourceId.VanillaSource && d.Id.Id == id);
    private string Location(string id) => Destination(id) is {} location ? location.Title?.Resolve(shop.Text) ?? location.Name : id;
    private long Visits(string id) => Destination(id) is {} location ? stats.Visits(location.Id) : 0;

    private void Nights(SummaryLayout b)
    {
        var segments = new List<(string Name,long Value,Color Color)>();
        var palette = new[] { Teal,Cream,Amber,DarkTeal,Gold };
        long visited = 0;
        foreach (var dest in shop.Catalog.OutsideDestinations)
        {
            long count = stats.Visits(dest.Id);
            if (count <= 0) continue;
            visited += count;
            segments.Add((dest.Title?.Resolve(shop.Text) ?? dest.Name,count,palette[segments.Count % palette.Length]));
        }
        long total = Math.Max(shop.Day - 1L,visited);
        if (visited < total) segments.Insert(0,(shop.Text("NetworkUpgrade","network_subtitle_Store"),total-visited,Grey));
        if (segments.Count > 0)
        {
            b.BeginColumn(10); Expand(b.CurrentContainer); b.BeginRow(8,TextAnchor.LowerLeft);
            Section(b,T("nights_went","Where Your Nights Went")); b.AddFlexibleSpace();
            Label(b,T("nights_count","{0} nights",total),18,Grey,wrap:false);
            b.End(); Segments(b,segments,false); b.End();
        }
        Box(b,-1); Section(b,Location("dumping_ground")); b.BeginRow(24);
        Cell(b,273,T("visits","Visits"),Number(Visits("dumping_ground")),Cream);
        Cell(b,273,T("scavenge_attempts","Scavenge Attempts"),Number(stats.ScavengeAttempts),Cream);
        Cell(b,273,T("scavenged_value","Value of Scavenged Items"),Money(stats.ScavengedValue),Cream);
        Cell(b,273,T("times_injured","Times Injured"),((decimal)stats.InjuriesMinor + stats.InjuriesMajor).ToString("N0",CultureInfo.InvariantCulture),Cream,
            T("injuries_split","{0} minor, {1} major",stats.InjuriesMinor,stats.InjuriesMajor));
        b.End();
        if (stats.BestFindDay >= 0)
        {
            b.AddSeparator();
            Label(b,T("best_find","Best find: {0}, worth {1} (Day {2})",stats.BestFindItem,Money(stats.BestFindValue),stats.BestFindDay),18,Grey);
        }
        b.End();
        Box(b,-1); Section(b,Location("dr_jackson")); b.BeginRow(24);
        Cell(b,273,T("visits","Visits"),Number(Visits("dr_jackson")),Cream);
        Cell(b,273,U("ui_nego_total"),Money(stats.DrJacksonSpent),Cream);
        Cell(b,273,T("jackson_machines","Machines and Modules Bought"),Number(stats.DrJacksonMachinesBought),Cream);
        b.End(); b.End();
    }

    private void Crime(SummaryLayout b)
    {
        b.BeginRow(24); Box(b,588); Section(b,U("inte_sec_record"));
        decimal total = 0;
        foreach (var crime in stats.CrimeTotals)
        {
            if (crime.Value <= 0) continue;
            KeyValue(b,shop.Texts.Bind(crime.Key,"name").Value,Money(crime.Value),20);
            total += crime.Value;
        }
        if (total == 0) Label(b,None,20,Teal);
        else { b.AddSeparator(); KeyValue(b,U("ui_nego_total"),Money(total),24,true); }
        b.End();
        Box(b,588); Section(b,U("inte_security"));
        KeyValue(b,T("inspections_passed","Inspections Passed"),T("x_of_y","{0} of {1}",stats.InspectionsPassed,stats.Inspections),20);
        KeyValue(b,T("goods_seized","Goods Seized by Inspectors"),Money(stats.GoodsSeized),20);
        KeyValue(b,T("inspector_bribes","Bribes Paid to Inspectors"),Money(stats.InspectorBribes),20);
        KeyValue(b,M("mech_afterhour_event_burglary_title"),Money(stats.BurglaryLosses),20);
        var notices = shop.Catalog.Results.Get(BuiltInFlows.WantedNotices);
        var flags = shop.Player.Get<StoryFlags>();
        int caught = notices.Count(n => flags.Get<bool>("arrested/" + n.Id.FullId));
        KeyValue(b,T("wanted_caught","Wanted Criminals Caught"),T("x_of_y","{0} of {1}",caught,notices.Count),20);
        KeyValue(b,T("wrongful_reports","Wrongful Reports"),Number(stats.WrongfulReports),20);
        KeyValue(b,T("augs_shot","Augs Shot"),Number(stats.AugsShot),20);
        b.End(); b.End();
    }
}
