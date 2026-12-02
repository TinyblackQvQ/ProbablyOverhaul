using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using NativeItem = global::GameItem;
using Object = UnityEngine.Object;

namespace ProbablyOverhaul.Integration;

internal sealed class TooltipParityCapture : ContentMod
{
    internal const string Argument = "-po-tooltip-parity";
    private readonly InstalledGameContent installed;
    private readonly string modId;
    private bool started, stopped;
    private TooltipParityDriver driver;

    internal TooltipParityCapture(InstalledGameContent installed, string modId) : base("tooltip_parity_check")
    {
        this.installed = installed;
        this.modId = modId;
    }

    public override void ConfigureRegistration(RegistrationPlan plan) =>
        plan.OnPostRegister(BuiltInFlows.Scenes, w => w.Scenes.Get<UnityShopScene>(ShopSession.StoreScene).Extend(scene =>
        {
            if (started || stopped) return;
            started = true;
            var layer = WindowUI.Stretch(scene.WindowRoot, "RunCheck tooltip comparison");
            var group = layer.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0;
            group.interactable = group.blocksRaycasts = false;
            driver = layer.gameObject.AddComponent<TooltipParityDriver>();
            driver.Begin(installed, scene, modId);
        }));

    internal void Stop()
    {
        stopped = true;
        if (driver != null) Object.Destroy(driver.gameObject);
    }
}

internal sealed class TooltipParityDriver : MonoBehaviour
{
    private sealed class Holder : IItemPossessionSource
    {
        internal readonly ItemPossession Title;
        internal Holder(ShopSession shop) => Title = new ItemPossession(shop.Player);
        public ItemPossession GetPossession(IGameItem item) => Title;
    }

    private static readonly int[] Seeds = { 137, 907 };
    // The test seeds last for a single synchronous factory/render call. Never yield with a replacement generator installed.
    private static readonly FieldInfo GameplayRng = typeof(GameplayRandom).GetField("random", BindingFlags.NonPublic | BindingFlags.Static);
    private InstalledGameContent installed;
    private UnityShopScene scene;
    private string modId, file;
    private readonly JObject report = new(), counts = new();
    private readonly JArray rows = new();
    private Holder holder;
    private SlotStorage poSlot;
    private EventBus privateEvents;
    private ShopItemTooltip tooltip;
    private TMP_Text label;
    private bool finished;

    internal void Begin(InstalledGameContent content, UnityShopScene shop, string id)
    {
        installed = content;
        scene = shop;
        modId = id;
        file = "tooltip-parity/" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ", CultureInfo.InvariantCulture) + ".json";
        report["rows"] = rows;
        report["counts"] = counts;
        report["policy"] = "New owned items in private neutral slots; no trade, save or placement in the player's inventories. Two separate default factory draws. A varying default is not a confirmed translation defect. Cosmetic tags and soft line wraps are ignored for comparison. Raw text and custom-widget labels are retained.";
        StartCoroutine(GuardedRun());
    }

    private IEnumerator GuardedRun()
    {
        var capture = Capture();
        while (true)
        {
            bool more;
            try { more = capture.MoveNext(); }
            catch (Exception e) { report["error"] = e.ToString(); Finish("failed"); yield break; }
            if (!more) break;
            yield return capture.Current;
        }
        Finish("complete");
    }

    private IEnumerator Capture()
    {
        yield return null;
        var texts = installed.Texts;
        float until = Time.realtimeSinceStartup + 30f;
        while (I18n.I18n.NormalizeLocale(LocHelper.GetCurrentLocaleCode()) != texts.Locale && Time.realtimeSinceStartup < until)
            yield return null;
        var locale = texts.Locale;
        int revision = texts.Revision, day = scene.Session.Day;
        string nativeLocale = LocHelper.GetCurrentLocaleCode();
        report["nativeLocale"] = nativeLocale;
        report["poLocale"] = locale;
        report["gameVersion"] = Application.version;
        report["nativeAssembly"] = typeof(GameItemElement).Module.ModuleVersionId.ToString();
        report["poAssembly"] = typeof(IGameItem).Module.ModuleVersionId.ToString();
        report["enabledMods"] = new JArray(ModLoader.Mods.Where(m => m.IsEnabled).Select(m => m.Manifest.ID));
        var patched = new JObject();
        foreach (var method in new[] { AccessTools.Method(typeof(GameItemElement), nameof(GameItemElement.GetTooltip)),
            AccessTools.Method(typeof(GameItemElement), "GetTooltipBasic"), AccessTools.Method(typeof(RichTextBuilder), nameof(RichTextBuilder.Build)) })
        {
            var patches = Harmony.GetPatchInfo(method);
            if (patches?.Owners.Count > 0) patched[method.Name] = new JArray(patches.Owners);
        }
        report["nativeTextEntryPatches"] = patched;
        if (patched.Count > 0) throw new InvalidOperationException("The original tooltip entry or text builder has active Harmony patches; a clean REV13 baseline cannot be attributed.");
        report["day"] = day;
        report["nativeDevMode"] = PlayerStore.Instance.devMode;
        report["nativeVisitorPresent"] = OverlayHandler.current?.currentBarterCharacter != null;
        report["poVisitorPresent"] = scene.Session.CurrentVisit != null;
        report["nativeScannerOn"] = PlantGeneticsHelper.IsScannerOn();
        report["nativeActivePermits"] = PlayerStore.Instance.ActivePermits.Count;
        report["nativeActiveEvents"] = StoreStation.Instance.storeEventManager.GetActiveEvents().Count;
        report["contextQualified"] = PlayerStore.Instance.devMode || OverlayHandler.current?.currentBarterCharacter != null ||
            PlantGeneticsHelper.IsScannerOn() || PlayerStore.Instance.ActivePermits.Count != 0 || StoreStation.Instance.storeEventManager.GetActiveEvents().Count != 0;
        report["seeds"] = new JArray(Seeds);
        if (!string.Equals(I18n.I18n.NormalizeLocale(nativeLocale), locale, StringComparison.Ordinal))
            throw new InvalidOperationException("The two active locales differ. Capture once both installed language tables are ready.");
        if (GameplayRng == null) throw new MissingFieldException(typeof(GameplayRandom).FullName, "random");
        var native = new HashSet<string>(DirectoryMaster.GetIdentifierList<global::GameItem>(), StringComparer.Ordinal);
        if (native.Count == 0) throw new InvalidOperationException("Native item directories have not loaded.");
        var registry = (ItemDefinitions)installed.Framework.Results.Get(BuiltInFlows.Items);
        var definitions = registry.Definitions.Where(d => d.Id.Source == ResourceId.VanillaSource).ToDictionary(d => d.Id.Id, StringComparer.Ordinal);
        if (definitions.Count == 0) throw new InvalidOperationException("The published vanilla item namespace is empty.");
        var keys = new SortedSet<string>(native, StringComparer.Ordinal);
        keys.UnionWith(definitions.Keys);
        report["listedCount"] = keys.Count;
        holder = new Holder(scene.Session);
        poSlot = new SlotStorage(new[] { new BasicSlot() }, holder);
        poSlot.Start();
        privateEvents = new EventBus(Debug.LogException);
        poSlot.Mount(new ItemRuntimeContext(privateEvents));
        tooltip = new ShopItemTooltip((RectTransform)transform, scene.ViewResources, holder.Title);
        label = transform.Find("Hovered item information/Tooltip contents").GetComponent<TMP_Text>();
        foreach (string key in keys)
        {
            bool hasNative = native.Contains(key);
            definitions.TryGetValue(key, out var definition);
            var row = new JObject { ["nativeId"] = hasNative ? key : null, ["poId"] = definition?.Id.ToString() };
            string status;
            var factory = hasNative ? DirectoryMaster.GetFactory<NativeItem>(key) : null;
            if (hasNative && factory == null) status = "missing-native-factory";
            else if (hasNative && factory.Method.Module.Assembly != typeof(GameItemElement).Assembly)
            {
                row["factory"] = factory.Method.Module.Assembly.FullName;
                status = "external-native-factory";
            }
            else
            {
                var samples = new JArray();
                row["samples"] = samples;
                foreach (int seed in Seeds)
                {
                    if (texts.Revision != revision || scene.Session.Day != day || LocHelper.GetCurrentLocaleCode() != nativeLocale)
                        throw new InvalidOperationException("Locale, language publication or shop day changed during collection.");
                    var pair = new JObject { ["seed"] = seed };
                    if (hasNative) pair["native"] = Sample(seed, () => ReadNative(key));
                    if (definition != null) pair["po"] = Sample(seed, () => ReadPo(definition));
                    samples.Add(pair);
                    yield return null;
                }
                status = TooltipParityText.Classify(samples, hasNative, definition != null, row);
            }
            row["status"] = status;
            rows.Add(row);
            counts[status] = ((int?)counts[status] ?? 0) + 1;
        }
    }

    private static JObject Sample(int seed, Func<JObject> read)
    {
        var previousUnity = UnityEngine.Random.state;
        var previousNative = RNG.random;
        var previousGameplay = GameplayRng.GetValue(null);
        try
        {
            UnityEngine.Random.InitState(seed);
            RNG.random = new System.Random(seed);
            GameplayRng.SetValue(null, new System.Random(seed));
            var sample = read();
            sample["visible"] = TooltipParityText.Visible((string)sample["raw"]);
            return sample;
        }
        catch (Exception e) { return new JObject { ["error"] = e.ToString() }; }
        finally
        {
            UnityEngine.Random.state = previousUnity;
            RNG.random = previousNative;
            GameplayRng.SetValue(null, previousGameplay);
        }
    }

    private JObject ReadNative(string key)
    {
        GameSlotInventory slot = null;
        NativeItem item = null;
        try
        {
            slot = new GameSlotInventory();
            slot.handler.rectTransform.SetParent(transform, false);
            item = DirectoryMaster.Item(key, isOwned: true);
            if (item is not GameItemElement element || item.identifier != key)
                throw new InvalidOperationException("Native factory did not create the requested tooltip-bearing item.");
            if (!slot.UncheckedAccept(item) || item.parentInventory != slot || !GeneralHelper.IsItemEffectivelyOwned(item))
                throw new InvalidOperationException("The private native slot could not establish the owned specimen.");
            var result = element.GetTooltip();
            return new JObject { ["raw"] = result.nakedText, ["unitCount"] = item.unitCount, ["baseUnitValue"] = item.unitValue,
                ["hasTooltip"] = element.HasTooltip(), ["truncated"] = result.isTruncated };
        }
        finally
        {
            try { item?.Destroy(); }
            finally { if (slot?.handler != null) Object.Destroy(slot.handler.gameObject); }
        }
    }

    private JObject ReadPo(ItemDefinition definition)
    {
        using var item = scene.Session.ItemFactory.Create(definition);
        try
        {
            if (!poSlot.TryPutSingle(item, 0) || !holder.Title.Contains(item) || !item.IsMounted)
                throw new InvalidOperationException("The private PO slot could not establish the owned specimen.");
            tooltip.Show(item, ItemInfoView.Details, Vector2.zero, unpaid: false);
            if (!label.gameObject.activeInHierarchy) throw new InvalidOperationException("The hover did not show its information panel.");
            var controls = label.transform.Find("Item information viewport/Rows");
            var sample = new JObject { ["unitValue"] = item.UnitValue };
            if (controls != null && controls.gameObject.activeInHierarchy)
            {
                var parts = controls.GetComponentsInChildren<TMP_Text>().Where(t => t.isActiveAndEnabled).Select(t => t.text).ToArray();
                sample["labels"] = new JArray(parts);
                sample["raw"] = string.Join("\n", parts);
            }
            else sample["raw"] = label.text;
            return sample;
        }
        finally { tooltip.Hide(); }
    }

    private void OnDestroy() { if (file != null && !finished) Finish("interrupted", destroyLayer: false); }

    private void Finish(string status, bool destroyLayer = true)
    {
        if (finished) return;
        finished = true;
        report["status"] = status;
        try
        {
            ModHelper.WriteModDataFileText(modId, file, report.ToString());
            Debug.Log("[PO.TooltipParity] " + status + " " + rows.Count + " items, " + ModHelper.GetModDataFolder(modId) + "/" + file);
        }
        finally
        {
            holder?.Title.Close();
            poSlot?.Unmount();
            privateEvents?.Dispose();
            rows.Clear();
            if (destroyLayer) Object.Destroy(gameObject);
        }
    }
}
