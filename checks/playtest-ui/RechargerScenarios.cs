using System.Collections;
using System.Linq;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

internal sealed partial class InputScenarios
{
    private IEnumerator RechargerPanel()
    {
        var charger = Item("recharger");
        var shop = Scene.Session;
        Check(shop.Counter.PlaceInFirstSpace(charger), "place the recharger");
        var target = new ShopWindowTarget(ShopArea.Counter, charger);
        var viewport = Scene.WindowRoot;
        var local = new Vector2(viewport.rect.xMin + 32, viewport.rect.yMax - 28);
        var point = pointer.Screen(viewport, local);
        Scene.DoubleClickItem(target, null, point);
        yield return null;
        var cells = Scene.WindowRoot.GetComponentsInChildren<ShopInnerSlot>()
            .Where(cell => cell.Target.Item == charger && cell.Index >= 0).OrderBy(cell => cell.Index).ToArray();
        Check(cells.Length == 8, "double click opens the eight recharger cells");
        var root = cells[0].GetComponentsInParent<RectTransform>().First(rect => rect.name == "Shop window");
        var panel = cells[0].GetComponentsInParent<RectTransform>().First(rect => rect.name == "Panel");
        var expected = new Vector2(32, -28) + ItemMouseDoubleClickHandler.current.openWindowTranslation;
        Check(Vector2.Distance(expected, root.anchoredPosition) < .1f, "first machine opening uses the installed scene's pointer offset");

        var native = DirectoryMaster.Item("recharger", isOwned: true);
        try
        {
            var window = native.contentWindow;
            window.SetTitle(native.GetDisplayName(preferCustomName: true));
            var row = (MachineryPanelRow)window.childElement;
            var original = row.Panels.Single();
            var intake = (MachineryIntake)original.content;
            var inventory = (GameGridInventory)intake.content;
            var nativeTitle = window.rectTransform.GetComponentsInChildren<TMP_Text>(true).Single(t => t.text == window.titleString);
            var nativeLabel = original.label.rectTransform.GetComponentsInChildren<TMP_Text>(true).Single(t => t.text == original.label.GetText());
            var labels = root.GetComponentsInChildren<TMP_Text>();
            var title = labels.Single(t => t.text == nativeTitle.text);
            var label = labels.Single(t => t.text == nativeLabel.text);
            Check(original.role == "batteries" && inventory.isMachineryStyle && root.sizeDelta == new Vector2(window.widthPixels, window.heightPixels) &&
                panel.sizeDelta == new Vector2(original.widthPixels, original.heightPixels),
                $"installed recharger factory frame {window.widthPixels}x{window.heightPixels} and section {original.widthPixels}x{original.heightPixels} (PO {root.sizeDelta}, {panel.sizeDelta})");
            Check(title.fontSize == nativeTitle.fontSize && title.fontStyle == nativeTitle.fontStyle && title.color == nativeTitle.color &&
                label.fontSize == nativeLabel.fontSize && label.fontStyle == nativeLabel.fontStyle && label.color == nativeLabel.color,
                "recharger title and energy-cell caption use the installed text and typography");
            var originalPlate = original.label.rectTransform.GetComponentsInChildren<Image>(true).Single(image => image.sprite == MachineryStyle.PlateNotched);
            var labelPlate = panel.Find("Nameplate").GetComponent<Image>();
            var originalFrame = original.rectTransform.GetComponentsInChildren<Image>(true).First(image => image.sprite == MachineryStyle.BevelFrame);
            var originalIntake = intake.rectTransform.GetComponentsInChildren<Image>(true).First(image => image.sprite == MachineryStyle.Intake);
            var originalGrid = inventory.rectTransform.GetComponentsInChildren<Image>(true).First(image => image.sprite == MachineryStyle.Cell);
            Vector2 Offset(RectTransform part, RectTransform relativeTo)
            {
                var topLeft = new Vector2(part.rect.xMin, part.rect.yMax);
                var point = (Vector2)relativeTo.InverseTransformPoint(part.TransformPoint(topLeft));
                return point - new Vector2(relativeTo.rect.xMin, relativeTo.rect.yMax);
            }
            var poIntake = (RectTransform)panel.Find("Intake");
            Check(labelPlate.sprite == originalPlate.sprite && labelPlate.color == originalPlate.color &&
                labelPlate.rectTransform.sizeDelta == new Vector2(original.label.widthPixels, original.label.heightPixels) &&
                panel.GetComponent<Image>().sprite == originalFrame.sprite && poIntake.GetComponent<Image>().sprite == originalIntake.sprite &&
                Offset(labelPlate.rectTransform, panel) == Offset(originalPlate.rectTransform, originalFrame.rectTransform) &&
                Offset(poIntake, panel) == Offset(originalIntake.rectTransform, originalFrame.rectTransform) &&
                Offset(cells[0].Background.rectTransform, poIntake) == Offset(originalGrid.rectTransform, originalIntake.rectTransform),
                "recharger frame, measured nameplate, tray margins and inset match the installed window");
            float cellSize = UISettings.current.gridSize;
            Check(inventory.widthPixels == 4 * cellSize && inventory.heightPixels == 2 * cellSize &&
                cells.All(cell => cell.Section == 0 && cell.Background.sprite == MachineryStyle.Cell && !cell.Backdrop &&
                    cell.Background.rectTransform.sizeDelta == Vector2.one * cellSize &&
                    cell.Background.rectTransform.anchoredPosition == new Vector2(cell.Index % 4, -(cell.Index / 4)) * cellSize),
                "recharger uses its native 4 by 2 open tray and eight correctly positioned cell hit areas");
            yield return Screenshot("recharger-empty-po");
            // Render the installed factory's own UI tree at the same place without starting a second store session.
            var nativeRoot = window.rectTransform;
            nativeRoot.SetParent(root.parent, false);
            nativeRoot.anchorMin = nativeRoot.anchorMax = root.anchorMin;
            nativeRoot.pivot = Vector2.up;
            nativeRoot.anchoredPosition = root.anchoredPosition;
            nativeRoot.localScale = root.localScale;
            nativeRoot.gameObject.SetActive(true);
            nativeRoot.SetAsLastSibling();
            yield return Screenshot("recharger-empty-rev13");
        }
        finally { native.Destroy(); }

        var battery = Item("energy_credit");
        Check(charger.Storage.TryPutItem(battery, 1), "insert a standard cell into the recharger");
        yield return new WaitForEndOfFrame();
        Check(cells[1].Item == battery && cells[1].Icon && cells[1].Icon.sprite, "installed energy cell paints on its own grid slot");
        yield return Screenshot("recharger-panel");
        var header = (RectTransform)root.Find("Window header");
        var headerPoint = pointer.Screen(header, new Vector2(12, -9));
        yield return pointer.Drag(header, headerPoint, headerPoint + new Vector2(40,-30));
        var moved = root.anchoredPosition;
        Check(Vector2.Distance(moved,expected) > 1 && Scene.PresentItemWindow(target) &&
            root.anchoredPosition == moved, "direct open focuses the dragged window in place");
        Scene.DoubleClickItem(target, null, point);
        yield return null;
        Scene.DoubleClickItem(target, null, point);
        yield return null;
        var reopened = Scene.WindowRoot.GetComponentsInChildren<ShopInnerSlot>().First(c => c.Target.Item == charger && c.Index == 0);
        root = reopened.GetComponentsInParent<RectTransform>().First(rect => rect.name == "Shop window");
        Check(root.anchoredPosition == moved, "reopening an item remembers its own last window position");
        Scene.DoubleClickItem(target, null, point);
        charger.Destroy();
    }
}
