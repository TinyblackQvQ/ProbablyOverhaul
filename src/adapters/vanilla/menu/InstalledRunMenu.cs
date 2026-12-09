using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine.UI;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>Connects the ordinary Mod's published content to the installed menu and shop presentations.</summary>
internal sealed class InstalledRunMenu : MonoBehaviour
{
    private const string StartedKey = "tinyblack.probablyoverhaul.started.v1";
    private RunSaveLibrary saves;
    private Guid activeSlot;
    private Graphic fade;
    private ContentRegistration content;
    private UnitySceneApplication app;
    private VanillaMenuPresentation menu;
    private VanillaInventoryPresentation inventory;
    private VanillaSettingsBridge settingsBridge;
    private GameRun run;
    private bool transitioning;
    private Audio.AudioSystem audio;
    private Scene menuScene;

    private InstalledGameContent installed;

    internal void StartHosting(InstalledGameContent installed, Audio.AudioSystem audio)
    {
        this.installed = installed;
        var published = installed.Framework;
        this.audio = audio;
        if (published.NewGame.Difficulties.Count == 0) return;
        foreach (var scenario in published.NewGame.Scenarios)
        {
            if (!scenario.IsAvailable) continue;
            content = published;
            SceneManager.sceneLoaded += SceneLoaded;
            SceneManager.sceneUnloaded += SceneUnloaded;
            SceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
            break;
        }
    }

    private void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "EmporiumMenu") StartCoroutine(AttachMenu(scene));
    }

    private void SceneUnloaded(Scene scene)
    {
        if (scene == menuScene) ReleaseView();
    }

    private IEnumerator AttachMenu(Scene scene)
    {
        yield return null;
        if (!scene.isLoaded || app != null) yield break;
        var controller = MainMenuUIController.Instance;
        if (controller == null || controller.gameObject.scene != scene) yield break;
        try
        {
            menuScene = scene;
            menu = new VanillaMenuPresentation(controller);
            menu.Resources.UiText = VanillaLocalizationSource.BindShopUi(content.Texts);
            var root = new GameObject("ProbablyOverhaul run menu");
            SceneManager.MoveGameObjectToScene(root, scene);
            app = root.AddComponent<UnitySceneApplication>();
            inventory = new VanillaInventoryPresentation(scene, menu.Input, content.Assets, menu.Resources.UiText);
            saves = new RunSaveLibrary(Path.Combine(ModHelper.GetModDataFolder(InstalledGameContent.ModId), "Runs"), Debug.LogException);
            menu.Resources.SavedRuns = saves;
            menu.Resources.LoadRun = (slot, revision) => Begin(null, slot, revision);
            menu.Resources.NewGameWindow = scene => new VanillaNewRunWindow(scene);
            menu.Resources.LoadGameWindow = scene => new VanillaLoadRunWindow(scene, scene.SavedRuns, scene.LoadRun, CurrentSaveEnvironment);
            app.StartApplication(content, menu.Resources, request => Begin(request, Guid.NewGuid(), Guid.Empty),
                () => !PlayerPrefs.HasKey(StartedKey) && saves.ListSlots(Debug.LogException).Count == 0 && SaveFiles.IndexLoad("totalRunCount", 0) == 0,
                menu.Input, view =>
                {
                    if (view is UnityShopScene shop)
                    {
                        run.Shop.Get<ShopDocuments>().NewspaperToTrash = EmporiumOption.NewspaperToTrash;
                        shop.Attach(menu.Resources, run.Shop, Save, Leave, inventory.Visuals);
                    }
                }, UnitySceneApplication.SettingsKey, audio);
            ModHelper.AddGameOptionToggle("probablyoverhaul","gameplay","inventory_follow_layout",
                ()=>content.Texts.Bind(Dialogue.ItemActionText.Menu,"follow_layout").Value,
                ()=>app.FollowStorageLayout.ConfiguredValue,enabled=>
                {
                    if (!app.FollowStorageLayout.SetValue(enabled)) return;
                    app.SaveSettings();
                    if (run!=null) run.Shop.FollowStorageLayout=enabled;
                });
            settingsBridge = new VanillaSettingsBridge(installed, () => app?.SaveSettings());
            settingsBridge.Register();
            VanillaOptionHints.ActiveBridge = settingsBridge;
            menu.BindNewGame(() => { if (!transitioning && app.Host.Active is MainMenuScene home) home.OpenNewGame(); });
            menu.BindLoadGame(() => { if (!transitioning && app.Host.Active is MainMenuScene home) home.Windows.Open(MainMenuScene.LoadGameWindowId); });
        }
        catch (Exception error) { Debug.LogException(error); ReleaseView(); }
    }


    private void Begin(NewGameRequest request, Guid slot, Guid revision)
    {
        if (transitioning || run != null) return;
        transitioning = true;
        StartCoroutine(EnterShop(request, slot, revision));
    }

    private IEnumerator EnterShop(NewGameRequest request, Guid slot, Guid revision)
    {
        fade = Presentation.WindowUI.Canvas(app.transform, "Menu transition").GetComponent<Image>();
        fade.GetComponent<Canvas>().sortingOrder = short.MaxValue;
        fade.raycastTarget = true;
        fade.canvasRenderer.cullTransparentMesh = false;
        yield return Fade(0, 1);
        AsyncOperation load = null;
        Exception failure = null;
        try
        {
            ShopSession CreateShop(GameRun created)
            {
                var shop = ShopSession.ForRun(created, content, ShopSession.StoreScene,
                    storageWidth: created.Player.Inventory?.Width ?? 0, storageHeight: created.Player.Inventory?.Height ?? 10);
                shop.Localize = inventory.TranslateVanillaOrMod;
                return shop;
            }
            run = request == null ? GameRun.Restore(saves.Load(slot, revision), content, CreateShop) :
                GameRun.Create(request, content, CreateShop);
            activeSlot = slot;
            run.Mount(app.Host.Runtime);
            run.Shop.Mount(app.Host.Runtime);
            app.Host.BeginLoading(ShopSession.StoreScene);
            app.Host.Close();
            load = inventory.Load();
        }
        catch (Exception error)
        {
            failure = error;
            Debug.LogException(error);
        }
        if (load != null)
        {
            yield return load;
            try
            {
                inventory.Attach(app.gameObject);
                app.Open(content.Scenes.Get(ShopSession.StoreScene));
                if (request != null)
                {
                    Save();
                    PlayerPrefs.SetInt(StartedKey, 1);
                    PlayerPrefs.Save();
                }
            }
            catch (Exception error) { failure = error; Debug.LogException(error); }
        }
        if (failure != null || load == null)
        {
            yield return ReturnToMenu();
            ClearFade();
            MainMenuUIController.Instance?.confirmPanelUIManager.OpenPanel(menu.Resources.UiText("run_open_failed"),
                null, null, hideNoButton: true);
        }
        else
        {
            yield return Fade(1, 0);
            ClearFade();
            transitioning = false;
        }
    }

    private IEnumerator Fade(float from, float to)
    {
        float elapsed = 0;
        var color = new Color32(41, 34, 52, 255);
        while (fade != null && elapsed < .2f)
        {
            fade.color = new Color32(color.r, color.g, color.b, (byte)(255 * Mathf.Lerp(from, to, elapsed / .2f)));
            yield return null;
            elapsed += Time.unscaledDeltaTime;
        }
        if (fade != null) fade.color = new Color32(color.r, color.g, color.b, (byte)(255 * to));
        yield return null;
    }

    private void ClearFade()
    {
        if (fade != null) { fade.gameObject.SetActive(false); Destroy(fade.gameObject); fade = null; }
    }

    private static SaveEnvironment CurrentSaveEnvironment()
    {
        string frameworkVersion = "";
        List<SavedModEntry> mods = null;
        if (ModLoader.Mods != null)
        {
            mods = new List<SavedModEntry>();
            foreach (var mod in ModLoader.Mods)
            {
                if (mod == null || !mod.IsEnabled || !string.IsNullOrEmpty(mod.LoadError) || mod.Manifest == null || string.IsNullOrWhiteSpace(mod.Manifest.ID))
                    continue;
                if (string.Equals(mod.Manifest.ID, InstalledGameContent.ModId, StringComparison.OrdinalIgnoreCase))
                {
                    frameworkVersion = mod.Manifest.ModVersion ?? "";
                    continue;
                }
                mods.Add(new SavedModEntry(mod.Manifest.ID, mod.Manifest.Name, mod.Manifest.ModVersion));
            }
        }
        return new SaveEnvironment(PlayerStore.VERSION, frameworkVersion, mods);
    }

    private void Save()
    {
        var env = CurrentSaveEnvironment();
        saves.Save(activeSlot, run, env.GameVersion, LocHelper.GetCurrentLocaleCode(), EmporiumOption.SaveHistoryDays,
            env.FrameworkVersion, env.Mods);
    }

    private void Leave()
    {
        if (transitioning) return;
        transitioning = true;
        StartCoroutine(ReturnToMenu());
    }

    private IEnumerator ReturnToMenu()
    {
        AsyncOperation unload = null;
        try
        {
            try
            {
                app.Host.BeginLoading(UnitySceneApplication.MainMenuId);
                app.Host.Close();
            }
            finally { ReleaseRun(); }
            unload = inventory.Return(app.gameObject);
        }
        catch (Exception error) { Debug.LogException(error); }
        if (unload != null) yield return unload;
        try { app.OpenMainMenu(); menu.RefreshActions(); }
        finally { transitioning = false; }
    }

    private void Update() => VanillaOptionHints.RefreshOpenModConfigWindows();

    private void ReleaseView()
    {
        if (ReferenceEquals(VanillaOptionHints.ActiveBridge, settingsBridge))
            VanillaOptionHints.ActiveBridge = null;
        settingsBridge?.Dispose();
        settingsBridge = null;
        ModHelper.RemoveGameOption("probablyoverhaul","inventory_follow_layout");
        ClearFade();
        menuScene = default;
        transitioning = false;
        try
        {
            if (app != null) app.CloseApplication();
        }
        finally
        {
            ReleaseRun();
            if (app != null && inventory != null) inventory.Return(app.gameObject);
            inventory?.Dispose();
            inventory = null;
            menu?.Dispose();
            menu = null;
            if (app != null) Destroy(app.gameObject);
            app = null;
        }
    }

    internal void StopHosting()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneUnloaded -= SceneUnloaded;
        StopAllCoroutines();
        ReleaseView();
    }

    private void ReleaseRun()
    {
        var closing = run;
        run = null;
        closing?.Dispose();
    }
}
