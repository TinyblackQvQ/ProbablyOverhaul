using ProbablyOverhaul.Settings;
using System;
using ProbablyOverhaul.Adapters.Vanilla.Settings;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Items;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProbablyOverhaul.SettingsPrototype;

public sealed class SettingsPrototypeMod : IMod
{
    internal const string Argument = "-probablyoverhaul-settings";
    private const string LogTag = "[ProbablyOverhaul.Settings]";
    private static SettingsPrototypeMod active;
    private ModManifest manifest;
    private Harmony harmony;
    private EventBus events;
    private MenuSettingsContent menu;
    private OptionSettingsContent legacy;
    private CustomUIWindow window;
    private int menuScene;
    private bool demoValue;
    private int demoWrites;

    public void Init(ModManifest value) => manifest = value;

    public void OnEnable()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), Argument) < 0) return;
        try
        {
            menu = new MenuSettingsContent();
            legacy = LegacyOptionContent.Collect(manifest.ID, RegisterExample);
            events = new EventBus(Debug.LogException);
            var content = new ContentRegistration(new ItemRegistry(), events);
            content.Load(new ContentMod[] { menu, legacy });
            if (legacy.Sections.Count != 1 || legacy.Sections[0].Group.Settings.Count != 1)
                throw new InvalidOperationException("The legacy fixture did not register its group and toggle in Core.");
            harmony = new Harmony("probablyoverhaul.prototype.settings");
            active = this;
            harmony.Patch(AccessTools.Method(typeof(GameOptionUIManager), nameof(GameOptionUIManager.OpenUI)),
                prefix: new HarmonyMethod(typeof(SettingsPrototypeMod), nameof(OpenMenuSettings)));
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            Debug.Log($"{LogTag} Master volume and legacy option registered in Core; native menu startup retained.");
        }
        catch
        {
            OnDisable();
            throw;
        }
    }

    private void RegisterExample()
    {
        ModHelper.AddGameOptionSection(manifest.ID, "example", () => "Legacy registration example");
        ModHelper.AddGameOptionToggle(manifest.ID, "example", "sample_toggle", () => "Example toggle",
            () => demoValue, value =>
            {
                demoValue = value;
                demoWrites++;
                Debug.Log($"{LogTag} Legacy setter invoked; value={demoValue}, writes={demoWrites}.");
            });
    }

    private static bool OpenMenuSettings()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.name != "EmporiumMenu") return true;
        active.Open(scene);
        return false;
    }

    private void Open(Scene scene)
    {
        if (window?.IsAlive == true) return;
        var ui = CustomUIManager.Instance;
        var options = EmporiumOption.Instance;
        if (ui == null || options == null)
        {
            Debug.LogError($"{LogTag} Native menu UI services are unavailable.");
            return;
        }

        menuScene = scene.handle;
        var volume = menu.MasterVolume;
        volume.SetValue(Mathf.Clamp01(options.masterVolume));
        var builder = ui.CreateWindow("probablyoverhaul.settings", "ProbablyOverhaul Settings", "menu", ui.optionUIPrefab)
            .SetCloseOnEscape().OnClose(() => window = null);
        builder.BeginScrollFlexible();
        builder.AddLabel(LocHelper.GetLocalizedMainMenu("option_master_volume"));
        builder.AddSlider(0f, 1f, volume.ConfiguredValue, value => volume.SetValue(value));
        foreach (var section in legacy.Sections)
        {
            builder.AddHeader(section.Label());
            foreach (var toggle in section.Toggles)
            {
                toggle.BeginEdit();
                builder.AddToggle(toggle.Label(), toggle.Value.ConfiguredValue, value => toggle.Value.SetValue(value));
                if (toggle.Tooltip != null) builder.AddLabel(toggle.Tooltip());
            }
        }
        builder.End();
        builder.BeginRow(12f, TextAnchor.MiddleCenter).AddFlexibleSpace();
        builder.AddButton(LocHelper.GetLocalizedMainMenu("option_apply"), () => Apply(options));
        builder.AddButton("Cancel", Close);
        builder.AddFlexibleSpace().End();
        window = builder.Show();
        Debug.Log($"{LogTag} Opened in Unity scene {scene.name} ({scene.handle}); masterVolume={options.masterVolume:R}, legacy={demoValue}.");
    }

    private void Apply(EmporiumOption options)
    {
        float value = menu.MasterVolume.ConfiguredValue;
        // Keep the original settings storage and the audio effect. Commit storage before changing the live value.
        if (value != options.masterVolume)
        {
            ES3.Save("masterVolume", value);
            options.masterVolume = value;
            AudioListener.volume = value;
        }
        foreach (var section in legacy.Sections)
            foreach (var toggle in section.Toggles) toggle.Apply();
        Debug.Log($"{LogTag} Applied masterVolume={options.masterVolume:R}, listener={AudioListener.volume:R}, legacy={demoValue}.");
        Close();
    }

    private void Close()
    {
        window?.Close();
        window = null;
    }

    private void OnSceneUnloaded(Scene scene)
    {
        if (scene.handle == menuScene) Close();
    }

    public void OnDisable()
    {
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        harmony?.UnpatchAll(harmony.Id);
        harmony = null;
        if (active == this) active = null;
        Close();
        events?.Dispose();
        events = null;
        menu = null;
        legacy = null;
    }
}
