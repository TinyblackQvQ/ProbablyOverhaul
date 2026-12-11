using System.Collections;
using System.Linq;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

internal sealed partial class InputScenarios
{
    private IEnumerator CoordinatorSettings()
    {
        var shop = Scene.Session;
        using var item = Item("storage_coordinator");
        using var target = Item("water_test_container");
        Check(shop.Counter.PlaceInFirstSpace(item) && shop.Counter.PlaceInFirstSpace(target),"place an owned coordinator and target");
        var coordinator = item.Get<IStorageCoordinator>();
        var location = new ShopWindowTarget(ShopArea.Counter,item);
        Scene.DoubleClickItem(location,null);
        yield return null;
        var editor = Scene.CoordinatorEditor;
        Check(editor != null,"double-click opens the registered coordinator window");
        var root = editor.Surface;
        var scroll = root.GetComponentInChildren<ScrollRect>();
        string Label(string field,params object[] args) => shop.Texts.Bind(StorageCoordinator.TextId,field).Format(args);
        Button Button(string text) => root.GetComponentsInChildren<Button>().Single(b=>b.GetComponentInChildren<TMP_Text>()?.text == text);
        Check(root.rect.size == new Vector2(760,440) && scroll.GetComponent<LayoutElement>().preferredHeight == 300 &&
            scroll.content.GetComponentInChildren<TMP_Text>().text == Label("empty"),"empty coordinator paper form has the original dimensions and empty message");
        yield return pointer.Click(Button(Label("new_preset")));
        var preset = coordinator.Presets.Single();
        var field = scroll.content.GetComponentInChildren<TMP_InputField>();
        var original = CustomUIManager.Instance.inputFieldPrefab.GetComponentInChildren<TMP_InputField>(true);
        Check(field.text == Label("default_name",1) && ((TMP_Text)field.placeholder).text == Label("name_field") &&
            field.GetComponent<LayoutElement>().preferredWidth == 180 && field.image.sprite == original.image.sprite &&
            field.textViewport.GetComponent<RectMask2D>(),"name editor uses the installed texture, clipped text and 180-wide input");
        yield return pointer.Click(field);
        Check(field.isFocused,"name editor takes keyboard focus");
        field.text = "  Shelf F3  ";
        EventSystem.current.SetSelectedGameObject(null);
        yield return null;
        Check(preset.Name == "Shelf F3" && field.text == preset.Name,"leaving the name editor commits the trimmed draft");
        yield return pointer.Click(Button(Label("no_key")));
        editor.AssignKey(KeyCode.Space);
        Check(preset.Key == KeyCode.None && Button(Label("press_key")).interactable &&
            root.GetComponentsInChildren<TMP_Text>().Any(t=>t.text == Label("key_refused","Space")),
            "reserved shortcut leaves capture active and displays the reason");
        editor.AssignKey(KeyCode.F3);
        yield return null;
        Check(preset.Key == KeyCode.F3 && Button("F3").interactable,"accepted shortcut replaces the key prompt");
        yield return pointer.Click(Button(Label("add")));
        Check(editor.TryPickHint(item,out var self) && self == Label("hint_cant_add",item.DisplayName,preset.Name),
            "the coordinator cannot bind itself");
        Check(shop.Get<ShopItemActions>().PickClicked(new ShopWindowTarget(ShopArea.Counter,target)) && preset.Items.Single().Item == target,
            "picking an owned window target retains its actual instance");
        Check(editor.TryPickHint(target,out var duplicate) && duplicate == Label("hint_already",target.DisplayName,preset.Name),
            "an already assigned target has a duplicate hint");
        var chip = scroll.content.GetComponentsInChildren<GridLayoutGroup>().Single();
        Check(chip.cellSize == new Vector2(170,124) && chip.constraintCount == 4 &&
            chip.transform.Find("Assigned item/Item icon").GetComponent<Image>().sprite == Scene.ViewResources.SpriteFor(target),
            "preset chips show the assigned item's sprite in a four-column grid");
        yield return ViewCapture.Save("po-storage-coordinator",()=>ViewCapture.Form(root));
        Check(Scene.CancelSecondaryAction() && !editor.IsPicking,"secondary action exits item selection without closing the editor");
        yield return null;
        yield return pointer.Click(scroll.content.GetComponentInChildren<GridLayoutGroup>().GetComponentInChildren<Button>());
        Check(preset.Items.Count == 0,"clicking the assigned item removes it");
        var remove = scroll.content.GetComponentsInChildren<Button>().Single(b=>b.GetComponentInChildren<TMP_Text>() == null);
        yield return pointer.Click(remove);
        Check(coordinator.Presets.Count == 0,"the preset's close control removes its row");
        Scene.DoubleClickItem(location,null);
        Check(Scene.CoordinatorEditor == null,"double-clicking the same coordinator dismisses its window");
    }
}
