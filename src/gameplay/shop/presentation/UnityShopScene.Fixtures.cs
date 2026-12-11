using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Unity;

public partial class UnityShopScene
{
    private void MountFixtures(ShopWindowLayout layout)
    {
        layout.DisplayCase = PlaceAtTopLeft(AddGrid(ShopArea.DisplayCase, "Display case", .2f, false).Root);
        layout.HiddenStash = PlaceAtTopLeft(AddGrid(ShopArea.HiddenStash, "Hidden stash", .2f, false).Root);
        var trash = AddFixture(ShopArea.Trash, "Trash", visuals.TrashLabel, visuals.TrashSprites);
        var dossier = AddFixture(ShopArea.Dossier, "Dossier", visuals.DossierLabel, visuals.DossierSprites);
        var tapes = AddFixture(ShopArea.CassetteStorage, "Cassette storage", visuals.Translate?.Invoke("Item", "item_cassette_player_name") ?? "Cassette player",
            new[] { visuals.Assets.GetSprite(new("ps", "sprite", "Items/items_furniture/cassette_player")) ?? visuals.UnknownItem });
        layout.Cassettes = (RectTransform)tapes.Fixture.transform;
        layout.CassetteWindow = tapes.Window.Root;
        layout.Trash = (RectTransform)trash.Fixture.transform;
        layout.Dossier = (RectTransform)dossier.Fixture.transform;
        layout.TrashWindow = trash.Window.Root;
        layout.DossierWindow = dossier.Window.Root;
        visuals.BindPoster?.Invoke(TogglePoster);
        ShowPoster(false);
    }

    private void TogglePoster()
    {
        CancelSelection();
        shop.Get<ShopStorefront>().SetPosterRaised(!shop.Get<ShopStorefront>().IsPosterRaised);
        ShowPoster(true);
    }

    private void ShowPoster(bool animate)
    {
        GetView(ShopArea.HiddenStash).Root.gameObject.SetActive(shop.Get<ShopStorefront>().IsPosterRaised);
        visuals.ShowPoster?.Invoke(shop.Get<ShopStorefront>().IsPosterRaised, animate);
        if (animate) Audio.Channel<Audio.EffectsChannel>().Play(shop.Get<ShopStorefront>().IsPosterRaised ? ShopDocumentWindow.Drop : ShopDocumentWindow.Pickup);
    }

    private GridView AddFixture(ShopArea area, string name, string label, Sprite[] sprites)
    {
        var view = AddGrid(area, name + " grid", 1f, false, visuals.FixtureCell);
        var body = area == ShopArea.CassetteStorage ? BuildTapePanel(view) : view.Root;
        view.Window = new ShopFloatingWindow(windowLayer, body, visuals, label, () => SetFixtureWindow(area, false),
            panelRow: area == ShopArea.CassetteStorage);
        view.Window.Root.name = name + " window";
        view.Window.ContentSurface.gameObject.AddComponent<ShopGridPointer>().Bind(this, area);
        view.Window.ContentSurface.gameObject.AddComponent<ShopFixtureDrop>().Area = area;
        var fixture = new GameObject(name + " fixture", typeof(RectTransform), typeof(Image), typeof(Button));
        var rect = PlaceAtTopLeft((RectTransform)fixture.transform);
        rect.SetParent(root, false);
        var icon = fixture.GetComponent<Image>();
        icon.preserveAspect = true;
        fixture.AddComponent<ShopFixtureDrop>().Area = area;
        var hint = fixture.AddComponent<ShopFixtureHint>();
        hint.Prompt = area switch { ShopArea.Trash => FixturePrompt.Trash, ShopArea.Dossier => FixturePrompt.Dossier, _ => FixturePrompt.Tapes };
        hint.Hover = HoverFixture;
        view.Fixture = fixture.GetComponent<Button>();
        view.FixtureSprites = sprites;
        view.Fixture.targetGraphic = icon;
        ShopHoverOutline.Bind(view.Fixture, spriteHighlight);
        view.Fixture.onClick.AddListener(() =>
        {
            if (TryUseQuickToolControl("shop::area/" + area)) return;
            SetFixtureWindow(area, !view.Window.Root.gameObject.activeSelf);
        });
        return view;
    }

    private void SetFixtureWindow(ShopArea area, bool open)
    {
        var view = GetView(area);
        var panel = view.Window.Root;
        if (panel.gameObject.activeSelf == open) return;
        CancelSelection();
        if (open)
        {
            Windows.Mount(view.Window);
        }
        else view.Window.Hide();
        EventSystem.current.SetSelectedGameObject(open ? view.Cells[0, 0].gameObject : view.Fixture.gameObject);
        string cue = area switch
        {
            ShopArea.Trash => open ? "trash_open" : "trash_close",
            ShopArea.Dossier => open ? "open_dossier" : "close_dossier",
            _ => null
        };
        if (cue != null) PlayItemEffect(new Resources.ResourceId("ps", "sound", cue));
    }

    private void RefreshFixtureSprite(GridView view, int usedArea)
    {
        int fill = Mathf.Min(100, usedArea * 100 / (view.Grid.Width * view.Grid.Height));
        var frames = view.FixtureSprites;
        int index = Mathf.Min(frames.Length - 1, Mathf.CeilToInt(fill * (frames.Length - 1) / 100f));
        var icon = view.Fixture.image;
        icon.sprite = frames[index] ?? frames[0] ?? visuals.UnknownItem;
        if (icon.sprite != null) icon.rectTransform.sizeDelta = icon.sprite.rect.size;
    }

    private static RectTransform PlaceAtTopLeft(RectTransform rect)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        return rect;
    }
}

internal sealed class ShopFixtureDrop : MonoBehaviour
{
    internal ShopArea Area { get; set; }
    internal Resources.ResourceId Facility;
    internal string ControlKey => Facility.FullId ?? "shop::area/" + Area;
}
