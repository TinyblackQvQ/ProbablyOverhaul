using System;
using System.Collections.Generic;
using System.Globalization;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using GunModPlacement = ProbablyOverhaul.Manufacturing.GunModPlacement;
using GunModPlacementCodec = ProbablyOverhaul.Manufacturing.GunModPlacementCodec;

namespace ProbablyOverhaul.Manufacturing.Editor;

/// <summary>Draggable 1060x1010 in-game Gun Mod Visual Editor window hosted under the shop overlay layer.</summary>
public class GunModEditorWindow : MonoBehaviour
{
    public static float WindowWidth { get; } = 1060f;
    public static float WindowHeight { get; } = 1010f;
    public static float StageHeight { get; } = 320f;
    public static int ModsPerRow { get; } = 4;
    public static float KeyRepeatDelay { get; } = 0.35f;
    public static float KeyRepeatRate { get; } = 0.05f;

    private readonly List<Action> deferred = new();
    private readonly List<Action> deferredSnapshot = new();
    private readonly List<GunModStageCell> cellBuffer = new();
    private readonly List<GunModStageOverlay> overlayBuffer = new();
    private readonly Dictionary<KeyCode, float> nextRepeat = new();

    private GunModEditorState state;
    private GunModEditorPopups popups;
    private RectTransform overlayParent;
    private RectTransform panel;
    private GunModEditorStage stage;
    private TMP_FontAsset font;
    private Func<string, Sprite> resolveGunSprite;
    private Action<string> logLine;
    private TMP_Text statusLabel;
    private TMP_Text pairLabel;
    private TMP_Text orderLabel;
    private TMP_Text gridPreviewLabel;
    private TMP_InputField spriteInput;
    private TMP_Text flipButtonLabel;
    private TMP_Text xLabel;
    private TMP_Text yLabel;
    private TMP_Text rotLabel;
    private TMP_Text layerLabel;
    private TMP_Text wLabel;
    private TMP_Text hLabel;
    private TMP_Text cxLabel;
    private TMP_Text cyLabel;
    private string slotFilter = string.Empty;
    private string searchText = string.Empty;
    private string copySourceGun = string.Empty;
    private string extraIdDraft = string.Empty;
    private string lastSignature = string.Empty;
    private float pollTimer;
    private int savedZoom = 4;
    private Vector2 savedPan;
    private bool closing;
    private bool savedOnLastClose;

    public GunModEditorState State => state;
    public bool IsOpen => panel != null && panel.gameObject.activeSelf;

    public static GunModEditorWindow Attach(RectTransform parent, ShopSession shop, TMP_FontAsset font,
        Func<string, Sprite> resolveGunSprite, Action<string> logLine = null)
    {
        var go = new GameObject("GunModEditorHost", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var window = go.AddComponent<GunModEditorWindow>();
        var results = shop.Catalog.Results;
        window.overlayParent = parent;
        window.font = font;
        window.resolveGunSprite = resolveGunSprite;
        window.logLine = logLine ?? Debug.Log;
        window.state = new GunModEditorState(
            results.Get(BuiltInFlows.Items),
            shop.ItemFactory,
            results.Get(EquipmentArtwork.Placements),
            results.Get(BuiltInFlows.GunModPlacements));
        window.popups = new GunModEditorPopups(parent, font);
        return window;
    }

    public bool Toggle()
    {
        if (IsOpen) { Close(); return false; }
        Open();
        return true;
    }

    public void Open()
    {
        savedOnLastClose = false;
        deferred.Clear();
        state.Discover();
        if (string.IsNullOrEmpty(copySourceGun) && state.Guns.Count > 0) copySourceGun = state.Guns[0].Id;
        state.RebuildStageGun();
        BuildWindow(fitView: true);
        panel.gameObject.SetActive(true);
        panel.SetAsLastSibling();
    }

    public void Close()
    {
        if (closing) return;
        closing = true;
        try
        {
            if (IsOpen && !savedOnLastClose)
            {
                state?.SaveIfDirty();
                savedOnLastClose = true;
            }
            popups?.Dispose();
            if (panel != null) panel.gameObject.SetActive(false);
            deferred.Clear();
            state?.ReleaseStageGun();
        }
        finally
        {
            closing = false;
        }
    }

    private void OnDestroy()
    {
        if (!savedOnLastClose) state?.SaveIfDirty();
        savedOnLastClose = true;
        popups?.Dispose();
        state?.Dispose();
        deferred.Clear();
        if (panel != null) Destroy(panel.gameObject);
    }

    private void Defer(Action action)
    {
        if (!closing && action != null) deferred.Add(action);
    }

    private void Update()
    {
        if (!IsOpen || state == null)
        {
            deferred.Clear();
            return;
        }
        if (deferred.Count > 0)
        {
            deferredSnapshot.Clear();
            deferredSnapshot.AddRange(deferred);
            deferred.Clear();
            for (int i = 0; i < deferredSnapshot.Count; i++)
            {
                if (!IsOpen) break;
                deferredSnapshot[i]?.Invoke();
            }
            deferredSnapshot.Clear();
            return;
        }

        bool typing = IsTypingInInput();
        bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        if (ctrl && !typing && Input.GetKeyDown(KeyCode.S))
        {
            state.SaveTarget();
            UpdateTexts();
        }
        else if (stage != null && stage.IsHovered && !typing)
        {
            HandleStageHotkeys();
        }

        if (state.TickAutosave(Time.unscaledTime))
            UpdateTexts();

        pollTimer += Time.unscaledDeltaTime;
        if (pollTimer >= GunModEditorState.PollIntervalSeconds)
        {
            pollTimer = 0f;
            string sig = state.Signature();
            if (!string.Equals(sig, lastSignature, StringComparison.Ordinal))
            {
                lastSignature = sig;
                RefreshStage();
                UpdateTexts();
            }
        }
    }

    private void HandleStageHotkeys()
    {
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        int step = shift ? (state.FootprintMode ? 1 : GunModEditorStage.CellPixels) : 1;
        if (KeyTriggered(KeyCode.LeftArrow)) Nudge(-step, 0);
        if (KeyTriggered(KeyCode.RightArrow)) Nudge(step, 0);
        if (KeyTriggered(KeyCode.UpArrow)) Nudge(0, step);
        if (KeyTriggered(KeyCode.DownArrow)) Nudge(0, -step);
        if (Input.GetKeyDown(KeyCode.R)) EditSpriteKey(r => r.Orientation = GunModPlacement.NormalizeOrientation(r.Orientation + 1));
        if (Input.GetKeyDown(KeyCode.F)) EditSpriteKey(r => r.Flip = !r.Flip);
        if (Input.GetKeyDown(KeyCode.PageUp)) EditSpriteKey(r => r.Layer++);
        if (Input.GetKeyDown(KeyCode.PageDown)) EditSpriteKey(r => r.Layer--);
    }

    private bool KeyTriggered(KeyCode key)
    {
        if (!Input.GetKey(key)) { nextRepeat.Remove(key); return false; }
        float now = Time.unscaledTime;
        if (Input.GetKeyDown(key)) { nextRepeat[key] = now + KeyRepeatDelay; return true; }
        if (nextRepeat.TryGetValue(key, out float due) && now >= due) { nextRepeat[key] = now + KeyRepeatRate; return true; }
        return false;
    }

    private void Nudge(int dx, int dy)
    {
        var shown = state.ShownRow();
        if (shown == null) return;
        if (state.FootprintMode)
        {
            if (!shown.HasFootprint) return;
            if (!state.Edit(r => { r.CellsX += dx; r.CellsY -= dy; }, Time.unscaledTime)) return;
            RefreshStage();
            UpdateTexts();
        }
        else
        {
            if (!shown.HasSprite) return;
            if (!state.Edit(r => { r.X += dx; r.Y += dy; }, Time.unscaledTime)) return;
            stage?.NudgeSelectedVisuals(new Vector2Int(dx, dy));
            UpdateTexts();
        }
    }

    private void EditSpriteKey(Action<GunModPlacement> edit)
    {
        var shown = state.ShownRow();
        if (shown == null || !shown.HasSprite) return;
        if (state.Edit(edit, Time.unscaledTime))
        {
            RefreshStage();
            UpdateTexts();
        }
    }

    private void ApplySpriteKey(string rawKey, bool validateAgainstEnvironment)
    {
        string normalized = (rawKey ?? string.Empty).Trim();
        string current = GunModPlacementCodec.FormatSpriteKey(state.ShownRow());
        if (string.Equals(normalized, current, StringComparison.Ordinal)) return;
        GunModPlacementCodec.ParseSpriteKey(normalized, out var atlas, out var spriteMod, out var sprite);
        if (validateAgainstEnvironment && !string.IsNullOrEmpty(sprite) && state.Registry.Environment != null &&
            state.Registry.Environment.FindSprite(string.IsNullOrEmpty(atlas) ? GunModPlacementCodec.DefaultAtlas : atlas, spriteMod, sprite) == null)
        {
            state.StatusMessage = $"<color=#be514c>Sprite not found: {normalized}</color>";
            UpdateTexts();
            return;
        }
        if (state.Edit(p => { p.Atlas = atlas; p.SpriteMod = spriteMod; p.Sprite = sprite; }, Time.unscaledTime))
            state.FitMod(state.SelectedMod, quiet: true);
        BuildWindow();
    }

    private void BuildWindow(bool fitView = false)
    {
        Vector2? priorPos = panel != null ? panel.anchoredPosition : null;
        if (stage != null) { savedZoom = stage.Zoom; savedPan = stage.Pan; }
        if (panel != null)
        {
            bool prevClosing = closing;
            closing = true;
            try { Destroy(panel.gameObject); }
            finally { closing = prevClosing; }
        }

        var go = new GameObject("GunModEditorWindow", typeof(RectTransform), typeof(Image));
        panel = go.GetComponent<RectTransform>();
        panel.SetParent(overlayParent, false);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        float maxW = overlayParent.rect.width > 100f ? Mathf.Min(WindowWidth, overlayParent.rect.width - 16f) : WindowWidth;
        float maxH = overlayParent.rect.height > 100f ? Mathf.Min(WindowHeight, overlayParent.rect.height - 16f) : WindowHeight;
        panel.sizeDelta = new Vector2(maxW, maxH);
        panel.anchoredPosition = priorPos ?? Vector2.zero;
        go.GetComponent<Image>().color = new Color(0.08f, 0.09f, 0.12f, 0.97f);

        var bar = WindowUI.Box(panel, "TitleBar", 0, 0, maxW, 26);
        bar.gameObject.AddComponent<Image>().color = new Color(0.14f, 0.16f, 0.21f, 1f);
        bar.gameObject.AddComponent<DragHandle>().Target = panel;
        var title = WindowUI.Label(WindowUI.Stretch(bar, "Title"), font, 12, TextAlignmentOptions.MidlineLeft);
        title.text = "  Gun Mod Editor";
        var closeRt = WindowUI.Box(bar, "Close", maxW - 26, 2, 22, 22);
        WindowUI.Button(WindowUI.Image(closeRt, null, new Color(0.45f, 0.18f, 0.18f)), Close);
        WindowUI.Label(WindowUI.Stretch(closeRt, "Label"), font, 11, TextAlignmentOptions.Center).text = "X";

        var body = WindowUI.Box(panel, "Body", 8, 30, maxW - 16, maxH - 36);
        var vlg = body.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 4f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        statusLabel = AddLabel(body, state.StatusLine(), 18f);
        BuildTargetRow(body);
        BuildGunRow(body);
        BuildModFilterAndGrid(body);
        BuildStageSection(body, fitView);
        orderLabel = AddLabel(body, string.Empty, 16f);
        pairLabel = AddLabel(body, state.PairLine(), 18f);
        BuildPairEditor(body);
        BuildToolFooter(body);
        gridPreviewLabel = AddLabel(body, string.Empty, 16f);

        RefreshStage();
        UpdateTexts();
        popups?.BringToFront();
    }

    private void BuildTargetRow(RectTransform parent)
    {
        var row = AddRow(parent, 22f);
        AddFixedLabel(row, "Write to", 62f);
        if (state.Targets.Count == 0)
        {
            AddFlexLabel(row, "<color=#b8855a>no local mod is active: the table is read only here</color>");
        }
        else
        {
            int idx = 0;
            for (int i = 0; i < state.Targets.Count; i++)
                if (ReferenceEquals(state.Targets[i].Source, state.ActiveTarget)) { idx = i; break; }
            AddButton(row, "<", 22f, () => CycleTarget(idx - 1));
            AddFlexLabel(row, state.Targets[idx].Label);
            AddButton(row, ">", 22f, () => CycleTarget(idx + 1));
        }
        AddButton(row, "Save", 56f, () => { state.SaveTarget(); UpdateTexts(); });
        AddButton(row, "Reload", 60f, () => Defer(() => { state.ReloadTarget(); BuildWindow(); }));
        AddButton(row, state.Autosave ? "Auto: ON" : "Auto: OFF", 74f, () => Defer(() => { state.Autosave = !state.Autosave; BuildWindow(); }));
    }

    private void BuildGunRow(RectTransform parent)
    {
        var row = AddRow(parent, 22f);
        AddFixedLabel(row, "Gun", 62f);
        int idx = FindGunIndex(state.SelectedGun);
        string gunText = idx >= 0 ? $"{state.Guns[idx].Name} ({state.Guns[idx].Id})" : "(none)";
        AddButton(row, "<", 22f, () => SelectGunIndex(idx - 1));
        AddFlexLabel(row, gunText);
        AddButton(row, ">", 22f, () => SelectGunIndex(idx + 1));
        bool listedOnly = state.IsListedOnly(state.SelectedGun);
        AddButton(row, listedOnly ? "ListedOnly: ON" : "ListedOnly: OFF", 104f,
            () => Defer(() => { state.SetListedOnly(!listedOnly, Time.unscaledTime); BuildWindow(); }));
        AddButton(row, "Capture All", 78f, () => Defer(() =>
        {
            int n = state.CaptureAll(Time.unscaledTime);
            state.StatusMessage = $"Captured {n} baseline row(s).";
            BuildWindow();
        }));
        AddButton(row, "Parity", 54f, () => { string r = state.ParityReport(); logLine(r); state.StatusMessage = "Parity report written to log."; UpdateTexts(); });
        AddButton(row, "Matrix", 54f, () => popups.OpenMatrix(state, (g, m) => Defer(() =>
        {
            state.SelectedGun = g;
            state.SelectedMod = m;
            state.RebuildStageGun();
            BuildWindow(fitView: true);
        })));
    }

    private void BuildModFilterAndGrid(RectTransform parent)
    {
        var filters = AddRow(parent, 22f);
        AddButton(filters, string.IsNullOrEmpty(slotFilter) ? "[All]" : "All", 40f, () => Defer(() => { slotFilter = string.Empty; BuildWindow(); }));
        for (int i = 0; i < GunModEditorState.SlotOrder.Count; i++)
        {
            string slot = GunModEditorState.SlotOrder[i];
            string caption = string.Equals(slotFilter, slot, StringComparison.Ordinal) ? $"[{slot}]" : slot;
            AddButton(filters, caption, 72f, () => Defer(() => { slotFilter = slot; BuildWindow(); }));
        }
        AddInput(filters, searchText, 180f, v =>
        {
            string next = v ?? string.Empty;
            if (!string.Equals(next, searchText, StringComparison.Ordinal))
                Defer(() => { searchText = next; BuildWindow(); });
        });

        var viewport = new GameObject("ModList", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(LayoutElement));
        var vrt = viewport.GetComponent<RectTransform>();
        vrt.SetParent(parent, false);
        var vle = viewport.GetComponent<LayoutElement>();
        vle.preferredHeight = 130f;
        vle.minHeight = 76f;
        viewport.GetComponent<Image>().color = new Color(0.06f, 0.07f, 0.09f, 1f);
        var scroll = viewport.AddComponent<ScrollRect>();
        scroll.viewport = vrt;
        scroll.horizontal = false;
        scroll.scrollSensitivity = 22f;

        var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter)).GetComponent<RectTransform>();
        content.SetParent(vrt, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        var vlg = content.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 2f;
        vlg.childControlWidth = true;
        vlg.childForceExpandWidth = true;
        vlg.childControlHeight = true;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = content;

        var list = state.FilteredMods(slotFilter, searchText);
        for (int i = 0; i < list.Count; i += ModsPerRow)
        {
            var row = AddRow(content, 20f);
            for (int j = 0; j < ModsPerRow; j++)
            {
                if (i + j >= list.Count) { AddFlexLabel(row, string.Empty); continue; }
                var mod = list[i + j];
                int st = state.PairState(state.SelectedGun, mod.Id, out bool fromTable);
                string marker = string.Equals(mod.Id, state.SelectedMod, StringComparison.Ordinal) ? "> " : string.Empty;
                string id = mod.Id;
                AddFlexButton(row, $"{GunModEditorState.StateTag(st, fromTable)} {marker}{mod.Name}", () => Defer(() =>
                {
                    state.SelectedMod = id;
                    if (state.PairState(state.SelectedGun, id, out _) != 0)
                        state.FitMod(id, quiet: true);
                    BuildWindow();
                }));
            }
        }
    }

    private void BuildStageSection(RectTransform parent, bool fitView)
    {
        var bar = AddRow(parent, 20f);
        AddButton(bar, "Zoom -", 56f, () => stage?.SetZoom(stage.Zoom - 1));
        AddButton(bar, "Zoom +", 56f, () => stage?.SetZoom(stage.Zoom + 1));
        AddButton(bar, "Fit", 40f, () => stage?.FitNextFrame());
        AddButton(bar, state.FootprintMode ? "Mode: Footprint" : "Mode: Sprite", 112f, () => Defer(() => { state.FootprintMode = !state.FootprintMode; BuildWindow(); }));
        AddButton(bar, state.ShowOutline ? "Outline: ON" : "Outline: OFF", 88f, () => Defer(() => { state.ShowOutline = !state.ShowOutline; BuildWindow(); }));
        stage = GunModEditorStage.Create(parent, StageHeight);
        stage.FootprintMode = state.FootprintMode;
        stage.ShowOutline = state.ShowOutline;
        stage.SetZoom(savedZoom);
        stage.Pan = savedPan;
        if (fitView) stage.FitNextFrame();
        stage.PickMod += id => Defer(() => { state.SelectedMod = id; BuildWindow(); });
        stage.MoveSprite += d =>
        {
            var cur = state.ShownRow();
            if (cur == null || !cur.HasSprite) return;
            if (!state.Edit(r => { r.X += d.x; r.Y += d.y; }, Time.unscaledTime)) return;
            stage.NudgeSelectedVisuals(d);
            UpdateTexts();
        };
        stage.MoveCells += d =>
        {
            var cur = state.ShownRow();
            if (cur == null || !cur.HasFootprint) return;
            if (!state.Edit(r => { r.CellsX += d.x; r.CellsY += d.y; }, Time.unscaledTime)) return;
            RefreshStage();
            UpdateTexts();
        };
        stage.SetCells += rect =>
        {
            if (!state.Edit(r => { r.CellsX = rect.x; r.CellsY = rect.y; r.CellsW = rect.width; r.CellsH = rect.height; }, Time.unscaledTime)) return;
            RefreshStage();
            UpdateTexts();
        };
        stage.DragEnded += () => Defer(() => { RefreshStage(); UpdateTexts(); });
    }

    private void BuildPairEditor(RectTransform parent)
    {
        var row = state.ShownRow();
        var r1 = AddRow(parent, 22f);
        AddButton(r1, "Fits", 44f, () => Defer(() => { state.SetFits(true, Time.unscaledTime); state.FitMod(state.SelectedMod, quiet: true); BuildWindow(); }));
        AddButton(r1, "Blocked", 58f, () => Defer(() => { state.SetFits(false, Time.unscaledTime); state.UnfitMod(state.SelectedMod); BuildWindow(); }));
        AddButton(r1, "From code", 70f, () => Defer(() => { state.CaptureFromCode(Time.unscaledTime); BuildWindow(); }));
        AddButton(r1, "Revert", 52f, () => Defer(() => { state.RevertRow(Time.unscaledTime); BuildWindow(); }));
        AddFixedLabel(r1, "Sprite", 40f);
        spriteInput = AddInput(r1, GunModPlacementCodec.FormatSpriteKey(row), 210f, key => Defer(() => ApplySpriteKey(key, validateAgainstEnvironment: true)));
        AddButton(r1, "Pick", 42f, () => popups.OpenSpritePicker(state, key => Defer(() => ApplySpriteKey(key, validateAgainstEnvironment: false))));
        AddButton(r1, "Guess", 48f, () => Defer(() =>
        {
            var sprites = state.Registry.Environment?.EnumerateSprites();
            var keys = new List<string>();
            if (sprites != null) for (int i = 0; i < sprites.Count; i++) keys.Add(sprites[i].Key);
            string guess = state.GuessSpriteForMod(state.SelectedMod, keys);
            if (guess != null)
            {
                state.StatusMessage = $"Guessed sprite: {guess}";
                ApplySpriteKey(guess, validateAgainstEnvironment: false);
            }
            else
            {
                state.StatusMessage = "No matching sprite guess found.";
                UpdateTexts();
            }
        }));
        AddButton(r1, "Clear", 44f, () => Defer(() => { state.ClearSprite(Time.unscaledTime); BuildWindow(); }));

        var r2 = AddRow(parent, 22f);
        xLabel = AddStepper(r2, "X", () => state.ShownRow()?.X ?? 0, v => EditAndRefresh(p => p.X = v));
        yLabel = AddStepper(r2, "Y", () => state.ShownRow()?.Y ?? 0, v => EditAndRefresh(p => p.Y = v));
        rotLabel = AddStepper(r2, "Rot", () => state.ShownRow()?.NormalizedOrientation ?? 0, v => EditAndRefresh(p => p.Orientation = GunModPlacement.NormalizeOrientation(v)));
        flipButtonLabel = AddButton(r2, row?.Flip == true ? "Flip: ON" : "Flip: OFF", 66f, () => Defer(() => EditAndRefresh(p => p.Flip = !p.Flip)));
        layerLabel = AddStepper(r2, "Layer", () => state.ShownRow()?.Layer ?? 0, v => EditAndRefresh(p => p.Layer = v));
        AddButton(r2, "Under", 48f, () => Defer(() => EditAndRefresh(p => p.Layer = -1)));
        AddButton(r2, "Over", 44f, () => Defer(() => EditAndRefresh(p => p.Layer = 0)));

        var r3 = AddRow(parent, 22f);
        wLabel = AddStepper(r3, "W", () => state.ShownRow()?.CellsW ?? 0, v => EditAndRefresh(p => p.CellsW = Mathf.Max(0, v)));
        hLabel = AddStepper(r3, "H", () => state.ShownRow()?.CellsH ?? 0, v => EditAndRefresh(p => p.CellsH = Mathf.Max(0, v)));
        cxLabel = AddStepper(r3, "CX", () => state.ShownRow()?.CellsX ?? 0, v => EditAndRefresh(p => p.CellsX = v));
        cyLabel = AddStepper(r3, "CY", () => state.ShownRow()?.CellsY ?? 0, v => EditAndRefresh(p => p.CellsY = v));
        AddButton(r3, "Clear Cells", 78f, () => Defer(() => { state.ClearFootprint(Time.unscaledTime); RefreshStage(); UpdateTexts(); }));
    }

    private void BuildToolFooter(RectTransform parent)
    {
        var row = AddRow(parent, 22f);
        AddButton(row, "Fit", 40f, () => Defer(() => { state.FitMod(state.SelectedMod); RefreshStage(); UpdateTexts(); }));
        AddButton(row, "Unfit", 46f, () => Defer(() => { state.UnfitMod(state.SelectedMod); RefreshStage(); UpdateTexts(); }));
        AddButton(row, "Strip", 46f, () => Defer(() => { state.StripGun(); RefreshStage(); UpdateTexts(); }));
        AddFixedLabel(row, "Copy:", 38f);
        AddInput(row, copySourceGun, 130f, v => copySourceGun = v ?? string.Empty);
        AddButton(row, "Copy Mod", 70f, () => Defer(() =>
        {
            if (!state.CopyFromGun(copySourceGun, Time.unscaledTime))
                state.StatusMessage = $"No placement for {state.SelectedMod} on {copySourceGun}.";
            BuildWindow();
        }));
        AddInput(row, extraIdDraft, 120f, v => extraIdDraft = v ?? string.Empty);
        AddButton(row, "+Gun", 46f, () => Defer(() => { state.AddExtraId(extraIdDraft, isGun: true); extraIdDraft = string.Empty; BuildWindow(); }));
        AddButton(row, "+Mod", 46f, () => Defer(() => { state.AddExtraId(extraIdDraft, isGun: false); extraIdDraft = string.Empty; BuildWindow(); }));
    }

    private void EditAndRefresh(Action<GunModPlacement> change)
    {
        if (state.Edit(change, Time.unscaledTime))
            RefreshStage();
        UpdateTexts();
    }

    private void RefreshStage()
    {
        if (stage == null || state == null) return;
        state.CollectStageData(out var bodyShape, cellBuffer, overlayBuffer);
        Sprite gunSprite = !string.IsNullOrEmpty(state.SelectedGun) ? resolveGunSprite?.Invoke(state.SelectedGun) : null;
        stage.Render(gunSprite, bodyShape, cellBuffer, overlayBuffer, state.SelectedMod);
        lastSignature = state.Signature();
    }

    private void UpdateTexts()
    {
        if (statusLabel != null) statusLabel.text = state.StatusLine();
        if (pairLabel != null) pairLabel.text = state.PairLine();
        if (orderLabel != null)
        {
            var pairs = new List<(string, int)>(overlayBuffer.Count);
            for (int i = 0; i < overlayBuffer.Count; i++) pairs.Add((overlayBuffer[i].ModId, overlayBuffer[i].Layer));
            orderLabel.text = "Order: " + GunModEditorState.OrderLine(pairs);
        }
        var row = state.ShownRow();
        if (xLabel != null) xLabel.text = (row?.X ?? 0).ToString(CultureInfo.InvariantCulture);
        if (yLabel != null) yLabel.text = (row?.Y ?? 0).ToString(CultureInfo.InvariantCulture);
        if (rotLabel != null) rotLabel.text = (row?.NormalizedOrientation ?? 0).ToString(CultureInfo.InvariantCulture);
        if (flipButtonLabel != null) flipButtonLabel.text = row?.Flip == true ? "Flip: ON" : "Flip: OFF";
        if (layerLabel != null) layerLabel.text = (row?.Layer ?? 0).ToString(CultureInfo.InvariantCulture);
        if (wLabel != null) wLabel.text = (row?.CellsW ?? 0).ToString(CultureInfo.InvariantCulture);
        if (hLabel != null) hLabel.text = (row?.CellsH ?? 0).ToString(CultureInfo.InvariantCulture);
        if (cxLabel != null) cxLabel.text = (row?.CellsX ?? 0).ToString(CultureInfo.InvariantCulture);
        if (cyLabel != null) cyLabel.text = (row?.CellsY ?? 0).ToString(CultureInfo.InvariantCulture);
        if (spriteInput != null && !spriteInput.isFocused)
            spriteInput.SetTextWithoutNotify(GunModPlacementCodec.FormatSpriteKey(row));
        if (gridPreviewLabel != null)
        {
            var gun = state.StageGun;
            gridPreviewLabel.text = gun != null
                ? $"Preview ({GunModEditorState.PreviewGridWidth}x{GunModEditorState.PreviewGridHeight}): {GunModEditorState.FormatItemKey(gun.Definition.Id)} size {gun.Shape.Grid.Width}x{gun.Shape.Grid.Height}"
                : $"Preview ({GunModEditorState.PreviewGridWidth}x{GunModEditorState.PreviewGridHeight}): none";
        }
    }

    private void CycleTarget(int nextIndex) => Defer(() =>
    {
        if (state.Targets.Count == 0) return;
        if (state.Autosave) state.SaveIfDirty();
        int wrapped = (nextIndex % state.Targets.Count + state.Targets.Count) % state.Targets.Count;
        state.ActiveTarget = state.Targets[wrapped].Source;
        BuildWindow();
    });

    private int FindGunIndex(string gunId)
    {
        for (int i = 0; i < state.Guns.Count; i++)
            if (string.Equals(state.Guns[i].Id, gunId, StringComparison.Ordinal)) return i;
        return -1;
    }

    private void SelectGunIndex(int nextIndex) => Defer(() =>
    {
        if (state.Guns.Count == 0) return;
        int wrapped = (nextIndex % state.Guns.Count + state.Guns.Count) % state.Guns.Count;
        state.SelectedGun = state.Guns[wrapped].Id;
        state.RebuildStageGun();
        BuildWindow(fitView: true);
    });

    private TMP_Text AddStepper(RectTransform row, string label, Func<int> getter, Action<int> apply)
    {
        AddFixedLabel(row, label, 32f);
        AddButton(row, "-", 18f, () => Defer(() => apply(getter() - 1)));
        var valueLabel = AddFixedLabel(row, getter().ToString(CultureInfo.InvariantCulture), 34f, TextAlignmentOptions.Center);
        AddButton(row, "+", 18f, () => Defer(() => apply(getter() + 1)));
        return valueLabel;
    }

    private static RectTransform AddRow(RectTransform parent, float height)
    {
        var go = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        var hlg = go.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = 4f;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = true;
        var le = go.GetComponent<LayoutElement>();
        le.preferredHeight = le.minHeight = height;
        return rt;
    }

    private TMP_Text AddLabel(RectTransform parent, string text, float height)
    {
        var go = new GameObject("Lbl", typeof(RectTransform), typeof(LayoutElement));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        go.GetComponent<LayoutElement>().preferredHeight = height;
        var lbl = WindowUI.Label(rt, font, 10, TextAlignmentOptions.MidlineLeft);
        lbl.text = text;
        lbl.richText = true;
        return lbl;
    }

    private TMP_Text AddFixedLabel(RectTransform row, string text, float width, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
    {
        var go = new GameObject("FLbl", typeof(RectTransform), typeof(LayoutElement));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(row, false);
        var le = go.GetComponent<LayoutElement>();
        le.preferredWidth = le.minWidth = width;
        var lbl = WindowUI.Label(rt, font, 10, align);
        lbl.text = text;
        return lbl;
    }

    private void AddFlexLabel(RectTransform row, string text)
    {
        var go = new GameObject("XLbl", typeof(RectTransform), typeof(LayoutElement));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(row, false);
        go.GetComponent<LayoutElement>().flexibleWidth = 1f;
        var lbl = WindowUI.Label(rt, font, 10, TextAlignmentOptions.MidlineLeft);
        lbl.text = text;
        lbl.richText = true;
    }

    private TMP_Text AddButton(RectTransform row, string text, float width, Action onClick)
    {
        var go = new GameObject("Btn", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(row, false);
        var le = go.GetComponent<LayoutElement>();
        le.preferredWidth = le.minWidth = width;
        var img = go.GetComponent<Image>();
        img.color = new Color(0.18f, 0.21f, 0.27f);
        WindowUI.Button(img, onClick);
        var lbl = WindowUI.Label(WindowUI.Stretch(rt, "Label"), font, 10, TextAlignmentOptions.Center);
        lbl.text = text;
        lbl.richText = true;
        return lbl;
    }

    private void AddFlexButton(RectTransform row, string text, Action onClick)
    {
        var go = new GameObject("FBtn", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(row, false);
        go.GetComponent<LayoutElement>().flexibleWidth = 1f;
        var img = go.GetComponent<Image>();
        img.color = new Color(0.14f, 0.16f, 0.20f);
        WindowUI.Button(img, onClick);
        var lbl = WindowUI.Label(WindowUI.Stretch(rt, "Label"), font, 10, TextAlignmentOptions.MidlineLeft);
        lbl.text = " " + text;
        lbl.richText = true;
    }

    private TMP_InputField AddInput(RectTransform row, string initial, float width, Action<string> onEndEdit)
    {
        var go = new GameObject("Input", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(row, false);
        var le = go.GetComponent<LayoutElement>();
        le.preferredWidth = le.minWidth = width;
        var bg = go.GetComponent<Image>();
        bg.color = new Color(0.15f, 0.17f, 0.21f);
        var viewport = WindowUI.Stretch(rt, "Viewport");
        viewport.offsetMin = new Vector2(4f, 0f);
        viewport.offsetMax = new Vector2(-4f, 0f);
        viewport.gameObject.AddComponent<RectMask2D>();
        var txt = WindowUI.Label(WindowUI.Stretch(viewport, "Text"), font, 10, TextAlignmentOptions.MidlineLeft);
        var input = go.AddComponent<TMP_InputField>();
        input.targetGraphic = bg;
        input.textViewport = viewport;
        input.textComponent = txt;
        input.fontAsset = WindowUI.ResolveFont(font);
        input.pointSize = 10;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.SetTextWithoutNotify(initial ?? string.Empty);
        input.onEndEdit.AddListener(v => onEndEdit?.Invoke(v));
        return input;
    }

    private static bool IsTypingInInput()
    {
        var current = EventSystem.current?.currentSelectedGameObject;
        return current != null && current.TryGetComponent<TMP_InputField>(out var field) && field.isFocused;
    }

    private sealed class DragHandle : MonoBehaviour, IDragHandler
    {
        public RectTransform Target { get; set; }
        public void OnDrag(PointerEventData eventData)
        {
            if (Target != null && Target.parent is RectTransform host &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(host, eventData.position, eventData.pressEventCamera, out var cur) &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(host, eventData.position - eventData.delta, eventData.pressEventCamera, out var prev))
                Target.anchoredPosition += cur - prev;
        }
    }
}
