using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Unity;

internal static class MentorPageChecks
{
    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException("Mentor pages: " + reason);
    }

    internal static Dictionary<string, JObject> IssueBeforeLocaleImport(ContentRegistration content, EventBus events)
    {
        var setup = new NewGameSetup(content.NewGame, content.Perks, false);
        setup.TrySelectScenario(ResourceId.Parse("ps::scenario/apprentice"));
        setup.SelectDifficulty(ResourceId.Parse("ps::difficulty/normal"));
        Require(setup.TrySetSkipIntro(true) && setup.TryTogglePerk(ResourceId.Parse("ps::perk/sentinel")), "new game choices");
        using var run = GameRun.Create(setup.CreateRequest(), content);
        var shop = run.Shop;
        var result = new Dictionary<string, JObject>();
        void Keep(IGameItem item)
        {
            var data = content.ItemFactory.Save(item);
            var note = data["components"]?[item.Get<HandwrittenNote>().StateKey];
            var template = (string)note?["template"];
            Require(template != null && item.CustomName == null && item.CustomDescription == null, "identity-only save before text import");
            result.Add(ResourceId.Parse(template).Id, data);
        }
        var handbook = shop.GetGrid(ShopArea.Dossier).Placed.Single(p => p.Item.Definition.Id.Id == "tutorial_book").Item;
        foreach (var page in handbook.Get<IItemContents>().ContainedItems) Keep(page);
        Require(result.Count == 15, "complete starting handbook");
        Keep(run.Player.Inventory.Placed.Single(p => p.Item.Definition.Id.Equals(ShopStoryContent.Paper)).Item);
        Require(result.ContainsKey("scd"), "Sentinel perk issued its own page");

        var runtime = new ItemRuntimeContext(events);
        run.Mount(runtime); shop.Mount(runtime);
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(ResourceId.Parse("ps::customer/mentor_event_tip")), next: true);
        Require(shop.Get<ShopVisitQueue>().TryCallNext(), "mentor event tutorial begins");
        for (int i = 0; i < 7; i++) Require(shop.Get<DialogueSession>().Advance(), "mentor event tutorial line");
        var eventPage = shop.FrontCounter.Placed.Single(p => p.Item.Definition.Id.Equals(ShopStoryContent.Paper)).Item;
        var printedEvent = eventPage.Get<HandwrittenNote>();
        Require(JToken.DeepEquals(printedEvent.SaveData(), result["events"]["components"][printedEvent.StateKey]) &&
            shop.GetMarket().Entries.Any(entry => entry.Definition.Id.Id == "miningExpeditionReturn" &&
                entry.Start == shop.Day + 1 && entry.Announced), "event note issued and next day's mining return announced");
        eventPage.Destroy();
        ShopStoryContent.GiveMentorPage(shop, "shotgun");
        var shotgun = shop.FrontCounter.Placed.Last(p => p.Item.Definition.Id.Equals(ShopStoryContent.Paper)).Item;
        Keep(shotgun);
        shop.Get<ShopVisitQueue>().Enqueue(new ShopVisit(ResourceId.Parse("ps::customer/appraisalBoardIntro")), next: true);
        shop.Player.Get<IPlayerWallet>().SetBalance(1000);
        Require(shop.Get<ShopVisitQueue>().TryCallNext(), "board member arrives");
        for (int i = 0; i < 7; i++) shop.Get<DialogueSession>().Advance();
        Require(shop.Get<DialogueSession>().Choose(2) && shop.Get<DialogueSession>().Advance() && shop.Get<DialogueSession>().Advance(), "join appraisal guild");
        var appraisal = shop.FrontCounter.Placed.Single(p => p.Item.Definition.Id.Equals(ShopStoryContent.Paper) && p.Item != shotgun).Item;
        Keep(appraisal);
        return result;
    }

    internal static void Verify(ContentRegistration content, IReadOnlyDictionary<string, JObject> languages, Dictionary<string, JObject> saved)
    {
        const string prefix = "UI:intel_mentor_note_";
        var nativeTopics = languages["en"].Properties().Select(p => p.Name)
            .Where(key => key.StartsWith(prefix, StringComparison.Ordinal) && key.EndsWith("_title", StringComparison.Ordinal))
            .Select(key => key.Substring(prefix.Length, key.Length - prefix.Length - "_title".Length)).ToHashSet();
        Require(nativeTopics.SetEquals(saved.Keys), "each native note title corresponds to an issued page");
        var rows = new ShopItemInfoRows();
        foreach (var (topic, snapshot) in saved)
        {
            using var page = content.ItemFactory.Restore(snapshot);
            var document = (ItemDocumentWindow)ItemDocumentWindow.FromItem(page);
            foreach (var (locale, table) in languages)
            {
                content.Texts.SetLocale(locale);
                string Native(string key) => (string)table[key] ?? (string)languages["en"][key] ?? throw new InvalidOperationException(key);
                string title = Native(prefix + topic + "_title");
                string body = Native(prefix + topic + "_body");
                if (topic == "contraband") body = string.Format(content.Texts.Culture, body, 35, 70, 100, 150);
                string signature = Native(topic == "appraisal" ? prefix + "appraisal_signature" : "UI:intel_mentor_signature");
                var text = document.ReadText(page);
                Require(document.ReadTitle(page) == title && text.Body == body && text.Signature == signature &&
                    !HoverChecks.Unresolved.IsMatch(text.Body), locale + "/" + topic + " document text");
                rows.Read(page, ItemInfoView.Details, true, true, HoverChecks.Visuals(content, Native));
                string rendered = rows.FormatText();
                Require(rows[0].Text == "<b><color=#C4C4B0>" + title + "</color></b>" && !rendered.Contains(body, StringComparison.Ordinal) &&
                    !HoverChecks.Unresolved.IsMatch(rendered), locale + "/" + topic + " hover: " + rendered);
            }
        }
        content.Texts.SetLocale("en");
        Console.WriteLine($"Mentor pages: all {saved.Count} REV13 topics issued before import, restored, opened and hovered in {languages.Count} locales.");
    }
}
