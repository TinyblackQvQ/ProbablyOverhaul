using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Gameplay;
using UnityEngine.SceneManagement;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace ProbablyOverhaul.Unity;

/// <summary>Imports the installed game's Unity localization tables into the new content catalog.</summary>
public sealed class VanillaLocalizationSource : IDisposable
{
    private readonly I18n.I18n texts;
    private readonly IItemRegistry frameworkItems;
    private readonly AssetCatalog assets;
    private readonly bool ownsAssets;
    private NativeItemTextFields itemFields;
    private readonly CategoryRegistry categories;
    private NativeItemTextFields Fields => itemFields ??= new NativeItemTextFields(assets, categories);
    private readonly Func<string, bool> hasItem;
    private readonly HashSet<string> itemIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> ready = new HashSet<string>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> remaining = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly Dictionary<(string table, string key), List<(string source, TextRef text)>> vanillaBindings =
        new Dictionary<(string, string), List<(string, TextRef)>>();
    private readonly HashSet<string> inputLocales = new HashSet<string>(StringComparer.Ordinal);
    private AsyncOperationHandle<LocalizationSettings> initialization;
    private bool following;
    private int lifetime;
    private string requestedLocale, publishedLocale;

    public VanillaLocalizationSource(I18n.I18n texts) : this(texts, null, null, GameDataFiles.Standalone()) => ownsAssets = true;

    internal VanillaLocalizationSource(I18n.I18n texts, IItemRegistry frameworkItems, CategoryRegistry categories, AssetCatalog assets)
    {
        this.texts = texts ?? throw new ArgumentNullException(nameof(texts));
        this.frameworkItems = frameworkItems;
        this.categories = categories;
        this.assets = assets;
        hasItem = HasItem;
    }

    internal static Func<string, string> BindShopUi(I18n.I18n texts)
    {
        var id = new ResourceId(ResourceId.VanillaSource, "interface", "shop");
        var catalog = texts.ForSource(id.Source);
        var labels = new Dictionary<string, TextRef>(StringComparer.Ordinal);
        return field =>
        {
            if (!labels.TryGetValue(field, out var label))
                labels.Add(field, label = catalog.Bind(id, field, field));
            return label.Value;
        };
    }

    /// <summary>Begin following Unity's active locale from the main-thread host.</summary>
    public void FollowGameLocale()
    {
        if (following) return;
        if (frameworkItems == null)
        {
            RefreshDirectory();
            SceneManager.sceneLoaded += DirectoryLoaded;
        }
        following = true;
        LocalizationSettings.SelectedLocaleChanged += LocaleChanged;
        initialization = LocalizationSettings.InitializationOperation;
        if (initialization.IsDone) Initialized(initialization);
        else initialization.Completed += Initialized;
    }

    private void DirectoryLoaded(Scene scene, LoadSceneMode mode) => RefreshDirectory();

    private void RefreshDirectory()
    {
        var catalog = texts.ForSource(ResourceId.VanillaSource);
        bool changed = false;
        foreach (string id in DirectoryMaster.GetIdentifierList<global::GameItem>())
        {
            if (!itemIds.Add(id) || inputLocales.Count == 0) continue;
            foreach (string suffix in ItemSuffixes)
            {
                string input = "item_" + id + "_" + suffix;
                string target = CanonicalKey("Item", input);
                foreach (string locale in inputLocales)
                    changed |= catalog.CopyEntry(locale, NativeItemTextFields.RawKey("Item", input), target);
            }
        }
        if (changed) texts.Publish();
    }

    private static readonly string[] ItemSuffixes = { "name", "desc", "flavor" };

    private bool HasItem(string id)
    {
        if (itemIds.Contains(id)) return true;
        if (frameworkItems == null || string.IsNullOrWhiteSpace(id) || id.Contains(":") || !frameworkItems.TryGet(new ResourceId("ps", "item", id), out _)) return false;
        itemIds.Add(id);
        return true;
    }

    /// <summary>Bind a resource field to a specific installed table entry.</summary>
    public TextRef BindVanilla(ResourceId resource, string field, string table, string key) => BindVanilla(resource, field, table, key, null);

    public TextRef BindVanilla(ResourceId resource, string field, string table, string key, string fallback)
    {
        var text = texts.ForSource(resource.Source).Bind(resource, field, fallback);
        string canonical = CanonicalKey(table, key);
        if (resource.Source == ResourceId.VanillaSource && canonical == text.LocalKey) return text;
        var input = (table, key);
        if (!vanillaBindings.TryGetValue(input, out var bindings))
            vanillaBindings.Add(input, bindings = new List<(string, TextRef)>());
        bindings.Add((resource.Source, text));
        string rawKey = NativeItemTextFields.RawKey(table, key);
        foreach (string locale in inputLocales)
            if (texts.ForSource(ResourceId.VanillaSource).TryGetExact(locale, rawKey, out var value))
                texts.ForSource(resource.Source).Register(locale, new[] { new KeyValuePair<string, string>(text.LocalKey, value) });
        return text;
    }

    private void Initialized(AsyncOperationHandle<LocalizationSettings> operation)
    {
        if (following && operation.Status == AsyncOperationStatus.Succeeded) LocaleChanged(LocalizationSettings.SelectedLocale);
    }

    private void LocaleChanged(Locale locale)
    {
        if (locale == null) return;
        requestedLocale = I18n.I18n.NormalizeLocale(locale.Identifier.Code);
        RequestLocale(texts.DefaultLocale);
        RequestLocale(requestedLocale);
        PublishReadyLocale();
    }

    private void RequestLocale(string code)
    {
        if (ready.Contains(code) || remaining.ContainsKey(code)) return;
        var locale = LocalizationSettings.AvailableLocales.Locales.Find(value => I18n.I18n.NormalizeLocale(value.Identifier.Code) == code);
        if (locale == null)
        {
            GameDataFiles.ImportUiText(code, assets, texts.ForSource(ResourceId.VanillaSource));
            ready.Add(code);
            return;
        }
        int generation = lifetime;
        remaining.Add(code, 1);
        var operation = LocalizationSettings.StringDatabase.GetAllTables(locale);
        void Loaded(AsyncOperationHandle<IList<StringTable>> result)
        {
            if (!following || lifetime != generation) return;
            remaining.Remove(code);
            if (result.Status != AsyncOperationStatus.Succeeded || result.Result == null)
            {
                UnityEngine.Debug.LogError("ProbablyOverhaul could not import language tables for " + code + ": " + result.OperationException);
                return;
            }
            foreach (var table in result.Result)
                if (table != null) ImportTable(code, table.TableCollectionName,
                    table.Values.Select(entry => new KeyValuePair<string, string>(entry.Key, entry.Value)));
            ImportItemFields(code, result.Result);
            GameDataFiles.ImportUiText(code, assets, texts.ForSource(ResourceId.VanillaSource));
            ready.Add(code);
            PublishReadyLocale();
        }
        if (operation.IsDone) Loaded(operation); else operation.Completed += Loaded;
    }

    internal string CanonicalKey(string table, string key) => Fields.CanonicalKey(table, key, hasItem);

    private static string ImportedText(string table, string value) =>
        value != null && table is ("Dialogue" or "PhoneDialogue") ? DialogueMarkup.Translate(value) : value;

    private void ImportItemFields(string code, IList<StringTable> tables)
    {
        var byName = new Dictionary<string, StringTable>(StringComparer.Ordinal);
        foreach (var table in tables) if (table != null) byName[table.TableCollectionName] = table;
        string Read(string tableName, string key, object[] arguments)
        {
            if (!byName.TryGetValue(tableName, out var table) || table.GetEntry(key) is not StringTableEntry entry) return null;
            string value = entry.Value;
            if (arguments.Length != 0)
            {
                try { value = entry.GetLocalizedString(arguments) ?? value; }
                catch (FormatException error)
                {
                    UnityEngine.Debug.LogWarning($"Invalid {code} translation in {tableName}/{key}: {error.Message}");
                }
            }
            return value;
        }
        PublishFields(code, Read);
    }

    internal void PublishFields(string locale, Func<string, string, object[], string> read) =>
        texts.ForSource(ResourceId.VanillaSource).Register(locale,
            Fields.Project((table, key, args) => ImportedText(table, read(table, key, args))));

    internal void ImportTable(string locale, string tableName, IEnumerable<KeyValuePair<string, string>> rows)
    {
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        var bound = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        inputLocales.Add(locale);
        foreach (var entry in rows)
        {
            if (entry.Value == null) continue;
            string value = ImportedText(tableName, entry.Value);
            Fields.ImportEntry(entries, tableName, entry.Key, value, hasItem);
            if (vanillaBindings.TryGetValue((tableName, entry.Key), out var bindings))
                foreach (var binding in bindings)
                {
                    if (!bound.TryGetValue(binding.source, out var targets))
                        bound.Add(binding.source, targets = new Dictionary<string, string>(StringComparer.Ordinal));
                    targets[binding.text.LocalKey] = value;
                }
        }
        texts.ForSource(ResourceId.VanillaSource).Register(locale, entries);
        foreach (var source in bound) texts.ForSource(source.Key).Register(locale, source.Value);
    }

    private void PublishReadyLocale()
    {
        if (requestedLocale == null || publishedLocale == requestedLocale || !ready.Contains(texts.DefaultLocale) || !ready.Contains(requestedLocale)) return;
        publishedLocale = requestedLocale;
        if (!texts.SetLocale(requestedLocale)) texts.Publish();
    }

    public void Dispose()
    {
        if (following)
        {
            following = false;
            if (frameworkItems == null) SceneManager.sceneLoaded -= DirectoryLoaded;
            LocalizationSettings.SelectedLocaleChanged -= LocaleChanged;
            if (initialization.IsValid()) initialization.Completed -= Initialized;
        }
        lifetime++;
        itemIds.Clear();
        ready.Clear();
        remaining.Clear();
        vanillaBindings.Clear();
        inputLocales.Clear();
        itemFields = null;
        if (ownsAssets) assets.Dispose();
        requestedLocale = publishedLocale = null;
    }
}
