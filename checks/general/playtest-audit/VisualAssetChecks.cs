using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;

internal static class VisualAssetChecks
{
    // Sweep every index in the REV13 portrait pools (largest pool has 14 entries).
    private sealed class PortraitRandom : Random
    {
        internal int Gender, Index;
        public override int Next(int maxValue) => maxValue == 2 ? Gender : maxValue > 0 ? Index % maxValue : 0;
        public override int Next(int minValue, int maxValue) =>
            minValue == maxValue ? minValue : minValue + Index % (maxValue - minValue);
    }

    internal static void Export(ContentRegistration catalog, IEnumerable<ItemDefinition> definitions, string output)
    {
        var items = new JObject();
        var document = ResourceId.Parse("ps::category/document");
        foreach (var def in definitions.Where(d => d.Id.Source == ResourceId.VanillaSource))
        {
            using var item = catalog.ItemFactory.Create(def.Id);
            var grid = item.Shape.Grid;
            var rows = new JArray();
            for (int y = 0; y < grid.Height; y++)
                rows.Add(new string(Enumerable.Range(0, grid.Width).Select(x => grid.Contains(x, y) ? '1' : '0').ToArray()));
            bool paper = item.Categories.Contains(document) || item.TryGet<ReadableDocument>(out _);
            var data = new JObject { ["cells"] = rows, ["dynamic"] = item.Shape is IDynamicItemShape, ["document"] = paper };
            if (paper)
            {
                var view = ItemWindows.Build(item);
                data["view"] = view switch {
                    ItemServiceWindow service => service.Id.FullId,
                    ItemHostedWindow hosted => hosted.Window.GetType().Name,
                    ItemDocumentWindow reader => reader.PageSet.Id,
                    _ => view?.GetType().Name
                };
                if (view is ItemHostedWindow hostedView) data["readOnly"] = hostedView.ReadOnly;
            }
            items.Add(def.Id.Id, data);
        }
        var setup = new NewGameSetup(catalog.NewGame,catalog.Perks,false);
        setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var run = GameRun.Create(setup.CreateRequest(),catalog);
        var customers = new JObject();
        var random = typeof(ShopVisit).Assembly.GetType("ProbablyOverhaul.Gameplay.GameplayRandom",true)
            .GetField("random", BindingFlags.NonPublic | BindingFlags.Static);
        var previous = random.GetValue(null);
        var choices = new PortraitRandom();
        random.SetValue(null,choices);
        try
        {
            foreach (var def in catalog.Shop.Customers.Where(d => d.Id.Source == ResourceId.VanillaSource))
            {
                var faces = new SortedSet<string>(StringComparer.Ordinal);
                for (choices.Gender = 0; choices.Gender < 2; choices.Gender++)
                for (choices.Index = 0; choices.Index < 14; choices.Index++)
                {
                    using var visit = new ShopVisit(def.Id);
                    if (def.Id.Id == "eleanor9")
                        run.Shop.Player.Get<StoryFlags>().Set("eleanor.driveChoice", choices.Gender + 1);
                    visit.Prepare(run.Shop,def);
                    if (!visit.TryGet<ICustomerPortrait>(out var portrait)) continue;
                    var id = portrait.Art.Id;
                    faces.Add(NativeShopSprites.TryPortrait(id, out var mapped) ? mapped :
                        id.Id.StartsWith("portraits/",StringComparison.Ordinal) ? id.Id.Substring("portraits/".Length) : id.FullId);
                }
                customers.Add(def.Id.Id, JArray.FromObject(faces));
            }
        }
        finally { random.SetValue(null,previous); }
        File.WriteAllText(Path.Combine(output,"po-visual-assets.json"),
            new JObject { ["items"] = items, ["customers"] = customers }.ToString());
    }
}
