using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

// Runs in the isolated REV13 game with the PO runtime disabled. The only suppressed operation is the initial slot write.
public sealed class Rev13ViewMod : IMod
{
    private Harmony guard;
    public void Init(ModManifest manifest) { }
    public void OnEnable()
    {
        if (!Environment.GetCommandLineArgs().Contains("-po-rev13-views")) return;
        guard = new Harmony("tinyblack.qa.rev13views");
        guard.Patch(AccessTools.Method(typeof(PlayerStore),nameof(PlayerStore.InitialSave)),
            prefix:new HarmonyMethod(typeof(Rev13ViewMod),nameof(SkipInitialSave)));
        var root = new GameObject("REV13 screen capture");
        UnityEngine.Object.DontDestroyOnLoad(root);
        root.AddComponent<Rev13Views>();
    }
    private static bool SkipInitialSave() => false;
    public void OnDisable() => guard?.UnpatchAll(guard.Id);
}

public sealed class Rev13Views : MonoBehaviour
{
    private IEnumerator Start()
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(Capture());
        float start = Time.realtimeSinceStartup;
        while (stack.Count != 0)
        {
            object step;
            try
            {
                if (Time.realtimeSinceStartup - start > 90) throw new TimeoutException("waiting for native view");
                var task = stack.Peek();
                if (!task.MoveNext()) { stack.Pop(); continue; }
                step = task.Current;
                if (step is IEnumerator nested) { stack.Push(nested); continue; }
            }
            catch (Exception e) { Debug.LogError("[REV13.Views] FAILED " + e); Application.Quit(2); yield break; }
            yield return step;
        }
        Debug.Log("[REV13.Views] COMPLETE");
        Application.Quit();
    }

    private static IEnumerator Capture()
    {
        while (!MainMenuUIController.Instance || !NewGameData.Instance) yield return null;
        NewGameData.Instance.startType = NewGameData.StartType.APPRENTICE;
        NewGameData.Instance.startScenarioId = "apprentice";
        NewGameData.Instance.skipIntro = true;
        NewGameData.Instance.saveSlot = -1;
        NewGameData.Instance.saveFile = null;
        MainMenuUIController.Instance.StartNewGameClick();
        while (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "InventoryScene" ||
               EmporiumEntry.Instance?.backInvWindow == null || !MapUIManager.Instance)
            yield return null;
        yield return new WaitForSeconds(1.5f);
        if (Environment.GetCommandLineArgs().Contains("-po-summary-views"))
        {
            var native = PlayerStore.Instance;
            native.ExecuteGameOver("rent");
            var stats = RunStats.Current;
            stats.totalSales = stats.bestDaySales = stats.biggestSaleValue = 4273;
            stats.bestDay = stats.biggestSaleDay = 1;
            stats.biggestSaleItem = "Sample";
            stats.biggestSaleClient = "Customer";
            stats.stockSpent = 230;
            stats.powerSpent = 110;
            stats.bestFindItem = "Summary sample";
            stats.bestFindDay = 1;
            stats.scavengedValue = stats.bestFindValue = 411;
            stats.seriesStartDay = 1;
            stats.netWorthByDay = new List<int> { 1000,2400,1800 };
            stats.creditsByDay = new List<int> { 500,200,330 };
            var intro = GameOverUIManager.Instance;
            yield return SummaryCapture.Screen("native-intro",(RectTransform)intro.uiPanel.transform);
            intro.OnMenuButtonClick();
            yield return SummaryCapture.Pages("native",GameObject.Find("RunSummary"));
            RunSummaryUI.Close();
            yield break;
        }
        foreach (int rank in new[] {0,3})
        {
            PlayerStore.Instance.appraiserLevel = rank;
            var certificate = DirectoryMaster.Item("cert" + (rank+1),isOwned:true);
            try { certificate.onActivateSlotItemFunc(certificate,null,null); }
            finally { certificate.Destroy(); }
            yield return null;
            var form = CustomUIManager.Instance.GetWindow("appraisal_items");
            if (form == null || !form.IsVisible) throw new InvalidOperationException("REV13 certificate did not show its window");
            yield return ViewCapture.Save("rev13-appraisal-"+rank,()=>ViewCapture.Form(form.Rect));
            form.Close();
        }
        var exchange = ExchangeUIManager.Instance;
        var specials = PlayerStore.Instance.exchangeManager.activePromotionalBarterIds;
        specials.Clear();
        specials.AddRange(new[] {"sec_crate_barter", "eng_crate_barter", "bm_rep_barter"});
        var sheetItem = DirectoryMaster.Item("exchange_directive",isOwned:true);
        try
        {
            exchange.OpenPanel(sheetItem);
            Canvas.ForceUpdateCanvases();
            yield return ViewCapture.Save("rev13-exchange",() => new JObject {
                ["window"] = ViewCapture.Node((RectTransform)exchange.panel.transform),
                ["images"] = new JArray(exchange.panel.GetComponentsInChildren<Image>().Select(i => ViewCapture.Node(i.rectTransform))),
                ["texts"] = new JArray(exchange.panel.GetComponentsInChildren<TMP_Text>().Select(i => ViewCapture.Node(i.rectTransform)))
            });
        }
        finally { exchange.ClosePanel(); sheetItem.Destroy(); }
        PlayerStore.Instance.playerCash = 100000;
        StoreStation.Instance.dayCounter = 2;
        var location = AfterhourLocation.Get("dr_jackson");
        if (!location.IsAvailable()) throw new InvalidOperationException("The fixture's active event closed Jackson");
        MapUIManager.Instance.Travel(location);
        while (MapUIManager.Instance.Current != location || !location.PanelObject.activeInHierarchy) yield return null;
        yield return new WaitForSeconds(.8f);
        var shop = EmporiumEntry.Instance;
        var button = location.PanelObject.GetComponentInChildren<Button>();
        var cash = StoreUIManager.Instance.storeCreditDisplay.creditDisplayText;
        var sheet = location.StageObject.transform.Find("DrJacksonTablet").GetComponent<BoxCollider2D>();
        var camera = StoreUIManager.Instance.mainCamera.GetComponent<Camera>();
        JArray Inventory(GameGridInventory grid) => new JArray(grid.childItems.Cast<GameItemElement>().Select(item =>
            new JObject { ["id"] = item.identifier, ["cell"] = new JArray(item.modifiedShape.minX,item.modifiedShape.minY),
                ["view"] = ViewCapture.Node(item.rectTransform) }));
        JObject Data()
        {
            Vector2 low = camera.WorldToScreenPoint(sheet.bounds.min), high = camera.WorldToScreenPoint(sheet.bounds.max);
            return new JObject {
                ["groundWindow"] = ViewCapture.Node(shop.afterhourWindow.rectTransform), ["ground"] = ViewCapture.Node(shop.afterhourInventory.handler.rectTransform),
                ["leftPocket"] = ViewCapture.Node(shop.afterhourPocketSlotInvLeft.rectTransform), ["backpack"] = ViewCapture.Node(shop.afterhourPocketSlotInvBackpack.rectTransform),
                ["rightPocket"] = ViewCapture.Node(shop.afterhourPocketSlotInvRight.rectTransform),
                ["frontWindow"] = ViewCapture.Node(shop.frontInvWindow.rectTransform), ["backWindow"] = ViewCapture.Node(shop.backInvWindow.rectTransform),
                ["frontGrid"] = ViewCapture.Node(shop.frontInvinvElement.handler.rectTransform), ["backGrid"] = ViewCapture.Node(shop.backInvinvElement.handler.rectTransform),
                ["stock"] = Inventory(shop.frontInvinvElement), ["owned"] = Inventory(shop.backInvinvElement),
                ["return"] = ViewCapture.Node((RectTransform)button.transform), ["cash"] = ViewCapture.Node(cash.rectTransform),
                ["tablet"] = new JObject { ["rect"] = new JArray(low.x,low.y,high.x,high.y) }
            };
        }
        yield return ViewCapture.Save("rev13-jackson",Data);
    }
}
