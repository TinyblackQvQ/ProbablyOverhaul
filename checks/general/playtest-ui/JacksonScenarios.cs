using ProbablyOverhaul.Players;
using System.Collections;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

internal sealed partial class InputScenarios
{
    private IEnumerator CaptureJackson(ShopSession shop)
    {
        var area = Scene.TravelLayer.Find("Merchant counters");
        JObject Part(string name) => ViewCapture.Node((RectTransform)area.Find(name));
        JArray Inventory(ShopGrid grid,string name)
        {
            var surface = area.Find(name);
            var icons = surface.GetComponentsInChildren<Image>().Where(i => i.transform.parent == surface && i.name.StartsWith("Item ")).ToArray();
            var placed = grid.Placed.ToArray();
            Check(icons.Length == placed.Length,"Jackson draws every item in " + name);
            return new JArray(placed.Select((p,i) => new JObject { ["id"] = p.Item.Definition.Id.Id,
                ["cell"] = new JArray(p.OriginIndex % grid.Width,p.OriginIndex / grid.Width), ["view"] = ViewCapture.Node(icons[i].rectTransform) }));
        }
        var inventory = Scene.TravelLayer.Find("Outing inventory");
        var sections = inventory.GetComponentsInChildren<OutingGridInput>();
        RectTransform Section(OutingPocket kind) => (RectTransform)sections.Single(section => section.Pocket == kind).transform;
        var frame = Section(OutingPocket.Ground);
        while (frame.parent != inventory) frame = (RectTransform)frame.parent;
        return ViewCapture.Save("po-jackson",() => new JObject
        {
            ["frontGrid"] = Part("FrontCounter/Grid surface"), ["backGrid"] = Part("Counter/Grid surface"),
            ["groundWindow"] = ViewCapture.Node(frame), ["ground"] = ViewCapture.Node(Section(OutingPocket.Ground)),
            ["leftPocket"] = ViewCapture.Node(Section(OutingPocket.LeftHand)), ["backpack"] = ViewCapture.Node(Section(OutingPocket.Backpack)),
            ["rightPocket"] = ViewCapture.Node(Section(OutingPocket.RightHand)),
            ["stock"] = Inventory(shop.FrontCounter,"FrontCounter"), ["owned"] = Inventory(shop.Counter,"Counter"),
            ["return"] = Part("Merchant controls/ReturnButton"), ["cash"] = Part("Merchant controls/Merchant balance"),
            ["tablet"] = Part("Trade tablet")
        });
    }

    private IEnumerator JacksonReturn(ShopSession shop,RectTransform area,IGameItem bought)
    {
        bool checkedReturn = false;
        void OnReturn()
        {
            if (shop.Get<ShopTravel>().IsOutside) return;
            var counter = shop.HomeGrid(ShopArea.Counter);
            Check(counter.TryGetPlacement(bought, out var placed), "return button restores the purchased instance on the home counter");
            var shape = bought.Shape;
            var cell = Scene.ViewResources.CellSize;
            var position = new Vector2(placed.OriginIndex % counter.Width + shape.Grid.GetWidth(shape.Rotation) * .5f,
                -placed.OriginIndex / counter.Width - shape.Grid.GetHeight(shape.Rotation) * .5f) * cell;
            var sprite = Scene.ViewResources.SpriteFor(bought);
            var surface = Scene.ViewRoot.transform.Find("Back counter");
            Check(sprite && surface.GetComponentsInChildren<Image>().Any(image => image.transform.parent == surface &&
                image.name == "Item " + bought.Definition.Id.Id && image.sprite == sprite && image.rectTransform.anchoredPosition == position),
                "home counter draws the purchased sprite at its assigned cell on the first frame back");
            checkedReturn = true;
        }
        shop.Get<ShopTravel>().DestinationChanged += OnReturn;
        try
        {
            yield return pointer.Click(area.Find("Merchant controls/ReturnButton").GetComponent<Button>());
            float deadline = Time.realtimeSinceStartup + 3;
            while (!checkedReturn && Time.realtimeSinceStartup < deadline) yield return null;
            Check(checkedReturn, "the authored return button completed the trip");
            yield return new WaitForSeconds(.6f);
            yield return Screenshot("jackson-return");
        }
        finally { shop.Get<ShopTravel>().DestinationChanged -= OnReturn; }
    }

    private Rect VerifyJacksonControls(ShopSession shop, RectTransform area)
    {
        var map = UnityEngine.Resources.FindObjectsOfTypeAll<MapUIManager>().Single(m => m.gameObject.scene == Scene.ViewRoot.gameObject.scene);
        var stage = map.upgradeStoreScene;
        Check(stage.activeInHierarchy && stage.GetComponentInChildren<SpriteRenderer>().isVisible, "native Jackson scenery renders through the game camera");
        var camera = stage.scene.GetRootGameObjects().Select(o => o.GetComponent<Camera>()).Single(c => c && c.isActiveAndEnabled && c.CompareTag("MainCamera"));
        var paper = (RectTransform)area.Find("Trade tablet");
        Vector2 expectedMin = camera.WorldToScreenPoint(stage.transform.TransformPoint(new Vector3(-3.05f, .85f)));
        Vector2 expectedMax = camera.WorldToScreenPoint(stage.transform.TransformPoint(new Vector3(-2.15f, 1.85f)));
        var actualMin = pointer.Screen(paper, paper.rect.min);
        var actualMax = pointer.Screen(paper, paper.rect.max);
        Check(Vector2.Distance(actualMin, expectedMin) < 2 && Vector2.Distance(actualMax, expectedMax) < 2,
            $"Jackson tablet on {Screen.width}×{Screen.height}: screen bounds {actualMin}–{actualMax}, world projection {expectedMin}–{expectedMax}");

        var controls = area.Find("Merchant controls") as RectTransform;
        var nativeLeave = map.UIUpgradeMerchantPanel.GetComponentInChildren<Button>(true);
        var leave = controls.Find("ReturnButton") as RectTransform;
        Check(leave.rect.size == ((RectTransform)nativeLeave.transform).rect.size &&
            leave.anchoredPosition == ((RectTransform)nativeLeave.transform).anchoredPosition &&
            leave.GetComponent<Image>().sprite == nativeLeave.image.sprite, "return button has REV13 plate, size and position");
        var cash = controls.Find("Merchant balance").GetComponent<TMP_Text>();
        Check(cash.rectTransform.anchoredPosition == new Vector2(-525.9f, 215.9f) && ((Color32)cash.color).Equals(new Color32(204,119,85,255)) &&
            cash.text == shop.Player.Get<IPlayerWallet>().Balance + GeneralHelper.CreditIcon(), "Jackson's wall display shows the current cash and native credit symbol");
        var equipment = Scene.TravelLayer.Find("Outing inventory").GetComponentsInChildren<OutingGridInput>();
        Check(equipment.Any(section => section.Pocket == OutingPocket.Ground && section.Width == 12 && section.Height == 9) &&
            equipment.Any(section => section.Pocket == OutingPocket.LeftHand) && equipment.Any(section => section.Pocket == OutingPocket.Backpack) &&
            equipment.Any(section => section.Pocket == OutingPocket.RightHand), "arrival displays the independent ground grid, two pockets and selected backpack");
        var stock = area.Find("FrontCounter");
        var counter = area.Find("Counter");
        Check(Mathf.Approximately(stock.Find("Grid surface").GetComponent<Image>().color.a,.01f) &&
            Mathf.Approximately(counter.Find("Grid surface").GetComponent<Image>().color.a,.15f) &&
            stock.Find("Outside border") && !counter.Find("Outside border"), "shelves use REV13 opacity and the player's counter has no border");
        return Rect.MinMaxRect(expectedMin.x, expectedMin.y, expectedMax.x, expectedMax.y);
    }

    private IEnumerator ResizeJackson(ShopSession shop, RectTransform area, Button tablet)
    {
        var original = new Vector2Int(Screen.width, Screen.height);
        foreach (var target in new[] { new Vector2Int(1024, 768), new Vector2Int(1280, 640), original })
        {
            Screen.SetResolution(target.x, target.y, false);
            float deadline = Time.realtimeSinceStartup + 5;
            while ((Screen.width != target.x || Screen.height != target.y) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Check(Screen.width == target.x && Screen.height == target.y, $"switch the game window to {target.x}×{target.y}");
            Scene.Windows.Close(ShopWindows.Trade);
            yield return new WaitForEndOfFrame();
            var projected = VerifyJacksonControls(shop, area);
            var point = Vector2.Lerp(projected.min, projected.max, .85f);
            pointer.RequireHit(tablet, point);
            yield return pointer.ClickAt(point);
            Check(Scene.Windows.IsOpen(ShopWindows.Trade), "the wall sheet receives a mouse click near the projected edge after resizing");
            yield return Screenshot($"jackson-{target.x}x{target.y}");
        }
    }
}
