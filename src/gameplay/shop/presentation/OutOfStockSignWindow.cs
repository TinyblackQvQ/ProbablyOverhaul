using System;
using System.Collections.Generic;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProbablyOverhaul.Unity;

internal sealed class OutOfStockSignWindow : IWindow, IWindowFocus, IPositionedWindow, ILanguageRoot
{
    private static readonly ResourceId ClickSound = new("ps", "sound", "interface_click");
    private readonly IGameItem owner;
    private readonly IOutOfStockSign model;
    private readonly IReadOnlyDictionary<string, TextRef> labels;
    private UnityShopScene scene;
    private PaperFormControls art;
    private RectTransform list;
    private ScrollRect scroll;
    private TMP_Text title;
    private IDisposable language;
    private Action infoListener;
    private bool rebuilding;

    public RectTransform Surface { get; private set; }

    private OutOfStockSignWindow(IGameItem item, IReadOnlyDictionary<string, TextRef> labels)
    {
        owner = item;
        model = item.Get<IOutOfStockSign>();
        this.labels = labels;
    }

    internal static ItemWindowBuilder Bind(IReadOnlyDictionary<string, TextRef> labels) =>
        item => new ItemHostedWindow(new OutOfStockSignWindow(item, labels)) { OpenBesideItem = false };

    public void Mount(WindowHost host)
    {
        scene = (UnityShopScene)host.Scene;
        var previous = scene.OutOfStockEditor;
        Vector2? position = previous?.Surface.anchoredPosition;
        if (previous != null) host.Close(previous);
        scene.OutOfStockEditor = this;
        art = scene.PaperForm;

        var form = art.Create(host, this, new Vector2(540f, 400f));
        Surface = form.Surface;
        if (position.HasValue) Surface.anchoredPosition = position.Value;
        title = form.Title;

        scroll = art.AddScroll(form.Body, 310f);
        list = scroll.content;

        infoListener = scene.CoalesceUi(() => { if (!rebuilding && Surface != null) Rebuild(keepScroll: true); });
        owner.Components.InformationChanged += infoListener;
        language = scene.Session.Texts.MountRoot(this);
        if (owner.TryGet<IItemInteractionSounds>(out var sounds)) Play(sounds.Open);
    }

    private void Rebuild(bool keepScroll)
    {
        if (Surface == null || list == null || owner.Lifecycle != ItemLifecycle.Alive) return;
        Vector2 savedPos = keepScroll ? list.anchoredPosition : Vector2.zero;
        rebuilding = true;
        try
        {
            title.text = owner.DisplayName;
            for (int i = list.childCount - 1; i >= 0; i--) Object.Destroy(list.GetChild(i).gameObject);

            var shop = scene.Session;
            AddSectionHeader(labels["section_merchants"].Value, first: true);
            var merchants = shop.Catalog.Results.Get(OutOfStockSign.Merchants);
            int shownMerchants = 0;
            foreach (var merchant in merchants)
            {
                if (!merchant.IsUnlocked(shop)) continue;
                shownMerchants++;
                string dayName = labels["day_" + merchant.Weekday].Value;
                AddToggleRow(merchant.EntryId, merchant.ResolveName(shop), labels["visits"].Format(dayName));
            }
            if (shownMerchants == 0)
            {
                var empty = art.AddLabel(list);
                empty.text = labels["none"].Value;
            }

            AddSectionHeader(labels["section_buyers"].Value);
            AddGroupRows(shop, OutOfStockSection.Buyers);

            AddSectionHeader(labels["section_sellers"].Value);
            AddGroupRows(shop, OutOfStockSection.Sellers);
            bool inspectionLocked = OutOfStockSign.IsInspectionLocked(shop);
            var inspectables = inspectionLocked
                ? (System.Collections.Generic.IReadOnlyList<OutOfStockInspectableDefinition>)System.Linq.Enumerable.ToArray(shop.Catalog.Results.Get(OutOfStockSign.Inspectables))
                : OutOfStockSign.GetUnlockedInspectables(shop);
            if (inspectionLocked)
                AddLockedOffRow(OutOfStockSign.InspectableSeller, labels["inspectable_seller"].Value, labels["visits_random"].Value);
            else if (inspectables.Count > 0)
                AddToggleRow(OutOfStockSign.InspectableSeller, labels["inspectable_seller"].Value, labels["visits_random"].Value);

            AddSectionHeader(labels["section_special"].Value);
            AddGroupRows(shop, OutOfStockSection.Special);
            AddToggleRow(OutOfStockSign.InfoDealer, labels["info_dealer"].Value, labels["visits_random"].Value);

            if (inspectables.Count > 0)
            {
                AddSectionHeader(labels["section_items"].Value);
                foreach (var kind in inspectables)
                {
                    if (inspectionLocked)
                        AddLockedOffRow(kind.EntryId, kind.ResolveName(shop), labels["allowed"].Value);
                    else
                        AddToggleRow(kind.EntryId, kind.ResolveName(shop), labels["allowed"].Value);
                }
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(list);
            if (keepScroll) list.anchoredPosition = savedPos;
        }
        finally
        {
            rebuilding = false;
        }
    }

    private void AddSectionHeader(string caption, bool first = false, string tooltip = null)
    {
        if (!first)
        {
            var spacer = new GameObject("Spacer", typeof(RectTransform)).GetComponent<RectTransform>();
            spacer.SetParent(list, false);
            PaperFormControls.Size(spacer).preferredHeight = 10f;
        }
        var label = art.AddLabel(list);
        label.text = string.IsNullOrEmpty(tooltip) ? "<b>" + caption + "</b>" : "<b>" + caption + " (?)</b>";
        if (!string.IsNullOrEmpty(tooltip))
        {
            label.raycastTarget = true;
            var hover = label.gameObject.AddComponent<ShopControlHover>();
            hover.Enter = () => scene.SetControlHint(tooltip);
            hover.Exit = () => scene.SetControlHint(null);
        }
    }

    private void AddGroupRows(ShopSession shop, OutOfStockSection section)
    {
        string caption = labels["visits_random"].Value;
        foreach (var group in shop.Catalog.Results.Get(OutOfStockSign.RandomGroups))
            if (group.Section == section)
                AddToggleRow(group.EntryId, group.ResolveName(shop), caption);
    }

    private void AddLockedOffRow(string entryId, string name, string toggleCaption)
    {
        var row = PaperFormControls.Row(list, "Row_" + entryId, 6, TextAnchor.MiddleLeft);
        var nameLabel = art.AddLabel(row);
        nameLabel.text = name;
        PaperFormControls.Space(row);
        var toggle = art.AddToggle(row, toggleCaption, static _ => { }, out _);
        toggle.SetIsOnWithoutNotify(false);
        toggle.interactable = false;
    }

    private void AddToggleRow(string entryId, string name, string toggleCaption)
    {
        var row = PaperFormControls.Row(list, "Row_" + entryId, 6, TextAnchor.MiddleLeft);
        var nameLabel = art.AddLabel(row);
        nameLabel.text = name;
        PaperFormControls.Space(row);
        string captured = entryId;
        var toggle = art.AddToggle(row, toggleCaption, allowed =>
        {
            if (rebuilding) return;
            rebuilding = true;
            try
            {
                model.SetOff(captured, !allowed);
                Play(ClickSound);
            }
            finally { rebuilding = false; }
        }, out _);
        toggle.SetIsOnWithoutNotify(!model.IsOff(entryId));
    }

    void ILanguageRoot.OnLanguageChanged(LanguageChange _)
    {
        PaperFormControls.RefreshFont(art.Frame, "title", title);
        Rebuild(keepScroll: true);
    }

    private void Play(ResourceId? sound)
    {
        if (sound.HasValue) scene.Audio.Channel<EffectsChannel>().Play(sound.Value);
    }

    public void BringToFront() => Surface.SetAsLastSibling();

    public void Unmount()
    {
        if (scene != null && scene.OutOfStockEditor == this) scene.OutOfStockEditor = null;
        if (infoListener != null && owner?.Components != null) owner.Components.InformationChanged -= infoListener;
        infoListener = null;
        var root = Surface;
        Surface = null;
        language?.Dispose();
        if (scene != null)
        {
            scene.SetControlHint(null);
            if (owner.Lifecycle == ItemLifecycle.Alive && owner.TryGet<IItemInteractionSounds>(out var sounds))
                Play(sounds.Close);
        }
        if (root) { root.gameObject.SetActive(false); Object.Destroy(root.gameObject); }
    }
}

public partial class UnityShopScene
{
    internal OutOfStockSignWindow OutOfStockEditor { get; set; }
}
