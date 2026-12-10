using System;
using System.Collections.Generic;
using ProbablyOverhaul.Presentation;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Manufacturing.Editor;

/// <summary>Companion draggable Matrix overview popup (up to 10 gun columns) and Sprite Picker popup (520x720) for <see cref="GunModEditorWindow"/>.</summary>
public class GunModEditorPopups : IDisposable
{
    private readonly RectTransform parent;
    private readonly TMP_FontAsset font;
    private GameObject matrixRoot;
    private RectTransform matrixContent;
    private GameObject pickerRoot;
    private RectTransform pickerListContent;
    private IReadOnlyList<(string Key, Sprite Sprite)> cachedSprites = Array.Empty<(string Key, Sprite Sprite)>();
    private string pickerFilter = string.Empty;

    public GunModEditorPopups(RectTransform parent, TMP_FontAsset font)
    {
        this.parent = parent;
        this.font = font;
    }

    public void BringToFront()
    {
        if (matrixRoot != null) matrixRoot.transform.SetAsLastSibling();
        if (pickerRoot != null) pickerRoot.transform.SetAsLastSibling();
    }

    public void OpenMatrix(GunModEditorState state, Action<string, string> onSelectPair)
    {
        CloseMatrix();
        if (parent == null || state == null) return;
        int gunCount = Mathf.Min(GunModEditorState.MatrixMaxGuns, state.Guns.Count);
        float width = Mathf.Clamp(220f + gunCount * 76f, 420f, 1020f);
        matrixRoot = CreatePopupFrame("GunModEditorMatrix", "Compatibility Matrix", width, 680f, CloseMatrix, out matrixContent);
        PopulateMatrix(state, onSelectPair);
    }

    public void OpenSpritePicker(GunModEditorState state, Action<string> onPickKey)
    {
        ClosePicker();
        if (parent == null || state == null) return;
        cachedSprites = state.Registry.Environment?.EnumerateSprites() ?? Array.Empty<(string Key, Sprite Sprite)>();
        pickerRoot = CreatePopupFrame("GunModEditorSpritePicker", "Sprite Picker", 520f, 720f, ClosePicker, out var body, headerHeight: 62f);
        var rt = pickerRoot.GetComponent<RectTransform>();
        var searchHost = WindowUI.Box(rt, "SearchRow", 6, 32, 508f, 24f);
        var input = MakeInput(searchHost, pickerFilter, 508f, 22f, val =>
        {
            pickerFilter = val ?? string.Empty;
            PopulateSpriteList(onPickKey);
        });
        input.placeholder = null;
        pickerListContent = body;
        PopulateSpriteList(onPickKey);
    }

    public void CloseMatrix()
    {
        if (matrixRoot != null) UnityEngine.Object.Destroy(matrixRoot);
        matrixRoot = null;
        matrixContent = null;
    }

    public void ClosePicker()
    {
        if (pickerRoot != null) UnityEngine.Object.Destroy(pickerRoot);
        pickerRoot = null;
        pickerListContent = null;
        cachedSprites = Array.Empty<(string Key, Sprite Sprite)>();
    }

    public void Dispose()
    {
        CloseMatrix();
        ClosePicker();
    }

    private void PopulateMatrix(GunModEditorState state, Action<string, string> onSelectPair)
    {
        if (matrixContent == null) return;
        ClearChildren(matrixContent);
        int gunCount = Mathf.Min(GunModEditorState.MatrixMaxGuns, state.Guns.Count);
        if (state.Guns.Count > gunCount)
        {
            var noteRow = MakeRow(matrixContent, 20f);
            MakeCell(noteRow, $"Showing first {gunCount} of {state.Guns.Count} guns.", 200f + gunCount * 74f,
                new Color(0.18f, 0.16f, 0.11f), TextAlignmentOptions.MidlineLeft);
        }
        var header = MakeRow(matrixContent, 22f);
        MakeCell(header, "Mod \\ Gun", 200f, new Color(0.16f, 0.18f, 0.22f));
        for (int g = 0; g < gunCount; g++)
            MakeCell(header, ShortId(state.Guns[g].Id, 10), 72f, new Color(0.16f, 0.18f, 0.22f));

        for (int m = 0; m < state.Mods.Count; m++)
        {
            var mod = state.Mods[m];
            var row = MakeRow(matrixContent, 20f);
            MakeCell(row, $"{mod.Id} ({mod.Slot})", 200f, new Color(0.12f, 0.14f, 0.17f), TextAlignmentOptions.MidlineLeft);
            for (int g = 0; g < gunCount; g++)
            {
                string gunId = state.Guns[g].Id;
                string modId = mod.Id;
                int st = state.PairState(gunId, modId, out bool fromTable);
                string tag = GunModEditorState.StateTag(st, fromTable);
                var btn = MakeButton(row, tag, 72f, 18f, () =>
                {
                    onSelectPair?.Invoke(gunId, modId);
                    PopulateMatrix(state, onSelectPair);
                });
                btn.GetComponent<Image>().color = new Color(0.14f, 0.16f, 0.20f);
            }
        }
    }

    private void PopulateSpriteList(Action<string> onPickKey)
    {
        if (pickerListContent == null) return;
        ClearChildren(pickerListContent);
        string query = pickerFilter.Trim();
        for (int i = 0; i < cachedSprites.Count; i++)
        {
            var (key, sprite) = cachedSprites[i];
            if (query.Length > 0 && key.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
            var row = MakeRow(pickerListContent, 28f);
            var thumb = new GameObject("Thumb", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            var trt = thumb.GetComponent<RectTransform>();
            trt.SetParent(row, false);
            trt.sizeDelta = new Vector2(26f, 24f);
            var tl = thumb.GetComponent<LayoutElement>();
            tl.preferredWidth = tl.minWidth = 26f;
            tl.preferredHeight = tl.minHeight = 24f;
            var img = thumb.GetComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            string captured = key;
            MakeButton(row, captured, 456f, 24f, () =>
            {
                ClosePicker();
                onPickKey?.Invoke(captured);
            }, TextAlignmentOptions.MidlineLeft);
        }
    }

    private static void ClearChildren(RectTransform container)
    {
        for (int i = container.childCount - 1; i >= 0; i--)
            UnityEngine.Object.Destroy(container.GetChild(i).gameObject);
    }

    private GameObject CreatePopupFrame(string name, string title, float width, float height, Action onClose,
        out RectTransform content, float headerHeight = 32f)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(width, height);
        rt.anchoredPosition = new Vector2(24f, 0f);
        go.GetComponent<Image>().color = new Color(0.08f, 0.09f, 0.12f, 0.98f);
        go.transform.SetAsLastSibling();

        var top = WindowUI.Box(rt, "Header", 0, 0, width, 26f);
        top.gameObject.AddComponent<Image>().color = new Color(0.14f, 0.16f, 0.21f, 1f);
        top.gameObject.AddComponent<PopupDragHandle>().Target = rt;
        var label = WindowUI.Label(WindowUI.Stretch(top, "Title"), font, 12, TextAlignmentOptions.MidlineLeft);
        label.text = "  " + title;
        var closeRt = WindowUI.Box(top, "Close", width - 26f, 2f, 22f, 22f);
        var closeImg = WindowUI.Image(closeRt, null, new Color(0.45f, 0.18f, 0.18f));
        WindowUI.Button(closeImg, onClose);
        var closeTxt = WindowUI.Label(WindowUI.Stretch(closeRt, "Label"), font, 11, TextAlignmentOptions.Center);
        closeTxt.text = "X";

        var view = WindowUI.Box(rt, "Viewport", 6, headerHeight, width - 12, height - headerHeight - 6);
        view.gameObject.AddComponent<Image>().color = new Color(0.06f, 0.07f, 0.09f, 1f);
        view.gameObject.AddComponent<RectMask2D>();
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view;
        scroll.horizontal = true;
        scroll.vertical = true;
        scroll.scrollSensitivity = 24f;

        var inner = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content = inner.GetComponent<RectTransform>();
        content.SetParent(view, false);
        content.anchorMin = content.anchorMax = content.pivot = new Vector2(0f, 1f);
        var vlg = inner.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 2f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = false;
        vlg.childForceExpandHeight = false;
        var fitter = inner.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = content;
        return go;
    }

    private static RectTransform MakeRow(RectTransform parent, float height)
    {
        var go = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.sizeDelta = new Vector2(0f, height);
        var hlg = go.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = 2f;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;
        var le = go.GetComponent<LayoutElement>();
        le.preferredHeight = le.minHeight = height;
        return rt;
    }

    private void MakeCell(RectTransform row, string text, float width, Color bg, TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        var go = new GameObject("Cell", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(row, false);
        rt.sizeDelta = new Vector2(width, 18f);
        var le = go.GetComponent<LayoutElement>();
        le.preferredWidth = le.minWidth = width;
        le.preferredHeight = le.minHeight = 18f;
        go.GetComponent<Image>().color = bg;
        var lbl = WindowUI.Label(WindowUI.Stretch(rt, "Label"), font, 10, align);
        lbl.text = text;
        lbl.richText = true;
    }

    private GameObject MakeButton(RectTransform row, string text, float width, float height, Action onClick, TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        var go = new GameObject("Btn", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(row, false);
        rt.sizeDelta = new Vector2(width, height);
        var le = go.GetComponent<LayoutElement>();
        le.preferredWidth = le.minWidth = width;
        le.preferredHeight = le.minHeight = height;
        var img = go.GetComponent<Image>();
        img.color = new Color(0.16f, 0.19f, 0.24f);
        WindowUI.Button(img, onClick);
        var lbl = WindowUI.Label(WindowUI.Stretch(rt, "Label"), font, 10, align);
        lbl.text = align == TextAlignmentOptions.MidlineLeft ? " " + text : text;
        lbl.richText = true;
        return go;
    }

    private TMP_InputField MakeInput(RectTransform row, string initial, float width, float height, Action<string> onChanged)
    {
        var go = new GameObject("Input", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(row, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(width, height);
        var le = go.GetComponent<LayoutElement>();
        le.preferredWidth = le.minWidth = width;
        le.preferredHeight = le.minHeight = height;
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
        input.onValueChanged.AddListener(v => onChanged?.Invoke(v));
        return input;
    }

    private static string ShortId(string id, int max) =>
        string.IsNullOrEmpty(id) || id.Length <= max ? (id ?? string.Empty) : id.Substring(0, max);

    private sealed class PopupDragHandle : MonoBehaviour, IDragHandler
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
