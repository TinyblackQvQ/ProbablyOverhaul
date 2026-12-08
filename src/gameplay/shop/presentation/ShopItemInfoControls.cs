using System;
using System.Collections.Generic;
using ProbablyOverhaul.Presentation;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

/// <summary>Mounted rows for a composition containing custom controls. Ordinary text keeps the shop's TMP pagination.</summary>
public class ShopItemInfoControls
{
    private static readonly ItemInfoRowRenderer LayoutRenderer = context =>
    {
        var layout = new UnityInfoView(context.Root, context.Font, context.TextColor,
            context.Visuals?.TooltipFontSize ?? 16, UiTextAlignment.Left, context.Visuals?.Assets);
        return new ItemInfoRowBinding(layout.Show);
    };

    private sealed class Slot
    {
        internal ItemInfoRowRenderer Factory;
        internal RectTransform Root;
        internal ItemInfoRowBinding Binding;
        internal void Unmount()
        {
            try { Binding?.Release?.Invoke(); }
            catch (Exception error) { Debug.LogException(error); }
            Binding = null;
            if (Root != null)
            {
                Root.gameObject.SetActive(false);
                Root.SetParent(null, false);
                UnityEngine.Object.Destroy(Root.gameObject);
                Root = null;
            }
        }
    }

    private readonly List<Slot> slots = new();
    private RectTransform viewport, content;
    private ScrollRect scroll;
    public bool Visible => viewport != null && viewport.gameObject.activeSelf;

    public bool Apply(ShopItemInfoRows rows, TMP_Text status, bool newContext, ShopViewResources visuals = null)
    {
        while (slots.Count > rows.Count)
        {
            int last = slots.Count - 1;
            slots[last].Unmount();
            slots.RemoveAt(last);
        }
        bool custom = false;
        for (int i = 0; i < rows.Count; i++)
        {
            if (i == slots.Count) slots.Add(new Slot());
            var slot = slots[i];
            var presentation = rows[i].Presentation;
            var factory = presentation is UiStyle ? LayoutRenderer : (presentation as UnityItemInfoRow)?.Mount;
            if (newContext || slot.Factory != factory) slot.Unmount();
            slot.Factory = factory;
            custom |= factory != null;
        }
        if (!custom)
        {
            if (viewport != null)
            {
                foreach (var slot in slots) slot.Unmount();
                Hide();
            }
            return false;
        }

        if (viewport == null) CreateViewport(status.rectTransform);
        viewport.gameObject.SetActive(true);
        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            bool mount = slot.Binding == null;
            if (mount)
            {
                var row = WindowUI.Stretch(content, "Item information row");
                slot.Root = row;
                row.SetSiblingIndex(i);
                try
                {
                    var context = new ItemInfoRowContext(row, status.font, status.color, rows.SelectedItem, rows.View, visuals);
                    slot.Binding = (slot.Factory ?? ItemInfoRowWidgets.Plain)(context)
                        ?? throw new InvalidOperationException("A display renderer must return a row binding.");
                }
                catch { slot.Unmount(); throw; }
            }
            if (mount || rows.RowChanged(i)) slot.Binding.Update(rows[i]);
        }
        if (newContext) { scroll.StopMovement(); content.anchoredPosition = Vector2.zero; }
        return true;
    }

    private void CreateViewport(RectTransform parent)
    {
        viewport = WindowUI.Stretch(parent, "Item information viewport");
        viewport.gameObject.AddComponent<RectMask2D>();
        viewport.gameObject.AddComponent<Image>().color = Color.clear;
        scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 20;
        content = WindowUI.Stretch(viewport, "Rows");
        content.anchorMin = new Vector2(0, 1);
        content.pivot = new Vector2(.5f, 1);
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        layout.spacing = 2;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = content;
    }

    internal void Hide() { if (Visible) viewport.gameObject.SetActive(false); }
    internal float MeasurePreferredWidth()
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        return LayoutUtility.GetPreferredWidth(content);
    }
    internal float MeasureHeight()
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        return LayoutUtility.GetPreferredHeight(content);
    }
    internal void Scroll(float delta)
    {
        float overflow = content.rect.height - viewport.rect.height;
        if (overflow > 0) scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + delta * scroll.scrollSensitivity / overflow);
    }
    internal void Clear()
    {
        foreach (var slot in slots) slot.Unmount();
        slots.Clear();
        Hide();
    }
}
