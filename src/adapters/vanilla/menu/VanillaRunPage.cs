using System;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>PO owns the window and input actions. The installed prefab supplies the menu canvas layout and skin.</summary>
internal abstract class VanillaRunPage : UnityWindow, IMenuBack
{
    protected readonly MainMenuScene Scene;
    private GameObject frameRoot, previousFocus;
    protected VanillaRunPage(MainMenuScene scene) => Scene = scene;
    protected override void Build(RectTransform root)
    {
        previousFocus = EventSystem.current?.currentSelectedGameObject;
        OpenPage();
    }
    protected abstract void OpenPage();
    public virtual void Back() => Host.Close(this);
    protected override void OnClose()
    {
        if (previousFocus != null && previousFocus.activeInHierarchy) EventSystem.current?.SetSelectedGameObject(previousFocus);
    }
    protected T Frame<T>(GameObject prefab) where T : NewGamePanelFrame
    {
        if (frameRoot != null) { frameRoot.SetActive(false); UnityEngine.Object.Destroy(frameRoot); }
        frameRoot = UnityEngine.Object.Instantiate(prefab, Root, false);
        var frame = frameRoot.GetComponent<T>() ?? throw new InvalidOperationException("Invalid menu prefab: " + prefab.name);
        frameRoot.SetActive(true);
        Bind(frame.backButton, Back);
        Focus(frame.backButton);
        return frame;
    }
    protected static string MenuText(string key, params object[] args) => LocHelper.GetLocalizedMainMenu(key, args);
    protected static void Focus(Selectable choice)
    {
        if (choice != null && choice.IsActive() && choice.IsInteractable())
            EventSystem.current?.SetSelectedGameObject(choice.gameObject);
    }
    protected static void Bind(Button button, Action action)
    {
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(() => { NewGameUIElements.PlayClick(); action(); });
    }
    protected static Button ButtonOn(GameObject obj, Graphic target, Action action)
    {
        var button = obj.AddComponent<Button>();
        button.targetGraphic = target;
        button.transition = Selectable.Transition.None;
        Bind(button, action);
        return button;
    }
    protected static TextMeshProUGUI Text(NewGamePanelFrame frame, Transform host, string id, float x, float y,
        float width, float height, string value, float size, Color color, TextAlignmentOptions align, bool wrap = false,
        FontLoader.FontRole font = FontLoader.FontRole.Noto_Sans_Normal)
    {
        var text = NewGameUIElements.NewText(frame, host, id, x, y, width, height, font, size, color, align, wrap);
        text.text = value;
        WildNetworkUI.AutoSize(text, 12);
        return text;
    }
}
