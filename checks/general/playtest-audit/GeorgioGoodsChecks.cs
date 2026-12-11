using ProbablyOverhaul.Dialogue;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;

internal static class GeorgioGoodsChecks
{
    internal static void Verify(ContentRegistration content, ItemRuntimeContext runtime, IReadOnlyDictionary<string,JObject> languages)
    {
        var setup = new NewGameSetup(content.NewGame,content.Perks,false);
        setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        using var run = GameRun.Create(setup.CreateRequest(), content);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        var rows = new ShopItemInfoRows();
        void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Georgio stock: " + message);
        }
        Require(HoverChecks.Unresolved.IsMatch(" <i>item_dehydrated_water_flavor</i>"), "raw native item key detection");
        foreach (var (visitor, stock, titleKey, flavorKey) in new[] {
            ("georgio1", "scrap_metal", "item_ancient_alien_relics_name", "item_ancient_alien_relics_flavor"),
            ("georgio1_1", "large_bottled_water", "item_dehydrated_water_name", null) })
        {
            var visit = new ShopVisit(new ResourceId("ps", "customer", visitor));
            shop.Get<ShopVisitQueue>().Enqueue(visit, next: true);
            Require(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == visit, visitor + " arrived");
            for (int line = 1; line <= 5; line++)
            {
                Require(!VisitTradeStock.Items(shop.CurrentVisit).Any() && shop.Get<DialogueSession>().IsActive, visitor + " before line " + line);
                shop.Get<DialogueSession>().Advance();
            }
            var offers = VisitTradeStock.Items(shop.CurrentVisit).ToArray();
            var id = StockItem.Item(stock);
            Require(offers.Length == 4 && offers.All(item => item.Definition.Id.Equals(id)), "four original items after dialogue");
            using var ordinary = content.ItemFactory.Create(id);
            using var restored = content.ItemFactory.Restore(content.ItemFactory.Save(offers[0]));
            offers[1].CustomName = "Inventory sample";
            using var renamed = content.ItemFactory.Restore(content.ItemFactory.Save(offers[1]));
            foreach (var (locale, table) in languages)
            {
                content.Texts.SetLocale(locale);
                string Native(string key) => (string)table[key] ?? (string)languages["en"][key];
                var visuals = HoverChecks.Visuals(content, Native);
                string title = Native("Item:" + titleKey) ?? throw new InvalidOperationException(titleKey);
                string flavor = flavorKey == null ? null : Native("Item:" + flavorKey) ?? throw new InvalidOperationException(flavorKey);
                foreach (var item in new[] { offers[0], restored, renamed })
                {
                    string expectedTitle = ReferenceEquals(item, renamed) ? "Inventory sample (" + title + ")" : title;
                    rows.Read(item, ItemInfoView.Details, force: true, includeItemText: true, visuals: visuals);
                    string rendered = rows.FormatText();
                    string context = locale + " " + visitor + ": " + rendered;
                    Require(rendered.Contains("<b><color=#C4C4B0>" + expectedTitle + "</color></b>", StringComparison.Ordinal) &&
                        !rows[0].Text.Contains(ordinary.DisplayName, StringComparison.Ordinal) && string.IsNullOrEmpty(item.Description) &&
                        !HoverChecks.Unresolved.IsMatch(rendered), context);
                    string[] flavors = rendered.Split('\n').Where(line => line.StartsWith("<i><color=#88948A>", StringComparison.Ordinal))
                        .Select(line => line.TrimEnd('\r')).ToArray();
                    Require(flavor == null ? flavors.Length == 0 : flavors.SequenceEqual(new[] { "<i><color=#88948A> " + flavor + "</color></i>" }), context);
                    if (!string.IsNullOrEmpty(ordinary.Description)) Require(!rendered.Contains(ordinary.Description, StringComparison.Ordinal), context);
                }
            }
            content.Texts.SetLocale("en");
            Require(shop.TryDismissCustomer(), "dismiss " + visitor);
        }
        Console.WriteLine($"Georgio offers: both visits, item restore and player renaming matched the native tooltip text in {languages.Count} locales.");
    }
}
