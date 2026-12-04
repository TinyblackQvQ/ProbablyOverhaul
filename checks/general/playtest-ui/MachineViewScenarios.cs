using System.Collections;
using System.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

internal sealed partial class InputScenarios
{
    private IEnumerator HeatingPlateView()
    {
        var item = Item("heating_plate");
        var plate = item.Get<IHeatingPlate>();
        Check(Scene.Session.Counter.PlaceInFirstSpace(item), "place a heating plate on the counter");
        var host = new ShopWindowTarget(ShopArea.Counter,item);
        Scene.DoubleClickItem(host,null);
        yield return null;
        var firstCell = Scene.WindowRoot.GetComponentsInChildren<ShopInnerSlot>().First(s => s.Target.Item == item);
        var window = firstCell.GetComponentsInParent<RectTransform>().First(r => r.name == "Shop window");
        var buttons = window.GetComponentsInChildren<Button>(true);
        var plus = buttons.Single(b => b.name == "Raise target");
        var minus = buttons.Single(b => b.name == "Lower target");
        var texts = window.GetComponentsInChildren<TMP_Text>(true);
        var current = texts.Single(t => t.name == "current reading");
        var target = texts.Single(t => t.name == "target reading");
        bool Shows(string end) => texts.Any(t => t.name == "Scale label" && t.text == end && t.gameObject.activeInHierarchy);
        Check(!plus.gameObject.activeInHierarchy && Shows("99"), "empty plate displays basic scale without target controls");
        CheckReadout(current,"—");
        CheckReadout(target,"99°C");
        var modes = buttons.Where(b => b.name.EndsWith(" mode")).ToArray();
        Check(modes.Length == 3 && modes.All(b => b.transition == Selectable.Transition.SpriteSwap &&
            b.image.sprite != null && b.image.sprite == MachineryStyle.ButtonNormal &&
            b.spriteState.highlightedSprite == MachineryStyle.ButtonHover && b.spriteState.pressedSprite == MachineryStyle.ButtonPressed &&
            b.spriteState.pressedSprite != b.image.sprite), "all three modes use the native normal, hover and depressed faces");
        Image Lamp(Button mode) => mode.GetComponentsInChildren<Image>().Single(i => i.name == "Light");
        var off = modes.Single(b => b.name == "off mode");
        var high = modes.Single(b => b.name == "high mode");
        var lit = Lamp(off).sprite;
        var unlit = Lamp(high).sprite;
        yield return pointer.Click(high);
        Check(plate.Mode == HeatingMode.High && lit != null && unlit != null && lit != unlit &&
            Lamp(high).sprite == lit && Lamp(off).sprite == unlit, "switching the mode transfers the lit indicator");
        yield return pointer.Click(off);
        Check(item.Storage.TryPutItem(Item("chem_module"),1) && Shows("160") && !plus.gameObject.activeInHierarchy, "first module switches the scale immediately");
        CheckReadout(target,"160°C");
        Check(item.Storage.TryPutItem(Item("chem_module"),3) && plus.gameObject.activeInHierarchy, "second module exposes step controls in the open window");
        var bottle = Item("bottled_water");
        Check(item.Storage.TryPutItem(bottle,0) && plate.BottleTemperature.HasValue && current.fontSize == target.fontSize, "inserting a bottle refreshes equal-size readouts");
        CheckReadout(current,(int)plate.BottleTemperature.Value + "°C");
        plate.SetTarget(65);
        yield return pointer.Click(plus);
        Check(plate.Target == 70, "one pointer click advances exactly five degrees");
        var rect = (RectTransform)minus.transform;
        var at = pointer.Screen(rect,rect.rect.center);
        yield return pointer.HoldAt(minus,at,.8f);
        int released = plate.Target;
        yield return new WaitForSecondsRealtime(.3f);
        Check(released <= 60 && plate.Target == released, "held adjustment repeats and stops on release");
        yield return pointer.HoldAt(minus,at,.6f,leave:true);
        Check(plate.Target == released - 5, "moving out cancels repeat");
        plate.SetTarget(5);
        yield return pointer.Click(minus);
        Check(plate.Target == 0 && !minus.interactable, "lower control stops at zero");
        CheckReadout(target,"0°C");
        using var restored = installed.Framework.ItemFactory.Restore(installed.Framework.ItemFactory.Save(item));
        Check(restored.Get<IHeatingPlate>().Target == 0, "zero-degree target persists");
        plate.SetTarget(65);
        yield return ViewCapture.Save("heating-plate",() => ViewCapture.Node(window));
        Check(item.Storage.TryExportItem(0,out var removed), "remove the bottle");
        CheckReadout(current,"—");
        removed.Destroy();
        Scene.DoubleClickItem(host,null);
        item.Destroy();
    }

    private static void CheckReadout(TMP_Text label, string expected)
    {
        Canvas.ForceUpdateCanvases();
        label.ForceMeshUpdate();
        var info = label.textInfo;
        var visible = new System.Text.StringBuilder();
        for (int i = 0; i < info.characterCount; i++)
        {
            var glyph = info.characterInfo[i];
            if (!glyph.isVisible || char.IsWhiteSpace(glyph.character)) continue;
            var mesh = info.meshInfo[glyph.materialReferenceIndex];
            int vertex = glyph.vertexIndex;
            var bottom = mesh.vertices[vertex];
            var top = mesh.vertices[vertex + 2];
            if (top.x > bottom.x && top.y > bottom.y && mesh.colors32[vertex].a > 0 &&
                label.rectTransform.rect.Contains((bottom + top) / 2))
                visible.Append(glyph.character);
        }
        Check(visible.ToString() == expected, label.name + " visible glyphs [" + visible + "] expected [" + expected + "]");
    }

    private IEnumerator MachineViews()
    {
        var shop = Scene.Session;
        var storage = shop.Storage.ContainedItems;
        var evaporator = storage.Single(i => i.Definition.Id.Equals(Id("item/evaporator")));
        var paper = evaporator.Get<IItemContents>().ContainedItems.Single(i => i.Definition.Id.Equals(Id("item/postit")));
        Check(!paper.DisplayName.Contains("::") && !paper.Get<IItemFlavorText>().Text.Contains("::"),
            "chemist's saved starting evaporator has localized instructions");
        var finisher = storage.Single(i => i.Definition.Id.Equals(Id("item/chem_finisher")));
        Scene.DoubleClickItem(new ShopWindowTarget(ShopArea.Storage, finisher),null);
        yield return null;
        var window = Scene.WindowRoot.GetComponentsInChildren<TMP_Dropdown>().First().GetComponentsInParent<RectTransform>()
            .First(t => t.name == "Shop window");
        var filter = window.GetComponentsInChildren<TMP_Dropdown>().First();
        var direction = window.GetComponentsInChildren<Button>().Single(b => b.name == "Direction");
        var icon = direction.GetComponentsInChildren<Image>().Single(i => i.name == "Artwork");
        string before = icon.sprite.name;
        yield return pointer.Click(direction);
        Check(before.EndsWith("/sort_ascending") && icon.sprite.name.EndsWith("/sort_descending"), "direction button swaps the two registered icons");
        var labels = window.GetComponentsInChildren<TMP_Text>();
        var count = labels.Single(t => t.name == "Selected quantity");
        Check(count.alignment == TextAlignmentOptions.Center, "quantity is centered in its trailing column");
        yield return ViewCapture.Save("finisher", () => ViewCapture.Node(window));
        yield return pointer.Click(filter);
        Check(filter.IsExpanded && filter.GetComponentsInChildren<Toggle>().Any(), "category popup opens with selectable rows");
        Check(!filter.GetComponentsInChildren<Image>().Any(i => i.name == "Selection"), "dropdown rows have no radio glyph");
        yield return ViewCapture.Save("finisher-menu", () => ViewCapture.Node(window));
        filter.Hide();
        Scene.DoubleClickItem(new ShopWindowTarget(ShopArea.Storage, finisher),null);
        var net = (NetworkWindow)Scene.Windows.Open(ShopWindows.Network);
        bool HasAdvanced(NetworkWindow pane) => pane.Surface.GetComponentsInChildren<Button>()
            .Any(b => b.name == "Tab" && b.GetComponentInChildren<TMP_Text>().text == global::NetworkUpgrade.GetTabLabel("Advanced"));
        Check(!HasAdvanced(net), "new shop has no Advanced network tab");
        var secondRenovation = net.Surface.GetComponentsInChildren<Button>()
            .First(b => b.name == "Slot " + Id("network_upgrade/renovation2").FullId);
        Canvas.ForceUpdateCanvases();
        var grid = net.Surface.GetComponentInChildren<ScrollRect>();
        var card = (RectTransform)secondRenovation.transform;
        float cardY = grid.content.InverseTransformPoint(card.TransformPoint(card.rect.center)).y;
        float travel = grid.content.rect.height - grid.viewport.rect.height;
        if (travel > 0) grid.verticalNormalizedPosition = 1 - Mathf.Clamp01((-cardY - grid.viewport.rect.height / 2) / travel);
        yield return null;
        yield return pointer.Click(secondRenovation);
        yield return null;
        Canvas.ForceUpdateCanvases();
        var stack = net.Surface.GetComponentsInChildren<VerticalLayoutGroup>().Single(v => v.name == "DescriptionStack");
        var body = (RectTransform)stack.transform.Find("Description");
        var message = (RectTransform)stack.transform.Find("Message");
        Check(message.gameObject.activeInHierarchy && !stack.transform.Find("Cooldown").gameObject.activeSelf &&
            body.TransformPoint(body.rect.min).y >= message.TransformPoint(message.rect.max).y,
            "locked renovation wraps the description above its prerequisite");
        yield return ViewCapture.Save("wilde-prerequisite",() => ViewCapture.Node(net.Surface));
        Scene.Windows.Close(ShopWindows.Network);
        var lease = shop.GetLease();
        Check(lease.Buy(shop.Player, lease.DueDay, 0), "test shop buys its property");
        net = (NetworkWindow)Scene.Windows.Open(ShopWindows.Network);
        Check(HasAdvanced(net), "paid property reveals Advanced on the same service");
    }
}
