using ProbablyOverhaul.Diagnostics;
using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Audio;
using System.Collections.Generic;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Settings;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

/// <summary>Already loaded assets. The Unity host neither reads files nor calls old game controllers.</summary>
public sealed class MenuResources
{
    private readonly TMP_FontAsset fallbackFont;
    internal Func<TMP_FontAsset> ResolveFont { get; set; }
    public TMP_FontAsset Font => ResolveFont?.Invoke() ?? fallbackFont;
    public Sprite Logo { get; }
    internal bool UseSceneBackdrop { get; }
    internal readonly Dictionary<ResourceId, AudioCue> Sounds = new();
    internal AudioSystem Audio { get; set; }
    internal IReadOnlyDictionary<ResourceId, TextEffectDefinition> TextEffects { get; set; }
    internal RectTransform InstalledRoot { get; set; }
    internal Func<RectTransform> WindowLayer { get; set; }
    internal Button InstalledNewGame { get; set; }
    internal Func<MainMenuScene, IWindow> NewGameWindow { get; set; }
    internal Func<MainMenuScene, IWindow> LoadGameWindow { get; set; }
    internal RunSaveLibrary SavedRuns { get; set; }
    internal Action<Guid, Guid> LoadRun { get; set; }
    internal Action OpenInstalledSettings { get; set; }
    internal Func<string,string> UiText { get; set; }
    internal Action RefreshInstalledActions { get; set; }
    internal Sprite LoadingBackdrop { get; set; }
    internal Sprite LoadingWindow { get; set; }
    internal Sprite LoadingProgressFrame { get; set; }
    internal Color LoadingProgressColor { get; set; } = new Color(.92f, .67f, .28f);
    internal Button Button(Transform parent, string label, Action action) =>
        Presentation.WindowUI.Button(parent, Font, label, () =>
        {
            Audio?.Channel<ProbablyOverhaul.Audio.EffectsChannel>().Play(Gameplay.GameAudio.Click);
            action();
        });

    public MenuResources(TMP_FontAsset font, Sprite logo)
        : this(font, logo, false) { }

    internal MenuResources(TMP_FontAsset font, Sprite logo, bool useSceneBackdrop)
    {
        fallbackFont = font != null ? font : throw new ArgumentNullException(nameof(font));
        Logo = logo;
        UseSceneBackdrop = useSceneBackdrop;
    }
}

/// <summary>Engine host for the first runnable scene unit. The bootstrap or a future launcher supplies assets and content.</summary>
public sealed class UnitySceneApplication : MonoBehaviour
{
    internal const string SettingsKey = "tinyblack.probablyoverhaul.settings";
    private string settingsKey;
    public static readonly ResourceId MainMenuId = new ResourceId("ps", "scene", "main_menu");
    SceneHost host;
    private UnityAudioHost ownedAudio;
    private RuntimeStatsOverlay statsOverlay;
    private IDisposable menuSounds;
    GameObject inputRoot;
    MenuResources resources;
    SceneDefinition<MainMenuScene> menu;
    Action<NewGameRequest> startNewGame;
    Func<bool> isFirstRun;
    public ContentRegistration Content { get; private set; }
    public SceneHost Host => host;
    public Setting<float> Volume { get; private set; }
    public Setting<bool> ShowHelp { get; private set; }
    public Setting<bool> FollowStorageLayout { get; private set; }
    public event Action SettingsSaved;

    public void StartApplication(ContentRegistration content, MenuResources input, Action<NewGameRequest> startNewGame = null,
        Func<bool> isFirstRun = null, EventSystem sceneInput = null, Action<IScene> prepareScene = null, string settingsKey = SettingsKey)
        => StartApplication(content, input, startNewGame, isFirstRun, sceneInput, prepareScene, settingsKey, null);

    internal void StartApplication(ContentRegistration content, MenuResources input, Action<NewGameRequest> startNewGame,
        Func<bool> isFirstRun, EventSystem sceneInput, Action<IScene> prepareScene, string settingsKey, AudioSystem audio)
    {
        if (content?.Phase != ContentPhase.Published) throw new ArgumentException("Supply published content.", nameof(content));
        if (Content != null) throw new InvalidOperationException("Application already started.");
        if ((startNewGame == null) != (isFirstRun == null)) throw new ArgumentException("Supply both new game callbacks.");
        if (sceneInput != null && (!sceneInput.isActiveAndEnabled || EventSystem.current != sceneInput))
            throw new InvalidOperationException("The scene input must be the active Unity EventSystem.");
        resources = input ?? throw new ArgumentNullException(nameof(input));
        this.settingsKey = settingsKey;
        this.startNewGame = startNewGame;
        this.isFirstRun = isFirstRun;
        try
        {
            Content = content;
            content.Settings.EnsureStartupApplied();
            resources.TextEffects = content.Results.Get(BuiltInFlows.TextEffects);
            FollowStorageLayout=Content.Settings.Get<bool>(ResourceId.Parse("ps::setting/inventory/follow_layout"));
            Volume = Content.Settings.Get<float>(ResourceId.Parse("ps::setting/scene_prototype/volume"));
            ShowHelp = Content.Settings.Get<bool>(ResourceId.Parse("ps::setting/scene_prototype/show_help"));
            if (audio == null)
            {
                ownedAudio = gameObject.AddComponent<UnityAudioHost>();
                ownedAudio.Initialize(content.Results.Get(BuiltInFlows.Audio));
                audio = ownedAudio.System;
            }
            resources.Audio = audio;
            menuSounds = audio.Bind(resources.Sounds);
            var runtime = new ItemRuntimeContext(content.Events, content.DefaultTicksPerSecond ?? 1f / Time.fixedDeltaTime);
            runtime.Set(audio);
            var stats = new RuntimeStatsDisplay(runtime);
            runtime.Set(stats);
            statsOverlay = new RuntimeStatsOverlay(transform, resources.Font, runtime.Loop, stats);
            var renderQueue = new Visuals.ItemRenderQueue();
            runtime.Set(renderQueue);
            host = new SceneHost(Content.Scenes, runtime, scene =>
            {
                if (scene is MainMenuScene mainMenu) mainMenu.Attach(this, resources);
                prepareScene?.Invoke(scene);
                if (scene is UnityShopScene shop) shop.BindInventorySettings(this);
            });
            runtime.Loop.Bind(host, renderQueue);
            if (sceneInput == null)
            {
                inputRoot = new GameObject("Input", typeof(EventSystem), typeof(StandaloneInputModule));
                inputRoot.transform.SetParent(transform, false);
            }
            menu = Content.Scenes.Get<MainMenuScene>(MainMenuId);
            host.Open(menu);
        }
        catch (Exception startupError)
        {
            try { ReleaseApplication(); }
            catch (Exception cleanupError) { throw new AggregateException(startupError, cleanupError); }
            throw;
        }
    }
    public void Open(SceneDefinition definition) => host.Open(definition);
    public void OpenMainMenu() => host.Open(menu);

    internal bool CanOpenNewGame
    {
        get
        {
            if (startNewGame == null || Content.NewGame.Difficulties.Count == 0) return false;
            foreach (var scenario in Content.NewGame.Scenarios) if (scenario.IsAvailable) return true;
            return false;
        }
    }

    internal NewGameSetup PrepareNewGame() => new NewGameSetup(Content.NewGame, Content.Perks, isFirstRun());
    internal void StartNewGame(NewGameRequest request) => startNewGame(request);
    public void SaveSettings()
    {
        host.Runtime.RequireMainThread();
        Content.Settings.ApplyChanges();
        PlayerPrefs.SetString(settingsKey, Content.Settings.SaveData().ToString(Newtonsoft.Json.Formatting.None));
        PlayerPrefs.Save(); // Explicit user action, engine-managed preference storage, never during frame update.
        SettingsSaved?.Invoke();
        Debug.Log("[AO.ScenePrototype] Settings applied and saved through the new settings registry.");
    }
    void Update()
    {
        statsOverlay?.ReadShortcuts();
        host?.Runtime.Loop.Update(Time.deltaTime, Time.unscaledDeltaTime, host.Active != null);
    }
    void LateUpdate() => host?.Runtime.Loop.LateUpdate(Time.unscaledDeltaTime);
    void OnDestroy() => ReleaseApplication();
    internal void CloseApplication() => ReleaseApplication();
    void ReleaseApplication()
    {
        try { host?.Runtime.Loop.Stop(); host?.Dispose(); }
        finally
        {
            statsOverlay?.Dispose(); statsOverlay = null;
            startNewGame = null; isFirstRun = null;
            menuSounds?.Dispose(); menuSounds = null;
            if (resources != null) resources.Audio = null;
            if (ownedAudio != null) { ownedAudio.Shutdown(); Destroy(ownedAudio); ownedAudio = null; }
            Content = null; host = null;
            if (inputRoot != null) { inputRoot.SetActive(false); Destroy(inputRoot); inputRoot = null; }
        }
    }
}
