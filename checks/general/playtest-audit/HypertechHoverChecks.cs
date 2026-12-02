using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;

internal static class HypertechHoverChecks
{
    private static readonly (string Id, int Draw)[] Machines = {
        ("security_alarm", 4), ("deal_maker", 25), ("desequencer", 10), ("plant_dna_manipulator", 12),
        ("evaporator", 6), ("fridge", 2), ("furnace", 8), ("hydroponic", 8), ("moisture_farm", 6),
        ("printer", 8), ("water_purifier", 4), ("ras", 5), ("wine_rack", 24), ("vending_machine", 2), ("vending_fountain", 2),
        ("turbo_booster_adv", 5), ("turbo_booster_hypertech", 5)
    };

    private sealed class DrawCounter : ItemComponent, IMachinePowerDraw
    {
        internal int Reads, Cost = 5;
        public int PowerDraw { get { Reads++; return Cost; } }
    }

    internal static void Verify(ContentRegistration content, IReadOnlyDictionary<string, JObject> languages)
    {
        var factory = content.ItemFactory;
        using var cell = factory.Create(StockItem.Item("energy_credit_hyp"));
        var rows = new ShopItemInfoRows();
        bool Contains(string expected)
        {
            for (int i = 0; i < rows.Count; i++) if (rows[i].Text == expected) return true;
            return false;
        }
        void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Hypertech cell: " + message);
        }
        foreach (var (locale, table) in languages)
        {
            content.Texts.SetLocale(locale);
            string Line(string field, params object[] args)
            {
                string key = "Mechanic:mech_hypertech_cell_" + field;
                string template = (string)table[key];
                if (string.IsNullOrEmpty(template)) template = (string)languages["en"][key];
                return args.Length == 0 ? template : string.Format(content.Texts.Culture, template, args);
            }
            void Check(IGameItem host = null, int draw = 0)
            {
                rows.Read(cell, ItemInfoView.Details, force: true, includeItemText: true);
                Require(Contains(Line("output",12)) && Contains(Line("upgrade",10,0)),locale + " base rows");
                if (host != null)
                    Require(Contains(Line("connected",host.DisplayName,draw)),locale + " " + host.Definition.Id + " expected draw " + draw);
                Require(Contains(Line("draw_ok")) == (host != null && draw <= 12) &&
                    Contains(Line("draw_over")) == (host != null && draw > 12),locale + " power admission");
            }
            Check();
            foreach (var (id, draw) in Machines)
            {
                using var host = factory.Create(StockItem.Item(id));
                var access = host.Get<IWorkstationAccess>();
                int socket = access.FindInput(cell);
                Require(socket >= 0 && access.TryPutItem(cell, socket), "insert in " + id);
                Require(host.Get<IMachinePowerDraw>().PowerDraw == draw, id + " configured draw");
                Check(host, draw);
                Require(access.TryExportItem(socket, out var returned) && ReferenceEquals(cell, returned), "remove from " + id);
                Check();
            }
        }
        content.Texts.SetLocale("en");
        using var furnace = factory.Create(StockItem.Item("furnace"));
        using var blast = factory.Create(StockItem.Item("furnace_module_blast"));
        var trays = furnace.Get<IWorkstationAccess>();
        Require(trays.TryPutItem(cell, 0), "install cell in furnace");
        rows.Read(cell, ItemInfoView.Details, force: true, includeItemText: true);
        int bay = trays.FindInput(blast);
        Require(bay >= 0 && trays.TryPutItem(blast, bay) && furnace.Get<IMachinePowerDraw>().PowerDraw == 16, "blast module doubles draw");
        Require(rows.Read(cell, ItemInfoView.Details, includeItemText: true) &&
            Contains((string)languages["en"]["Mechanic:mech_hypertech_cell_draw_over"]), "unchanged cell notices new module on next hover");
        Require(trays.TryExportItem(bay, out _) && rows.Read(cell, ItemInfoView.Details, includeItemText: true) &&
            Contains((string)languages["en"]["Mechanic:mech_hypertech_cell_draw_ok"]), "removing module restores admission on next hover");
        Require(trays.TryExportItem(0, out _), "remove cell from furnace");

        using var booster = factory.Create(StockItem.Item("turbo_booster_hypertech"));
        var charging = booster.Get<IWorkstationAccess>();
        Require(charging.TryPutItem(cell, 0), "install cell in hypertech booster");
        rows.Read(cell, ItemInfoView.Details, force: true, includeItemText: true);
        var upgrade = booster.Get<IBoosterUpgrade>();
        Require(upgrade.TryImprove() && upgrade.TryImprove() && booster.Get<IMachinePowerDraw>().PowerDraw == 15,
            "upgraded booster draws its current charging rate");
        Require(rows.Read(cell, ItemInfoView.Details, includeItemText: true) &&
            Contains((string)languages["en"]["Mechanic:mech_hypertech_cell_draw_over"]), "host upgrade updates battery hover");
        Require(charging.TryExportItem(0, out _), "remove cell from booster");

        DrawCounter drawCounter = null;
        using var probe = factory.Create(new WorkstationDefinition(new ResourceId("audit","item","draw_probe"),ShapeGrid.SingleCell,(b,d) =>
        {
            drawCounter = new DrawCounter();
            b.Add<IMachinePowerDraw>(drawCounter);
            b.Add<IWorkstationAccess>(new Workstation(d, b.Factory, 1, (_,_) => true));
        }) { DefaultName = "Meter" });
        Require(probe.Get<IWorkstationAccess>().TryPutItem(cell, 0), "install external host");
        for (int i = 0; i < 100; i++) rows.Read(cell, ItemInfoView.Details, force: true, includeItemText: true);
        Require(drawCounter.Reads == 1, "unchanged host read " + drawCounter.Reads + " times in 100 forced provider reads");
        drawCounter.Cost = 15;
        probe.Components.NotifyInformationChanged();
        Require(rows.Read(cell, ItemInfoView.Details, includeItemText: true) && drawCounter.Reads == 2 &&
            Contains((string)languages["en"]["Mechanic:mech_hypertech_cell_draw_over"]), "notified external host refreshes immediately");
        drawCounter.Cost = 3;
        System.Threading.Thread.Sleep(1010);
        Require(rows.Read(cell, ItemInfoView.Details, includeItemText: true, unscaledTime: 1.1f) && drawCounter.Reads == 3 &&
            Contains((string)languages["en"]["Mechanic:mech_hypertech_cell_draw_ok"]), "external mutation without notification noticed at next periodic sample");
        var outer = probe.Get<IWorkstationAccess>();
        Require(outer.TryExportItem(0, out _), "remove cell from external host");
        using var box = factory.Create(new WorkstationDefinition(new ResourceId("audit","item","ordinary_box"),ShapeGrid.SingleCell,(b,d) =>
            b.Add<IWorkstationAccess>(new Workstation(d,b.Factory,1,(_,_) => true))));
        Require(box.Get<IWorkstationAccess>().TryPutItem(cell, 0) && outer.TryPutItem(box, 0), "nest ordinary container in external host");
        rows.Read(cell, ItemInfoView.Details, force: true, includeItemText: true);
        Require(!Contains((string)languages["en"]["Mechanic:mech_hypertech_cell_draw_ok"]) &&
            !Contains((string)languages["en"]["Mechanic:mech_hypertech_cell_draw_over"]) && drawCounter.Reads == 3,
            "battery in nested ordinary container ignores the outer host");
    }
}
