using System.Collections;
using System.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

internal sealed partial class InputScenarios
{
    private void CheckFoodTooltip(string id)
    {
        var native = DirectoryMaster.Item(id, isOwned: true);
        try
        {
            var builder = new RichTextBuilder();
            FoodItemHelper.CreateFoodItemTooltip(builder, native);
            string nativeLine = builder.Build().nakedText.Trim();
            using var item = Item(id);
            var rows = new ProbablyOverhaul.Unity.ShopItemInfoRows();
            rows.Read(item, ItemInfoView.Details, true, true, Scene.ViewResources);
            string[] lines = rows.FormatText().Split('\n');
            if (nativeLine.Length == 0)
                Check(!lines.Any(line => line.StartsWith("<color=#42a2aa> ")), id + " has no native food row");
            else
                Check(lines.Count(line => line.TrimEnd('\r') == "<color=#42a2aa> " + nativeLine + "</color>") == 1,
                    id + " final food row matches REV13: " + nativeLine);
        }
        finally { native.Destroy(); }
    }

    private IEnumerator CounterPresentation()
    {
        foreach (string id in new[] { "morsel", "processed_cheese", "processed_meat", "fish_scrap", "cup_noodle", "water_test_strip" }) CheckFoodTooltip(id);
        var shop = Scene.Session;
        var notifier = Object.FindObjectOfType<ReputationUIManager>(true);
        var originalParent = notifier.reputationNotifier.transform.parent;
        shop.Announce("QA notification");
        yield return new WaitForEndOfFrame();
        var notice = (RectTransform)notifier.reputationNotifier.transform;
        Check(notice.gameObject.activeInHierarchy && notice.parent == originalParent &&
              notice.anchorMax == new Vector2(.5f, 1f) && notice.anchoredPosition == new Vector2(0,-70) &&
              notifier.reputationNotifierTMP.text == "QA notification" &&
              !notifier.reputationNotifierImage.raycastTarget, "feedback uses the installed top-centre bubble");

        var front = Scene.ViewRoot.transform.Find("Front counter");
        var back = Scene.ViewRoot.transform.Find("Back counter");
        void Verify(Transform surface, ShopGrid grid)
        {
            var expected = grid.Placed.Select(p => "Item " + p.Item.Definition.Id.Id).OrderBy(name => name);
            var drawn = surface.GetComponentsInChildren<Image>(true)
                .Where(i => i.transform.parent == surface && i.gameObject.activeSelf && i.name.StartsWith("Item "))
                .Select(i => i.name).OrderBy(name => name);
            Check(drawn.SequenceEqual(expected), surface.name + " icons match every placed item without pointer input");
        }
        var evidence = Item("water_test_strip");
        Check(shop.FrontCounter.PlaceInFirstSpace(evidence), "place evidence on the front counter");
        yield return new WaitForEndOfFrame();
        Verify(front, shop.FrontCounter);
        var strip = (RectTransform)front.Find("Item water_test_strip");
        var cursor = pointer.Screen(strip, strip.rect.center);
        yield return pointer.Move(cursor);
        yield return new WaitForEndOfFrame();
        var tooltip = GameObject.Find("Hovered item information").GetComponent<RectTransform>();
        var tooltipLayer = (RectTransform)tooltip.parent;
        var original = Object.FindObjectOfType<ItemTooltipHandler>(true);
        var min = pointer.Screen(tooltip, tooltip.rect.min);
        var max = pointer.Screen(tooltip, tooltip.rect.max);
        float gap = original.tooltipTranslation.x * tooltip.GetComponentInParent<Canvas>().rootCanvas.scaleFactor;
        bool fitsRight = cursor.x + gap + max.x - min.x <= pointer.Screen(tooltipLayer, tooltipLayer.rect.max).x;
        Check(Mathf.Abs((fitsRight ? min.x - cursor.x : cursor.x - max.x) - gap) < 1,
            "the hovered counter item uses the installed tooltip handler's spacing");
        var slip = shop.Get<ShopDocuments>().IssueDocument(IssuedDocuments.GeneralSlip, "Appraisal result", "Result");
        evidence.Destroy();
        var reward = Item("water_test_strip");
        shop.RestoreItem(reward);
        yield return new WaitForEndOfFrame();
        Verify(front, shop.FrontCounter);
        Verify(back, shop.Counter);
        slip.Destroy();
        reward.Destroy();
        yield return new WaitForEndOfFrame();
        Verify(front, shop.FrontCounter);
        Verify(back, shop.Counter);
    }
}
