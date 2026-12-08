using System;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>Borrows presentation resources from the menu scene loaded by Unity.</summary>
internal sealed class VanillaMenuPresentation : IDisposable
{
    private readonly GameObject controls;
    private readonly bool wasActive;
    private readonly AudioSource theme;
    private readonly bool themeWasEnabled, themeWasPlaying;
    private readonly bool originalLoadInteractable;

    internal MenuResources Resources { get; }
    internal EventSystem Input { get; }
    internal Button NewGame { get; }
    internal Button LoadGame { get; }
    private Button.ButtonClickedEvent previousNewGame;
    private Button.ButtonClickedEvent frameworkNewGame;

    internal void BindNewGame(Action open)
    {
        if (frameworkNewGame != null) throw new InvalidOperationException("New game is already bound.");
        previousNewGame = NewGame.onClick;
        frameworkNewGame = new Button.ButtonClickedEvent();
        frameworkNewGame.AddListener(() => { NewGameUIElements.PlayClick(); open(); });
        NewGame.onClick = frameworkNewGame;
    }

    private Button.ButtonClickedEvent previousLoad, frameworkLoad;
    internal void BindLoadGame(Action open)
    {
        previousLoad = LoadGame.onClick;
        frameworkLoad = new Button.ButtonClickedEvent();
        frameworkLoad.AddListener(() => { NewGameUIElements.PlayClick(); open(); });
        LoadGame.onClick = frameworkLoad;
        RefreshActions();
    }

    internal VanillaMenuPresentation(MainMenuUIController menu)
    {
        var scene = menu.gameObject.scene;
        var canvas = menu.versionTMP != null ? menu.versionTMP.GetComponentInParent<Canvas>(true) : null;
        if (canvas == null || canvas.rootCanvas.gameObject.scene != scene)
            throw new InvalidOperationException("The installed main menu has no scene-owned controls canvas.");
        controls = canvas.rootCanvas.gameObject;
        wasActive = controls.activeSelf;
        NewGame = FindButton(menu, nameof(MainMenuUIController.OnNewGameClick));
        LoadGame = FindButton(menu, nameof(MainMenuUIController.OnLoadGameClick));
        originalLoadInteractable = LoadGame.interactable;
        Input = EventSystem.current;
        if (Input == null || Input.gameObject.scene != scene || Input.transform.IsChildOf(controls.transform))
            throw new InvalidOperationException("The installed main menu has no independent scene input.");

        var fallbackFont = menu.versionTMP.font != null ? menu.versionTMP.font : TMP_Settings.defaultFontAsset;
        TMP_FontAsset CurrentFont()
        {
            var fonts = FontLoader.Instance;
            var locale = LocalizationSettings.SelectedLocale;
            return fonts && locale ? fonts.GetFontByRole(FontLoader.FontRole.Noto_Sans, locale) ?? fallbackFont : fallbackFont;
        }
        var font = CurrentFont();
        var logo = menu.logolessSprite != null ? menu.logolessSprite : menu.logoSprite;
        Resources = new MenuResources(font, logo, true)
        {
            ResolveFont = CurrentFont,
            InstalledRoot = (RectTransform)controls.transform,
            WindowLayer = () => CustomUIManager.Instance.GetLayerRoot("menu"),
            InstalledNewGame = NewGame,
            OpenInstalledSettings = () => VanillaOptionHints.Open(GameOptionUIManager.Instance),
            RefreshInstalledActions = RefreshActions,
            LoadingBackdrop = menu.blackscreen != null ? menu.blackscreen.sprite : null,
            LoadingWindow = RenderHandler.TryLoadFromAtlas("Window/elements_outer", "background_fill"),
            LoadingProgressFrame = MachineryStyle.ProgressFrame,
            LoadingProgressColor = MachineryStyle.PROGRESS_FILL
        };
        var click = menu.audioSource;
        if (click != null && click.clip != null)
            Resources.Sounds[Gameplay.GameAudio.Click] = new Audio.AudioCue(click.clip, click.volume, click.pitch, false, click.outputAudioMixerGroup);
        theme = menu.themeSource;
        if (theme != null && theme.clip != null)
        {
            themeWasEnabled = theme.enabled; themeWasPlaying = theme.isPlaying;
            Resources.Sounds[Gameplay.GameAudio.Menu] = new Audio.AudioCue(theme.clip, theme.volume, theme.pitch, theme.loop,
                theme.outputAudioMixerGroup, () => EmporiumOption.Instance.musicVolume);
            theme.enabled = false;
        }
    }

    private Button FindButton(MainMenuUIController menu, string action)
    {
        foreach (var button in controls.GetComponentsInChildren<Button>(true))
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                if (button.onClick.GetPersistentTarget(i) == menu && button.onClick.GetPersistentMethodName(i) == action)
                    return button;
        throw new InvalidOperationException("No installed menu button invokes " + action + ".");
    }

    internal void RefreshActions()
    {
        if (frameworkLoad != null) LoadGame.interactable = true;
    }

    public void Dispose()
    {
        if (frameworkNewGame != null && NewGame != null && ReferenceEquals(NewGame.onClick, frameworkNewGame)) NewGame.onClick = previousNewGame;
        if (LoadGame != null)
        {
            if (frameworkLoad != null && ReferenceEquals(LoadGame.onClick, frameworkLoad)) LoadGame.onClick = previousLoad;
            LoadGame.interactable = originalLoadInteractable;
        }
        if (controls != null && controls.scene.isLoaded) controls.SetActive(wasActive);
        if (theme != null && themeWasEnabled)
        {
            theme.enabled = true;
            if (themeWasPlaying && theme.isActiveAndEnabled && !theme.isPlaying) theme.Play();
        }
    }
}
