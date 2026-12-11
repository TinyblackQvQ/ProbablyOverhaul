using ProbablyOverhaul.NewGame;
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

internal sealed partial class InputScenarios
{
    private sealed class ExternalEndingWindow : IWindow
    {
        internal WindowHost Owner { get; private set; }
        public void Mount(WindowHost host) => Owner = host;
        public void Unmount() => Owner = null;
    }

    private IEnumerator SummaryViews()
    {
        var shop = Scene.Session;
        if (Environment.GetCommandLineArgs().Contains("-po-replacement-summary"))
        {
            var replacement = new ExternalEndingWindow();
            var windows = Scene.Windows;
            windows.Register(ShopWindows.RunSummary, () => replacement);
            shop.Get<RunOutcome>().FinishRun(Id("ending/rent"));
            Check(windows.TryGetOpen(ShopWindows.RunSummary, out var current) && current == replacement &&
                replacement.Owner == windows && !GameObject.Find("PO Ending"),
                "a registered independent window receives the shop's real ending");
            Check(windows.Close(replacement) && replacement.Owner == null, "the host unmounts the independent ending window");
            Scene.LeaveShop();
            yield break;
        }
        var stats = shop.Get<IShopRunStatistics>();
        shop.Get<RunOutcome>().FinishRun(Id("ending/rent"));
        var intro = GameObject.Find("PO Ending");
        Check(intro != null,"registered ending opens the game's reason card");
        stats.RecordSale(shop.Day,"Sample","Customer",4273,0);
        stats.Record(BusinessStatEvent.StockPurchase,shop.Day,230);
        stats.Record(BusinessStatEvent.Power,shop.Day,110);
        stats.RecordFind(shop.Day,"Summary sample",411);
        stats.RecordDay(1,1000,500,false);
        stats.RecordDay(2,2400,200,false);
        stats.RecordDay(3,1800,330,false);
        yield return SummaryCapture.Screen("po-intro",(RectTransform)intro.transform.GetChild(0));
        var button = intro.GetComponentsInChildren<Button>().Single(b => b.gameObject.activeInHierarchy);
        button.onClick.Invoke();
        var summary = GameObject.Find("PO RunSummary");
        yield return SummaryCapture.Pages("po",summary);
        var exit = summary.GetComponentsInChildren<Button>().Last();
        exit.onClick.Invoke();
        yield return null;
        Check(!summary || !summary.activeInHierarchy,"the main menu action removes the summary and its input surface");
    }

    private IEnumerator BuyoutSave(InstalledRunMenu menu, RunSaveLibrary saves, Guid slot, Guid before)
    {
        var shop = Scene.Session;
        var landlord = Id("customer/landlord");
        var deed = Id("item/deed");
        var queue = shop.Get<ShopVisitQueue>();
        var dialogue = shop.Get<DialogueSession>();
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        while (queue.TryCallNext() && !shop.CurrentVisit.Customer.Equals(landlord))
        {
            while (dialogue.Advance()) { }
            if (!shop.TryDismissCustomer()) break;
        }
        Check(shop.CurrentVisit?.Customer.Equals(landlord) == true, "the rent-day queue admits the real landlord");
        var wallet = shop.Player.Get<IPlayerWallet>();
        long balance = wallet.Balance - shop.Get<ShopTenancy>().PropertyPrice;
        var buy = dialogue.Current.Choices.Select((choice, index) => (choice, index)).Single(entry => entry.choice.Next == "buy");
        Check(dialogue.Choose(buy.index), "choose to buy the store in the landlord's dialogue");
        while (dialogue.Advance()) { }
        Check(shop.CanResumeAfterPurchase() && wallet.Balance == balance && shop.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Equals(deed)),
            "cash buyout deducts the quoted price, issues the deed and reaches its ending");

        var intro = GameObject.Find("PO Ending");
        Check(intro != null, "the real buyout opens the ending reason card");
        intro.GetComponentsInChildren<Button>().Single(button => button.gameObject.activeInHierarchy).onClick.Invoke();
        var summary = GameObject.Find("PO RunSummary");
        summary.GetComponentsInChildren<Button>().Last().onClick.Invoke();
        while (!(FindObjectOfType<UnitySceneApplication>()?.Host?.Active is MainMenuScene)) yield return null;

        var latest = saves.ListSlots().Single(saved => saved.Id == slot).Latest.Id;
        Check(latest != before, "returning to the menu from the buyout summary writes a new save revision");
        Scene = null;
        typeof(InstalledRunMenu).GetMethod("Begin", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(menu, new object[] { null, slot, latest });
        while (Scene == null || !Scene.WindowRoot) yield return null;
        var restored = Scene.Session;
        Check(restored.CanResumeAfterPurchase() && restored.Player.Get<IPlayerWallet>().Balance == balance &&
            restored.FrontCounter.Placed.Any(p => p.Item.Definition.Id.Equals(deed)),
            "the installed load path restores the paid balance, ownership, deed and resumable ending");
    }
}
