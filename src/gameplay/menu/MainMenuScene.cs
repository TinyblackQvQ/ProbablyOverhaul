using ProbablyOverhaul.Presentation;
using System;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Scenes;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

/// <summary>Concrete Unity view. Roots are explicit extension points, not private Transform paths.</summary>
public sealed partial class MainMenuScene : IUnityWindowScene, IUpdatable
{
    public static readonly Resources.ResourceId NewGameWindowId = new("ps", "window", "new_game");
    public static readonly Resources.ResourceId LoadGameWindowId = new("ps", "window", "load_game");
    public static readonly Resources.ResourceId ModSettingsWindowId = new("ps", "window", "mod_settings");
    public NewGame.NewGameSetup PrepareNewGame() => app.PrepareNewGame();
    public Content.ContentRegistration Content => app.Content;
    public TMP_FontAsset Font => resources?.Font;
    public void StartRun(NewGame.NewGameRequest request) => app.StartNewGame(request);
    internal string UiText(string key) => resources.UiText(key);
    public NewGame.RunSaveLibrary SavedRuns => resources.SavedRuns;
    public void LoadRun(Guid slot, Guid revision) => (resources.LoadRun ??
        throw new InvalidOperationException("This menu has no save host."))(slot, revision);
    UnitySceneApplication app;
    MenuResources resources;
    GameObject root, settingsPanel;
    GameObject help;
    Button firstAction;
    JObject settingsBeforeEdit;
    public WindowHost Windows { get; private set; }
    public RectTransform WindowRoot { get; private set; }
    private readonly WindowInput windowInput = new();
    private void MountWindowRoot()
    {
        WindowRoot = WindowUI.Stretch(resources.WindowLayer != null ? resources.WindowLayer() : OverlayRoot, "Menu windows");
        Windows = new WindowHost(this, WindowRoot.SetAsLastSibling);
        if (resources.NewGameWindow != null) Windows.Register(NewGameWindowId, () => resources.NewGameWindow(this));
        if (resources.LoadGameWindow != null) Windows.Register(LoadGameWindowId, () => resources.LoadGameWindow(this));
        Windows.Register(ModSettingsWindowId, () => new ModSettingsWindow(
            app.Content.Settings, WindowRoot, () => resources.Font,
            () => app.SaveSettings(), null, (table, key) => UiText(key)));
    }
    public void OpenModSettings()
    {
        if (Windows != null && !Windows.Close(ModSettingsWindowId))
            Windows.Open(ModSettingsWindowId);
    }
    public void OnUpdate(double elapsedSeconds)
    {
        windowInput.Update(Windows);
        double uiElapsed = app?.Host?.Runtime.Loop is { IsUpdating: true } loop ? loop.RealFrameSeconds : elapsedSeconds;
        Windows.Update(uiElapsed);
        if (Input.GetKeyDown(KeyCode.Escape) && Windows.Count > 0)
        {
            if (Windows.Top is IMenuBack page) page.Back();
            else Windows.CloseTop();
        }
    }
    public RectTransform ActionsRoot { get; private set; }
    public RectTransform OverlayRoot { get; private set; }
    internal void Attach(UnitySceneApplication app, MenuResources resources)
    {
        this.app = app;
        this.resources = resources;
        WindowUI.DefaultFont = resources.Font;
    }
    public void Mount(ItemRuntimeContext runtime)
    {
        runtime.RequireMainThread();
        WindowUI.DefaultFont = resources.Font;
        var background = runtime.Get<Audio.AudioSystem>().Channel<Audio.BackgroundChannel>();
        if (background.Play(Gameplay.GameAudio.Menu) == null) background.Stop();
        if (resources.InstalledRoot != null)
        {
            OverlayRoot = resources.InstalledRoot;
            firstAction = resources.InstalledNewGame;
            // The installed canvas survives menu re-entry. Own the extension controls for this visit.
            ActionsRoot = WindowUI.Column(OverlayRoot, "Mod actions", 220, 0);
            ActionsRoot.anchorMin = ActionsRoot.anchorMax = new Vector2(1, .5f);
            ActionsRoot.pivot = new Vector2(1, .5f);
            ActionsRoot.anchoredPosition = new Vector2(-12, 0);
            ActionsRoot.GetComponent<LayoutElement>().preferredHeight = -1;
            var size = ActionsRoot.gameObject.AddComponent<ContentSizeFitter>();
            size.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var menuBranch = firstAction.transform;
            while (menuBranch.parent != OverlayRoot) menuBranch = menuBranch.parent;
            ActionsRoot.SetSiblingIndex(menuBranch.GetSiblingIndex() + 1);
            OverlayRoot.gameObject.SetActive(true);
            MountWindowRoot();
            resources.RefreshInstalledActions?.Invoke();
            EventSystem.current.SetSelectedGameObject(firstAction.gameObject);
            return;
        }
        root = WindowUI.Canvas(app.transform, "ProbablyOverhaul Main Menu", resources.UseSceneBackdrop);
        var column = WindowUI.Column(root.transform, "Menu", 660, 510);
        if (resources.Logo != null) WindowUI.Image(column, resources.Logo, 560, 110);
        WindowUI.Text(column, resources.Font, "ProbablyOverhaul", 30, 52);
        bool canOpenNewGame = app.CanOpenNewGame;
        if (!canOpenNewGame)
        {
            help = WindowUI.Text(column, resources.Font, "Game session connection pending", 18, 64).gameObject;
            help.SetActive(app.ShowHelp.ConfiguredValue);
        }
        ActionsRoot = WindowUI.Column(column, "Actions", 620, canOpenNewGame ? 244 : 180, false);
        if (canOpenNewGame) firstAction = AddAction("New game", OpenNewGame);
        var settings = AddAction("Settings", OpenSettings);
        firstAction ??= settings;
        AddAction("Quit", Application.Quit);
        OverlayRoot = WindowUI.Stretch(root.transform, "Overlays");
        MountWindowRoot();
        root.AddComponent<MenuFocus>().Preferred = firstAction;
        EventSystem.current.SetSelectedGameObject(firstAction.gameObject);
    }
    public Button AddAction(string label, Action action)
    {
        if (ActionsRoot == null) throw new InvalidOperationException("Menu actions require a mounted scene.");
        return resources.Button(ActionsRoot, label, action);
    }
    public void OpenSettings()
    {
        if (resources.OpenInstalledSettings != null) { resources.OpenInstalledSettings(); return; }
        if (settingsPanel != null || newGamePanel != null) return;
        settingsBeforeEdit = app.Content.Settings.SaveData();
        settingsPanel = WindowUI.Panel(OverlayRoot, "Settings modal");
        var column = WindowUI.Column(settingsPanel.transform, "Settings", 650, 490);
        WindowUI.Text(column, resources.Font, "Settings", 30, 50);
        WindowUI.Text(column, resources.Font, "Volume", 20, 36);
        var slider = WindowUI.Slider(column, app.Volume.ConfiguredValue);
        slider.onValueChanged.AddListener(value => app.Volume.SetValue(value));
        slider.gameObject.AddComponent<MenuCancel>().Callback = () => CloseSettings(true);
        if (help != null)
        {
            var toggle = WindowUI.Toggle(column, resources.Font, "Show session status", app.ShowHelp.ConfiguredValue);
            toggle.onValueChanged.AddListener(value => app.ShowHelp.SetValue(value));
            toggle.gameObject.AddComponent<MenuCancel>().Callback = () => CloseSettings(true);
        }
        var layoutToggle=WindowUI.Toggle(column,resources.Font,app.Content.Texts.Bind(Dialogue.ItemActionText.Menu,"follow_layout").Value,app.FollowStorageLayout.ConfiguredValue);
        layoutToggle.onValueChanged.AddListener(value=>app.FollowStorageLayout.SetValue(value));
        layoutToggle.gameObject.AddComponent<MenuCancel>().Callback = () => CloseSettings(true);
        var save = resources.Button(column, "Apply and save", () =>
        {
            app.SaveSettings();
            if (help != null) help.SetActive(app.ShowHelp.AppliedValue);
            CloseSettings(false);
        });
        save.gameObject.AddComponent<MenuCancel>().Callback = () => CloseSettings(true);
        var mods = resources.Button(column, "Mod Settings", () => { CloseSettings(true); OpenModSettings(); });
        mods.gameObject.AddComponent<MenuCancel>().Callback = () => CloseSettings(true);
        var close = resources.Button(column, "Cancel", () => CloseSettings(true));
        close.gameObject.AddComponent<MenuCancel>().Callback = () => CloseSettings(true);
        settingsPanel.AddComponent<MenuFocus>().Preferred = slider;
        // Keyboard/controller navigation stays inside the active modal; the full-screen Image blocks mouse input below it.
        ActionsRoot.gameObject.SetActive(false);
        EventSystem.current.SetSelectedGameObject(slider.gameObject);
    }
    void CloseSettings(bool cancel)
    {
        if (settingsPanel == null) return;
        if (cancel) app.Content.Settings.ReadData(settingsBeforeEdit);
        settingsBeforeEdit = null;
        settingsPanel.SetActive(false); UnityEngine.Object.Destroy(settingsPanel); settingsPanel = null;
        ActionsRoot.gameObject.SetActive(true);
        EventSystem.current.SetSelectedGameObject(firstAction.gameObject);
    }
    public void Unmount()
    {
        Windows?.Dispose();
        if (WindowRoot != null) { WindowRoot.gameObject.SetActive(false); UnityEngine.Object.Destroy(WindowRoot.gameObject); WindowRoot = null; }
        CloseNewGame();
        if (settingsPanel != null) CloseSettings(true);
        if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); root = null; }
        if (resources.InstalledRoot != null)
        {
            if (ActionsRoot != null)
            {
                ActionsRoot.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(ActionsRoot.gameObject);
            }
            resources.InstalledRoot.gameObject.SetActive(false);
        }
        help = null;
        firstAction = null;
        ActionsRoot = OverlayRoot = null;
    }
}

public interface IMenuBack { void Back(); }

public sealed class MenuCancel : MonoBehaviour, ICancelHandler
{
    public Action Callback { get; set; }
    public void OnCancel(BaseEventData eventData) { Callback?.Invoke(); eventData.Use(); }
}

/// <summary>Backdrop clicks restore a local selection after Unity's pointer module deselects it. No frame polling.</summary>
public sealed class MenuFocus : MonoBehaviour, IPointerDownHandler
{
    public Selectable Preferred { get; set; }
    public void OnPointerDown(PointerEventData eventData)
    {
        if (Preferred != null && Preferred.IsActive() && Preferred.IsInteractable())
            EventSystem.current.SetSelectedGameObject(Preferred.gameObject, eventData);
    }
}
