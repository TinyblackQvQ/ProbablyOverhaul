using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Unity;

internal static class Program
{
    private sealed class Rows : IItemInfoWriter
    {
        internal readonly JArray Values = new();
        public void Add(ItemInfoEntry entry) => Values.Add(new JObject { ["title"] = entry.Title, ["text"] = entry.Text });
    }

    private static int Main(string[] args)
    {
        if (args.Length < 3) throw new ArgumentException("Pass the installed Managed directory, output path or --shop-only, and the locale exports (including en.json).");
        AssemblyLoadContext.Default.Resolving += (context,name) =>
        {
            var path = Path.GetFullPath(Path.Combine(args[0],name.Name+".dll"));
            return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        };
        return Export(args[1], args.Skip(2));
    }

    private static int Export(string path, IEnumerable<string> localeExports)
    {
        using var events = new EventBus(error => throw error);
        var items = new ItemRegistry();
        var catalog = new ContentRegistration(items,events);
        using var importer = new VanillaLocalizationSource(catalog.Texts, items, catalog.Categories, catalog.Assets);
        var bindings = new SortedDictionary<string,string>(StringComparer.Ordinal);
        catalog.Texts.BindingObserver = text => bindings[text.FullKey] = text.Value;
        var native = new JObject();
        ProbablyOverhaul.I18n.TextRef Bind(ResourceId id,string field,string key,string fallback)
        {
            if (NativeItemTextFields.OpeningTable(id.Kind,key) is string table)
            {
                var text = importer.BindVanilla(id, field, table, key, fallback);
                native[text.FullKey] = table + ":" + key;
                return text;
            }
            return catalog.Texts.ForSource(id.Source).Bind(id,field,fallback);
        }
        var sprites = new MachineInteractionChecks.Sprites();
        catalog.Load(new ContentMod[] { new BaseGameContent(openingText: Bind, liquidSprites: sprites) });
        var mentorPages = MentorPageChecks.IssueBeforeLocaleImport(catalog, events);
        var defs = (ItemDefinitions)typeof(ItemRegistry).GetField("definitions",BindingFlags.Instance | BindingFlags.NonPublic).GetValue(items);
        var canonical = new JObject();
        var languages = new Dictionary<string,JObject>();
        var supplements = new Dictionary<string,JObject>();
        var catalogText = catalog.Texts.ForSource("ps");
        foreach (var file in localeExports)
        {
            var source = JObject.Parse(File.ReadAllText(file));
            string locale = (string)source["locale"] ?? Path.GetFileNameWithoutExtension(file);
            var table = (JObject)source["native"];
            languages.Add(locale, table);
            supplements.Add(locale, (JObject)source["po"]);
            catalog.Texts.SetLocale(locale);
            foreach (var group in table.Properties().GroupBy(entry => entry.Name.Split(':', 2)[0]))
            {
                var rows = group.Select(entry => KeyValuePair.Create(entry.Name.Substring(group.Key.Length + 1), (string)entry.Value));
                importer.ImportTable(locale, group.Key, rows);
                if (locale == "en")
                    foreach (var pair in rows)
                        canonical[group.Key + ":" + pair.Key] = "probablystolen::" + importer.CanonicalKey(group.Key, pair.Key);
            }
            importer.PublishFields(locale, (name,key,args) =>
            {
                if (table[name+":"+key] is not JValue token) return null;
                var value=(string)token;
                if (args.Length == 0) return value;
                return value.Contains(":plural:",StringComparison.Ordinal)
                    ? UnityEngine.Localization.SmartFormat.Smart.Format(catalog.Texts.Culture,value,args)
                    : string.Format(catalog.Texts.Culture,value,args);
            });
            GameDataFiles.ImportUiText(locale, catalog.Assets, catalogText);
        }
        if (!languages.ContainsKey("en")) throw new ArgumentException("The REV13 English reference table is required.");
        var failures = new List<string>();
        CatalogChecks.VerifyStartingChoices(catalog, failures);
        foreach (var (locale, table) in languages)
        {
            catalog.Texts.SetLocale(locale);
            foreach (var field in supplements[locale].Properties())
                if (!catalogText.TryGetExact(locale, field.Name, out var actual) || actual != (string)field.Value)
                    failures.Add($"{locale} {field.Name}: shipped supplement differs from the loaded text");
            CatalogChecks.Verify(catalog, locale, table, languages["en"], supplements[locale], native, failures);
            PanelInputChecks.VerifyCalendar(catalog, table, languages["en"], supplements[locale]);
        }
        if (failures.Count > 0)
        {
            foreach (string failure in failures) Console.Error.WriteLine(failure);
            return 1;
        }
        MentorPageChecks.Verify(catalog, languages, mentorPages);
        HypertechHoverChecks.Verify(catalog, languages);
        catalog.Texts.SetLocale("en");
        if (path == "--shop-only")
        {
            ShopInteractions.Verify(catalog,events,languages);
            return 0;
        }
        string output = Path.GetDirectoryName(Path.GetFullPath(path));
        ModuleTooltipChecks.Verify(catalog, languages, output);
        PanelInputChecks.VerifyEstimates(Path.Combine(output, "panel-inputs.json"));
        MachineInteractionChecks.Verify(catalog, events, defs.Definitions, sprites, output);
        var all = new JObject();
        int failed = 0;
        foreach (var def in defs.Definitions.OrderBy(d => d.Id.FullId,StringComparer.Ordinal))
        {
            var data = new JObject();
            all.Add(def.Id.FullId,data);
            try
            {
                using var item = catalog.ItemFactory.Create(def.Id);
                if (item.TryGet<ProbablyOverhaul.Unity.Visuals.IRenderAssets>(out var art))
                    foreach (var layer in art.Layers)
                        if (layer.SelectState?.Invoke(item) is ProbablyOverhaul.Runtime.IFixedUpdatable state &&
                            item.Components.Instances.Any(component => ReferenceEquals(component, state)))
                            throw new InvalidOperationException($"Visible layer {layer.Id} ticks a component already updated by the item's holder.");
                if (item.TryGet<ProbablyOverhaul.Machines.IMachinePowerDraw>(out _)) data["hasPowerDraw"] = true;
                data["name"] = item.DisplayName;
                data["description"] = item.Description;
                if (item.TryGet<ProbablyOverhaul.Shop.IMusicCassette>(out var tape)) data["musicTrack"] = tape.Track.FullId;
                if (item.TryGet<IItemHandlingSound>(out var handling))
                {
                    data["soundDragStart"] = handling.PickUp.FullId;
                    data["soundDragEnd"] = handling.PutDown.FullId;
                }
                if (item.TryGet<IItemInteractionSounds>(out var sound))
                {
                    data["soundContainerOpen"] = sound.Open?.FullId; data["soundContainerClose"] = sound.Close?.FullId;
                    data["soundUse"] = sound.Target?.FullId; data["soundActivate"] = sound.Activate?.FullId;
                    data["soundSelect"] = sound.Select?.FullId; data["soundToggle"] = sound.Toggle?.FullId;
                    data["soundExamineOpen"] = sound.Examine?.FullId;
                }
                foreach (ItemInfoView view in Enum.GetValues(typeof(ItemInfoView)))
                {
                    var rows = new Rows();
                    ItemInformation.Write(item,view,rows);
                    data[view.ToString()] = rows.Values;
                }
                if (handling is PlasticBottleSound && item.TryGet<ILiquidContainer>(out var liquid))
                {
                    var capacity = item.Get<ILiquidCapacity>().Microlitres;
                    var samples = new JObject();
                    foreach (int percent in new[] { 0,10,11,100 })
                    {
                        liquid.SetAmount(catalog.Chemicals.Get(ResourceId.Parse("ps::chemical/water")),capacity * percent / 100);
                        samples[percent.ToString()] = new JArray(handling.PickUp.FullId,handling.PutDown.FullId);
                    }
                    data["liquidHandling"] = samples;
                }
            }
            catch (Exception error)
            {
                data["error"] = error.GetBaseException().Message;
                failed++;
            }
        }
        var result = new JObject { ["items"] = all, ["keys"] = JObject.FromObject(bindings), ["native"] = native, ["canonical"] = canonical };
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
        File.WriteAllText(path,result.ToString());
        VisualAssetChecks.Export(catalog, defs.Definitions, Path.GetDirectoryName(Path.GetFullPath(path)));
        failed += HoverChecks.Verify(catalog, defs.Definitions, languages, supplements, Path.GetDirectoryName(Path.GetFullPath(path)));
        ShopInteractions.Verify(catalog,events,languages);
        Console.WriteLine($"{all.Count} definitions, {bindings.Count} bound keys, {failed} item inspection failures");
        return failed == 0 ? 0 : 1;
    }
}
