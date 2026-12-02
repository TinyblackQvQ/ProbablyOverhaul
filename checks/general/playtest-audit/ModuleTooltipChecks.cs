using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;

internal static class ModuleTooltipChecks
{
    internal static void Verify(ContentRegistration catalog, IReadOnlyDictionary<string,JObject> languages, string output)
    {
        var reference = JObject.Parse(File.ReadAllText(Path.Combine(output, "module-readouts.json")));
        var rows = new ShopItemInfoRows();
        int samples = 0;
        foreach (var (locale, table) in languages)
        {
            catalog.Texts.SetLocale(locale);
            string Native(string tableName, string key) => (string)(table[tableName + ":" + key] ?? languages["en"][tableName + ":" + key])
                ?? throw new InvalidDataException(key);
            string Mech(string key) => Native("Mechanic", key);
            string Format(string value, params object[] args) => value.Contains(":plural:", StringComparison.Ordinal)
                ? UnityEngine.Localization.SmartFormat.Smart.Format(catalog.Texts.Culture, value, args)
                : string.Format(catalog.Texts.Culture, value, args);
            string Bullet(string text) => Format(Mech("mech_list_item"), text);
            string Header() => Color("008990", Mech("mech_module_effect_header"));
            string Stat(string name, int effective, int? basis = null)
            {
                static string Signed(int n) => (n > 0 ? "+" : "") + n.ToString(CultureInfo.InvariantCulture) + "%";
                string text = Bullet(Mech("mech_module_stat_" + name) + " " + Signed(effective));
                if (basis.HasValue) text += " (" + Mech("mech_base_stat") + ": " + Signed(basis.Value) + ")";
                return Color(effective >= 0 ? "42a2aa" : "b8855a", text);
            }
            void Check(IGameItem item, IEnumerable<string> expected, bool force = false)
            {
                rows.Read(item, ItemInfoView.Details, force:force, includeItemText:true, unpaid:true);
                var rendered = Enumerable.Range(0, rows.Count).Select(i => ShopItemInfoRows.TooltipText(rows[i])).ToArray();
                var lines = expected.ToArray();
                int start = Array.IndexOf(rendered, lines[0]);
                if (start < 0 || !rendered.Skip(start).Take(lines.Length).SequenceEqual(lines) || rendered.Count(t => t == lines[0]) != 1)
                    throw new InvalidOperationException(locale + " " + item.Definition.Id + "\nexpected: " + string.Join("\n",lines) +
                        "\nrendered: " + string.Join("\n",rendered));
            }

            foreach (var entry in reference.Properties())
            {
                if (!catalog.Items.TryGet(StockItem.Item(entry.Name), out var definition)) continue;
                using var item = catalog.ItemFactory.Create(definition.Id);
                var data = (JObject)entry.Value;
                var expected = new List<string> { Header() };
                var stats = data["stats"].Values<int>().ToArray();
                string[] names = { "performance", "efficiency", "quality" };
                for (int i = 0; i < stats.Length; i++) if (stats[i] != 0) expected.Add(Stat(names[i], stats[i]));
                if ((string)data["effect"] is string key)
                {
                    var args = data["arguments"].Values<int>().Cast<object>().ToArray();
                    string value = Native("Item",key);
                    if (args.Length > 0) value = Format(value, args);
                    foreach (string raw in value.Replace("\r\n","\n").Split('\n'))
                    {
                        string body = Regex.Replace(raw, @"^\s*[-–—•](?!\d)\s*", "").TrimEnd();
                        if (body.Length > 0) expected.Add(Color("42a2aa",Bullet(body)));
                    }
                }
                Check(item, expected, true);
                samples++;
            }

            using var overclock = catalog.ItemFactory.Create(StockItem.Item("system_module_overclock"));
            var affix = overclock.Get<IModuleAffixes>();
            Require(affix.TryAddAffix(new("ps","module_affix","learning_algorithm")), "apply learning");
            var title = Color("429cbd","<b>" + Mech("mech_module_effect_learning_algorithm_name") + "</b>");
            var description = Color("429cbd",Format(Mech("mech_module_effect_learning_algorithm_desc"),1));
            overclock.Get<IModuleFastening>().Stuck = true;
            var jammed = Color("c07d7d",Mech("mech_module_stuck"));
            Check(overclock, new[]{Header(),Stat("efficiency",-44),jammed,title,description}, true);
            overclock.Get<IModuleOnUse>().AfterMachineRun(default);
            Check(overclock, new[]{Header(),Stat("performance",1),Stat("efficiency",-43),jammed,title,description});

            using var furnace = catalog.ItemFactory.Create(StockItem.Item("furnace"));
            using var module = catalog.ItemFactory.Create(StockItem.Item("system_module_performance"));
            using var node = catalog.ItemFactory.Create(StockItem.Item("node_medium"));
            node.Get<IModuleLootRoll>().Roll(new Random(73), false);
            var nodeEffects = node.Get<IModuleAffixes>();
            Require(nodeEffects.Count == 1 && nodeEffects.GetAffix(0).Id.Id == "support_node" &&
                !nodeEffects.TryAddAffix(new("ps","module_affix","top_mount")), "native node-only pool");
            var moduleEffects = module.Get<IModuleAffixes>();
            Require(!moduleEffects.TryAddAffix(new("ps","module_affix","support_node")) &&
                moduleEffects.TryAddAffix(new("ps","module_affix","receiver")), "receiver belongs to module pool");
            var grid = ProcessingWorkstation.Modules;
            var slots = furnace.Storage;
            int origin = grid.Index(1,0);
            Require(slots.TryPutItem(module, origin) && slots.TryPutItem(node,grid.Index(0,1)), "install adjoining module and node");
            Check(module,new[]{Header(),Stat("performance",17,16)},true);
            Check(node,new[]{Header(),Stat("performance",3,0),Color("429cbd","<b>" + Mech("mech_module_effect_support_node_name") + "</b>"),
                Color("429cbd",Format(Mech("mech_module_effect_support_node_desc"),20))},true);
            Require(slots.TryExportItem(grid.Index(0,1),out _),"remove node");
            Check(module,new[]{Header(),Stat("performance",16)});
            Require(slots.TryExportItem(origin,out _),"remove receiver");
            var expansion = furnace.Get<IExpandableModuleBay>();
            Require(expansion.TryExpand() && expansion.TryExpand(), "open full furnace bay");
            using var blast = catalog.ItemFactory.Create(StockItem.Item("furnace_module_blast"));
            using var feedback = catalog.ItemFactory.Create(StockItem.Item("system_module_performance"));
            Require(feedback.Get<IModuleAffixes>().TryAddAffix(new("ps","module_affix","negative_feedback")), "configure feedback");
            Require(slots.TryPutItem(feedback,origin) && slots.TryPutItem(blast,grid.Index(0,1)), "install feedback and specialist");
            Check(feedback,new[]{Header(),Stat("performance",20),Stat("efficiency",-25,0)},true);
            using var loose = catalog.ItemFactory.Create(StockItem.Item("system_module_quality"));
            Require(loose.Get<IModuleAffixes>().TryAddAffix(new("ps","module_affix","top_mount")), "apply top mount");
            var storage = new ShopGrid(5,5);
            Require(storage.PlaceInFirstSpace(loose), "place outside module grid");
            Check(loose,new[]{Header(),Stat("quality",8)},true);
            storage.Export(loose);
        }
        catalog.Texts.SetLocale("en");
        Console.WriteLine($"{samples} registered module/node stock hovers across {languages.Count} locales plus fastening, learning and installed layout changes.");
    }
    private static string Color(string rgb, string value) => "<color=#" + rgb + ">" + value + "</color>";
    private static void Require(bool value, string hint) { if (!value) throw new InvalidOperationException(hint); }
}
