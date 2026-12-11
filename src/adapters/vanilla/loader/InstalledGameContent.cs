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
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>Content service for an ordinary game Mod. Its native directory operations run on the game thread.</summary>
public sealed class InstalledGameContent
{
    public const string ModId = "tinyblack.probablyoverhaul";
    public const string ServiceKey = "content";
    private readonly EventBus events;
    private readonly HashSet<ContentMod> packaged = new();
    private readonly ContentRegistration catalog;
    private readonly VanillaAssets assets;
    public I18n.I18n Texts => catalog.Texts;
    private readonly VanillaLocalizationSource gameLanguages;
    internal InstalledGameContent(Action<Exception> reportError)
    {
        events = new EventBus(reportError);
        events.Subscribe<Shop.MissingLootContent>(missing =>
            Debug.LogWarning($"[ProbablyOverhaul] {missing.Table.FullId}: missing item definitions, draws for these items are empty: {string.Join(", ",missing.Items)}"));
        assets = new VanillaAssets(reportError);
        catalog = new ContentRegistration(new ItemRegistry(), events, new AssetCatalog(assets));
        gameLanguages = new VanillaLocalizationSource(catalog.Texts, catalog.Items, catalog.Categories, catalog.Assets);
        Register(new BaseGameContent(plan =>
        {
            MainMenuContent.Configure(plan);
            VanillaRuinedMachineLayouts.Configure(plan, reportError);
            plan.OnRegister(BuiltInFlows.Items, static (_, results) =>
                results.Get(BuiltInFlows.GunModPlacements).AttachEnvironment(new VanillaGunModSourceAdapter()));
            plan.OnRegister(BuiltInFlows.Customers, writer =>
                writer.OnShopCreated(shop => shop.Set<ICounterBarterDelivery>(new VanillaBarterDelivery())));
        }, BindOpeningText, catalog.Assets));
    }

    private TextRef BindOpeningText(ResourceId id, string field, string key, string fallback)
    {
        if (NativeItemTextFields.OpeningTable(id.Kind,key) is string table)
            return gameLanguages.BindVanilla(id, field, table, key, fallback);
        return Texts.ForSource(id.Source).Bind(id, field, fallback);
    }

    public Audio.AudioSystem AudioSystem { get; internal set; }
    public bool IsReady => catalog.Runtime.IsActive;
    public ContentRegistration Framework => IsReady ? catalog : throw new InvalidOperationException("Framework content has not been published.");

    /// <summary>Contribute from IMod.OnEnable with ProbablyOverhaul as a prerequisite.</summary>
    public void Register(ContentMod content) => catalog.Runtime.Register(content);

    internal bool TryGetModId(ContentMod module, string source, out string modId)
    {
        if (assets.TryGetModIdForModule(module, out modId)) return true;
        return assets.TryGetModIdForSource(source, out modId);
    }

    /// <summary>Associate a framework source with its installed package when the source differs from its native ID.</summary>
    public void Register(ContentMod content, ModManifest manifest)
    {
        if (manifest == null) throw new ArgumentNullException(nameof(manifest));
        catalog.Runtime.RequireOpen();
        if (content == null) throw new ArgumentNullException(nameof(content));
        assets.BindModule(content, manifest.ID);
        assets.BindContributor(content.Source, manifest.ID);
        packaged.Add(content);
        catalog.Runtime.Register(content);
    }

    internal void BeginLoad()
    {
        try
        {
            catalog.BeginRegistration(() =>
            {
                const string key = UnitySceneApplication.SettingsKey;
                return PlayerPrefs.HasKey(key) ? JObject.Parse(PlayerPrefs.GetString(key)) : null;
            }, packaged.Contains, mods => assets.Index(Texts, mods));
        }
        finally { packaged.Clear(); }
    }

    internal Func<bool> BindActivation(Action startHosting, Action stopHosting)
    {
        Action applySettings = ApplyPublishedContent;
        return () => catalog.Runtime.TryActivate(applySettings, startHosting, stopHosting);
    }

    private void ApplyPublishedContent()
    {
        catalog.Settings.EnsureStartupApplied();
        gameLanguages.FollowGameLocale();
    }

    internal void Stop()
    {
        try { gameLanguages.Dispose(); }
        finally
        {
            try { catalog.Runtime.Dispose(); }
            finally { packaged.Clear(); events.Dispose(); }
        }
    }
}
