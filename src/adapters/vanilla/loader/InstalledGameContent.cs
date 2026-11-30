using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Unity;
using Newtonsoft.Json.Linq;
using UnityEngine;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.I18n;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>Content service for an ordinary game Mod. Its native directory operations run on the game thread.</summary>
public sealed class InstalledGameContent
{
    public const string ModId = "tinyblack.probablyoverhaul";
    public const string ServiceKey = "content";
    private readonly int gameThread = Environment.CurrentManagedThreadId;
    private readonly EventBus events;
    private readonly List<ContentMod> contributions = new();
    private readonly HashSet<ContentMod> packaged = new();
    private readonly ContentRegistration catalog;
    private readonly VanillaAssets assets;
    public I18n.I18n Texts => catalog.Texts;
    private readonly VanillaLocalizationSource gameLanguages;
    private readonly List<(TextRef Text, string Table, string Key, string Fallback)> openingLabels = new();
    private bool registrationClosed, stopped;
    private ContentRegistration framework;
    internal InstalledGameContent(Action<Exception> reportError)
    {
        events = new EventBus(reportError);
        events.Subscribe<Shop.MissingLootContent>(missing =>
            Debug.LogWarning($"[ProbablyOverhaul] {missing.Table.FullId}: missing item definitions, draws for these items are empty: {string.Join(", ",missing.Items)}"));
        assets = new VanillaAssets(reportError);
        assets.BindContributor(ResourceId.VanillaSource, ModId);
        catalog = new ContentRegistration(new ItemRegistry(), events, new AssetCatalog(assets));
        gameLanguages = new VanillaLocalizationSource(catalog.Texts, catalog.Items);
        contributions.Add(new BaseGameContent(MainMenuContent.Configure, BindOpeningText));
    }

    private TextRef BindOpeningText(ResourceId id, string field, string key, string fallback)
    {
        if (key != "contents" && id.Kind != "tooltip")
        {
            string table = id.Kind switch { "module_affix" or "label" or "machine" => "Mechanic", "perk" => "PerkTable", "difficulty" => "MainMenu", "item" => "Item", "mentor_note" => "UI", _ => "NewGame" };
            return gameLanguages.BindVanilla(id, field, table, key, fallback);
        }
        var text = Texts.ForSource(id.Source).Bind(id, field, fallback);
        openingLabels.Add((text, "Mod", key, fallback));
        return text;
    }

    private void RefreshModText(Locale locale)
    {
        if (locale == null) return;
        var entries = new List<KeyValuePair<string,string>>(openingLabels.Count);
        foreach (var label in openingLabels)
            entries.Add(new(label.Text.LocalKey, ModHelper.GetLocalized(ModId, label.Key) ?? label.Fallback));
        Texts.ForSource(ResourceId.VanillaSource).Register(locale.Identifier.Code, entries);
    }

    public Audio.AudioSystem AudioSystem { get; internal set; }
    public bool IsReady => framework != null;
    public ContentRegistration Framework => framework ?? throw new InvalidOperationException("Framework content has not been published.");

    /// <summary>Contribute from IMod.OnEnable with ProbablyOverhaul as a prerequisite.</summary>
    public void Register(ContentMod content)
    {
        RequireGameThread();
        if (registrationClosed) throw new InvalidOperationException("Framework content registration has closed.");
        contributions.Add(content ?? throw new ArgumentNullException(nameof(content)));
    }

    /// <summary>Associate a framework source with its installed package when the source differs from its native ID.</summary>
    public void Register(ContentMod content, ModManifest manifest)
    {
        if (manifest == null) throw new ArgumentNullException(nameof(manifest));
        RequireGameThread();
        if (registrationClosed) throw new InvalidOperationException("Framework content registration has closed.");
        if (content == null) throw new ArgumentNullException(nameof(content));
        assets.BindContributor(content.Source, manifest.ID);
        packaged.Add(content);
        contributions.Add(content);
    }

    internal void BeginLoad()
    {
        RequireGameThread();
        if (registrationClosed) throw new InvalidOperationException("Framework content registration has closed.");
        registrationClosed = true;
        try
        {
            var content = catalog;
            const string key = UnitySceneApplication.SettingsKey;
            assets.Index(Texts);
            VanillaItemRegistration.BatchNamespaces = assets.Ids;
            try { content.BeginLoad(contributions, PlayerPrefs.HasKey(key) ? JObject.Parse(PlayerPrefs.GetString(key)) : null, packaged.Contains); }
            finally { VanillaItemRegistration.BatchNamespaces = null; }
        }
        finally { contributions.Clear(); packaged.Clear(); }
    }

    internal bool TryPublish()
    {
        RequireGameThread();
        if (!catalog.TryPublish()) return false;
        catalog.Settings.EnsureStartupApplied();
        RefreshModText(LocalizationSettings.SelectedLocale);
        gameLanguages.FollowGameLocale();
        LocalizationSettings.SelectedLocaleChanged += RefreshModText;
        framework = catalog;
        return true;
    }

    public bool TryGetItem(ResourceId id, out VanillaItemReference item)
    {
        RequireGameThread();
        return VanillaItemCatalog.TryGetRegistrations(Framework.Items, id, out item);
    }

    public IReadOnlyList<string> GetNativeItemIds()
    {
        RequireGameThread();
        return VanillaItemCatalog.GetNativeIdentifiers();
    }

    public bool TryGetNativeItem(string key, out VanillaItemReference item)
    {
        RequireGameThread();
        return VanillaItemCatalog.TryGetNative(key, out item);
    }

    private void RequireGameThread()
    {
        if (Environment.CurrentManagedThreadId != gameThread) throw new InvalidOperationException("Use the content service on the game thread.");
        if (stopped) throw new ObjectDisposedException(nameof(InstalledGameContent));
    }

    internal void Stop()
    {
        LocalizationSettings.SelectedLocaleChanged -= RefreshModText;
        gameLanguages.Dispose();
        catalog.Assets.Dispose();
        Texts.Dispose();
        openingLabels.Clear();
        stopped = true;
        framework = null;
        contributions.Clear(); packaged.Clear();
        events.Dispose();
    }
}
