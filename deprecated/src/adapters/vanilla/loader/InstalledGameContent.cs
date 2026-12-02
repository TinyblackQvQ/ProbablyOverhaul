using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Unity;
using Newtonsoft.Json.Linq;
using UnityEngine;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.I18n;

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
    internal VanillaItemTargets ItemTargets { get; }
    public I18n.I18n Texts => catalog.Texts;
    private readonly VanillaLocalizationSource gameLanguages;
    private bool registrationClosed, stopped;
    private ContentRegistration framework;
    internal InstalledGameContent(Action<Exception> reportError)
    {
        events = new EventBus(reportError);
        events.Subscribe<Shop.MissingLootContent>(missing =>
            Debug.LogWarning($"[ProbablyOverhaul] {missing.Table.FullId}: missing item definitions, draws for these items are empty: {string.Join(", ",missing.Items)}"));
        assets = new VanillaAssets(reportError);
        catalog = new ContentRegistration(new ItemRegistry(), events, new AssetCatalog(assets));
        ItemTargets = new VanillaItemTargets(catalog.Categories);
        gameLanguages = new VanillaLocalizationSource(catalog.Texts, catalog.Items, catalog.Categories, catalog.Assets);
        contributions.Add(new BaseGameContent(MainMenuContent.Configure, BindOpeningText, catalog.Assets));
    }

    private TextRef BindOpeningText(ResourceId id, string field, string key, string fallback)
    {
        if (NativeItemTextFields.OpeningTable(id.Kind,key) is string table)
            return gameLanguages.BindVanilla(id, field, table, key, fallback);
        return Texts.ForSource(id.Source).Bind(id, field, fallback);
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
            VanillaItemRegistration.BatchBehaviors = new VanillaItemBehaviorImport(ItemTargets, content.Chemistry);
            try { content.BeginLoad(contributions, PlayerPrefs.HasKey(key) ? JObject.Parse(PlayerPrefs.GetString(key)) : null, packaged.Contains); }
            finally { VanillaItemRegistration.BatchNamespaces = null; VanillaItemRegistration.BatchBehaviors = null; }
        }
        finally { contributions.Clear(); packaged.Clear(); }
    }

    internal bool TryPublish()
    {
        RequireGameThread();
        if (!catalog.TryPublish()) return false;
        if (VanillaItemTooltip.HasSubscribers) ItemTargets.Install();
        catalog.Settings.EnsureStartupApplied();
        gameLanguages.FollowGameLocale();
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

    /// <summary>Obtain an opaque native key's factory after its owner has registered it. Does not run the factory.</summary>
    public bool TryGetNativeFactory(string key, out Func<global::GameItem> factory)
    {
        RequireGameThread();
        return VanillaItemCatalog.TryGetNativeFactory(key, out factory);
    }

    /// <summary>Pass the returned native GameItem to an unchanged REV13 reader on the game thread.
    /// Provides player ownership, container, capacity, temperature and current chemical amount tags. Writes to this
    /// read view do not change PO contents. The view expires when the item or shop is released.</summary>
    public bool TryGetLiquidReadTarget(IGameItem item, out global::GameItem target)
    {
        RequireGameThread();
        target = null;
        return item != null && item.TryGet<ILiquidContainer>(out _) && ItemTargets.TryGet(item, out target);
    }

    /// <summary>Read the mapped category and ownership flags of a live item on the game thread.
    /// A liquid item shares the same view with TryGetLiquidReadTarget.</summary>
    public bool TryGetItemReadTarget(IGameItem item, out global::GameItem target)
    {
        RequireGameThread();
        return ItemTargets.TryGet(item, out target);
    }

    /// <summary>Run one synchronous native operation on two distinct PO containers. Changes to mapped
    /// composition and temperature are submitted together through the containers' public setters.
    /// Writes through retained native references after the callback returns are unsupported.
    /// Native UI, file, inventory and other side effects of the callback are outside this operation.</summary>
    public bool TryEditLiquidTargets(IGameItem first, IGameItem second, Action<global::GameItem, global::GameItem> action)
    {
        RequireGameThread();
        return first != null && second != null && first.TryGet<ILiquidContainer>(out _) &&
            second.TryGet<ILiquidContainer>(out _) && ItemTargets.TryEdit(first, second, action);
    }

    private void RequireGameThread()
    {
        if (Environment.CurrentManagedThreadId != gameThread) throw new InvalidOperationException("Use the content service on the game thread.");
        if (stopped) throw new ObjectDisposedException(nameof(InstalledGameContent));
    }

    internal void Stop()
    {
        ItemTargets.Dispose();
        gameLanguages.Dispose();
        catalog.Assets.Dispose();
        Texts.Dispose();
        stopped = true;
        framework = null;
        contributions.Clear(); packaged.Clear();
        events.Dispose();
    }
}
