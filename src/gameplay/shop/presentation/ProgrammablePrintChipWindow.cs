using System;
using System.Collections.Generic;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProbablyOverhaul.Unity;

/// <summary>Floating paper window allowing players to activate, delete, or scan owned recipes into a <see cref="ProgrammablePrintChip"/>.</summary>
public class ProgrammablePrintChipWindow : IWindow, IWindowFocus, IPositionedWindow, ILanguageRoot
{
    private static readonly ResourceId ClickSound = new(ResourceId.VanillaSource, "sound", "interface_click");
    private readonly IGameItem owner;
    private readonly ProgrammablePrintChip chip;
    private readonly List<GameObject> rows = new();
    private UnityShopScene scene;
    private PaperFormControls art;
    private TMP_Text title, header, scanAllLabel;
    private RectTransform listContent;
    private ScrollRect scrollRect;
    private Button scanAllButton;
    private IDisposable language;
    private Action changedListener;

    public RectTransform Surface { get; private set; }

    public ProgrammablePrintChipWindow(IGameItem item)
    {
        owner = item ?? throw new ArgumentNullException(nameof(item));
        chip = item.Get<ProgrammablePrintChip>();
    }

    public static ItemWindowBuilder Bind() =>
        static item => new ItemHostedWindow(new ProgrammablePrintChipWindow(item)) { OpenBesideItem = false };

    public void Mount(WindowHost host)
    {
        scene = (UnityShopScene)host.Scene;
        var previous = scene.ProgrammableChipEditor;
        bool sameItem = previous != null && ReferenceEquals(previous.owner, owner);
        Vector2? position = previous?.Surface != null ? previous.Surface.anchoredPosition : null;
        if (previous != null) host.Close(previous);
        if (sameItem)
        {
            host.Close(this);
            return;
        }
        scene.ProgrammableChipEditor = this;
        art = scene.PaperForm;

        var form = art.Create(host, this, new Vector2(640f, 375f));
        Surface = form.Surface;
        if (position.HasValue) Surface.anchoredPosition = position.Value;
        title = form.Title;

        var bodyLayout = form.Body.gameObject.GetComponent<VerticalLayoutGroup>() ?? form.Body.gameObject.AddComponent<VerticalLayoutGroup>();
        bodyLayout.spacing = 8f;
        bodyLayout.childControlWidth = true;
        bodyLayout.childControlHeight = true;
        bodyLayout.childForceExpandWidth = true;
        bodyLayout.childForceExpandHeight = false;

        header = art.AddLabel(form.Body);
        header.fontStyle = FontStyles.Bold;

        scrollRect = art.AddScroll(form.Body, 190f);
        listContent = scrollRect.content;
        var listLayout = listContent.gameObject.GetComponent<VerticalLayoutGroup>() ?? listContent.gameObject.AddComponent<VerticalLayoutGroup>();
        listLayout.spacing = 6f;
        listLayout.childControlWidth = true;
        listLayout.childControlHeight = true;
        listLayout.childForceExpandWidth = true;
        listLayout.childForceExpandHeight = false;

        scanAllButton = art.AddButton(form.Body, chip.Texts.ScanAllButton.Value, OnScanAll, out scanAllLabel);

        changedListener = Refresh;
        chip.Changed += changedListener;
        owner.Components.InformationChanged += changedListener;
        language = scene.Session.Texts.MountRoot(this);
        Refresh();
    }

    private void OnScanAll()
    {
        if (owner.Lifecycle != ItemLifecycle.Alive || owner.Components.Possession?.Owner is not Player player) return;
        int added = chip.ScanAllOwned(player);
        if (added <= 0)
        {
            Play(ClickSound);
            Refresh();
        }
    }

    private void ClearRows()
    {
        for (int i = 0; i < rows.Count; i++)
            if (rows[i] != null) { rows[i].SetActive(false); Object.Destroy(rows[i]); }
        rows.Clear();
    }

    private void Refresh()
    {
        if (Surface == null || listContent == null) return;
        Vector2 savedScroll = listContent.anchoredPosition;
        title.text = owner.DisplayName;
        header.text = chip.Texts.WindowTitle.Format(chip.Memory.Count);
        scanAllLabel.text = chip.Texts.ScanAllButton.Value;
        scanAllButton.interactable = owner.Lifecycle == ItemLifecycle.Alive && owner.Components.Possession?.Owner is Player;

        ClearRows();
        bool busy = chip.IsBusy;
        for (int i = 0; i < chip.Memory.Count; i++)
        {
            var recipeId = chip.Memory[i];
            bool isActive = chip.ActiveChipId?.Equals(recipeId) == true && chip.HasActiveProgram;
            bool known = chip.IsRecipeKnown(recipeId);

            var rowObj = new GameObject("RecipeRow_" + i, typeof(RectTransform), typeof(HorizontalLayoutGroup));
            var rowRect = (RectTransform)rowObj.transform;
            rowRect.SetParent(listContent, false);
            var h = rowObj.GetComponent<HorizontalLayoutGroup>();
            h.spacing = 6f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;

            var nameLabel = art.AddLabel(rowRect);
            nameLabel.text = chip.ResolveRecipeDisplayName(recipeId);
            nameLabel.fontStyle = isActive ? FontStyles.Bold : FontStyles.Normal;
            var nameElem = nameLabel.gameObject.GetComponent<LayoutElement>() ?? nameLabel.gameObject.AddComponent<LayoutElement>();
            nameElem.flexibleWidth = 1f;

            if (isActive)
            {
                var activeLabel = art.AddLabel(rowRect);
                activeLabel.text = chip.Texts.ActiveLabel.Value;
                activeLabel.fontStyle = FontStyles.Bold;
            }
            else
            {
                var activateBtn = art.AddButton(rowRect, chip.Texts.ActivateButton.Value, () =>
                {
                    if (owner.Components.Possession?.Owner is not Player) return;
                    bool ok = chip.TryActivate(recipeId);
                    Play(ok ? GameAudio.ModuleInsert : ClickSound);
                }, out _);
                activateBtn.interactable = !busy && known && owner.Components.Possession?.Owner is Player;
            }

            var deleteBtn = art.AddButton(rowRect, chip.Texts.DeleteButton.Value, () =>
            {
                if (owner.Components.Possession?.Owner is not Player) return;
                bool ok = chip.TryDelete(recipeId);
                Play(ok ? GameAudio.ModuleRemove : ClickSound);
            }, out _);
            deleteBtn.interactable = !(isActive && busy) && owner.Components.Possession?.Owner is Player;
            rows.Add(rowObj);
        }
        listContent.anchoredPosition = savedScroll;
    }

    public void OnLanguageChanged(LanguageChange change) => RefreshLanguage();

    private void RefreshLanguage()
    {
        if (art == null) return;
        PaperFormControls.RefreshFont(art.Label, "text", header);
        PaperFormControls.RefreshFont(art.Button, "text", scanAllLabel);
        Refresh();
    }

    private void Play(ResourceId sound) => scene?.Audio?.Channel<EffectsChannel>()?.Play(sound);

    public void BringToFront() => Surface?.SetAsLastSibling();

    public void Unmount()
    {
        if (scene != null && scene.ProgrammableChipEditor == this) scene.ProgrammableChipEditor = null;
        if (changedListener != null)
        {
            chip.Changed -= changedListener;
            if (owner?.Components != null) owner.Components.InformationChanged -= changedListener;
            changedListener = null;
        }
        ClearRows();
        var root = Surface;
        Surface = null;
        language?.Dispose();
        language = null;
        if (root) { root.gameObject.SetActive(false); Object.Destroy(root.gameObject); }
    }
}

public partial class UnityShopScene
{
    internal ProgrammablePrintChipWindow ProgrammableChipEditor { get; set; }
}
