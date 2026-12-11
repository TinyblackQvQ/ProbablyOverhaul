using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

/// <summary>PO summary widgets share the shop font, sprite and localization resources.</summary>
internal static class RunSummaryWidgets
{
    private static Color Hex(uint rgb) => new Color32((byte)(rgb >> 16),(byte)(rgb >> 8),(byte)rgb,255);
    internal static readonly Color Cream = Hex(0xd1c8a5), Grey = Hex(0xa8aea5), Teal = Hex(0x8abfbb), DarkTeal = Hex(0x45918b),
        Gold = Hex(0xe0d09b), White = Hex(0xfefefe), Subtitle = Hex(0xc4c4b0), Rust = Hex(0x9b4a3d),
        Amber = Hex(0xdba873), Green = Hex(0x9cdb73), Red = Hex(0xcc4849);

    internal static LayoutElement Size(RectTransform rect) => rect.GetComponent<LayoutElement>() ?? rect.gameObject.AddComponent<LayoutElement>();
    internal static void Width(RectTransform rect,float width)
    {
        var size = Size(rect);
        size.minWidth = size.preferredWidth = width;
        size.flexibleWidth = 0;
    }
    internal static void Flexible(RectTransform rect) => Size(rect).flexibleWidth = 1;
    internal static void Expand(RectTransform rect) => rect.GetComponent<HorizontalOrVerticalLayoutGroup>().childForceExpandWidth = true;
    internal static void Padding(RectTransform rect,int x,int y) => rect.GetComponent<LayoutGroup>().padding = new RectOffset(x,x,y,y);

    internal static TextMeshProUGUI Label(SummaryLayout b,string value,float size,Color color,bool bold=false,bool heading=false,bool wrap=true)
    {
        var text = b.Text(Rect(b.CurrentContainer,"label"),value,size,color,heading);
        text.enableWordWrapping = wrap;
        text.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        return text;
    }
    internal static void Section(SummaryLayout b,string title) => Label(b,title,22,Cream,true,wrap:false);
    internal static void Box(SummaryLayout b,float width)
    {
        b.BeginPanel(width,-1,TextAnchor.UpperLeft,18,10);
        Expand(b.CurrentContainer); Padding(b.CurrentContainer,24,18);
    }
    internal static void Stat(SummaryLayout b,string title,string value,Color color)
    {
        b.BeginPanel(289.5f,84,TextAnchor.MiddleLeft,10,2);
        Expand(b.CurrentContainer); Padding(b.CurrentContainer,18,8);
        Label(b,title,16,Grey,wrap:false); Label(b,value,28,color,true,wrap:false); b.End();
    }
    internal static void Fact(SummaryLayout b,string title,string value)
    {
        b.BeginColumn(2);
        Width(b.CurrentContainer,376); Expand(b.CurrentContainer);
        Label(b,title,16,Teal); Label(b,value,20,Grey); b.End();
    }
    internal static void Cell(SummaryLayout b,float width,string title,string value,Color color,string note=null)
    {
        b.BeginColumn(2); Width(b.CurrentContainer,width); Expand(b.CurrentContainer);
        Label(b,title,16,Grey); Label(b,value,26,color,true,wrap:false);
        if (!string.IsNullOrEmpty(note)) Label(b,note,16,Grey);
        b.End();
    }
    internal static void KeyValue(SummaryLayout b,string title,string value,float size,bool bold=false)
    {
        b.BeginRow(16,TextAnchor.MiddleLeft); Label(b,title,size,bold ? Cream : Grey,bold,wrap:false);
        b.AddFlexibleSpace(); Label(b,value,size,Cream,bold,wrap:false); b.End();
    }
    internal static string Number(long value) => value.ToString("N0",CultureInfo.InvariantCulture);
    internal static string Money(decimal value) => value.ToString("N0",CultureInfo.InvariantCulture) + " <sprite name=\"c\" tint=1 >";

    internal static void Chart(SummaryLayout b,string title,IReadOnlyList<long> series,int first,Color color)
    {
        if (series.Count == 0 || first < 0) return;
        int stride = 1 + (series.Count - 1) / 150;
        var values = new long[1 + (series.Count - 1) / stride];
        for (int i = 0; i < series.Count; i++) values[i / stride] = Math.Max(values[i / stride],series[i]);
        long peak = values.Max();
        int brightest = Array.IndexOf(values,peak);
        float gap = values.Length > 90 ? 1 : values.Length > 45 ? 2 : 3;
        float width = Mathf.Max(1,Mathf.Floor((1200 - gap * (values.Length - 1)) / values.Length));
        b.BeginColumn(6); Expand(b.CurrentContainer); Section(b,title);
        b.BeginRow(gap,TextAnchor.LowerLeft);
        var size = Size(b.CurrentContainer);
        size.minHeight = size.preferredHeight = 110;
        size.flexibleHeight = 0;
        for (int i = 0; i < values.Length; i++)
            ColorBlock(b.CurrentContainer,width,Mathf.Max(2,Mathf.Round(110f * values[i] / Math.Max(1,peak))),i == brightest ? Gold : color);
        b.End(); b.AddSeparator(); b.BeginRow(8,TextAnchor.MiddleLeft);
        string day = b.Skin.Translate?.Invoke("Mechanic","mech_day_label") ?? "Day {0}";
        Label(b,string.Format(day,first),16,Grey,wrap:false); b.AddFlexibleSpace();
        Label(b,string.Format(day,(long)first + series.Count - 1),16,Grey,wrap:false);
        b.End(); b.End();
    }

    internal static void Segments(SummaryLayout b, IEnumerable<(string Name, long Value, Color Color)> source, bool money)
    {
        var rows = source.Where(row => row.Value > 0).ToArray();
        if (rows.Length == 0) return;
        decimal total = rows.Sum(row => (decimal)row.Value);
        const float gap = 2, height = 28;
        float available = 1200 - gap * (rows.Length - 1);
        float filled = 0;
        b.BeginRow(gap, TextAnchor.MiddleLeft);
        var bar = b.CurrentContainer.GetComponent<LayoutElement>() ?? b.CurrentContainer.gameObject.AddComponent<LayoutElement>();
        bar.preferredHeight = bar.minHeight = height;
        bar.flexibleHeight = 0;
        for (int i = 0; i < rows.Length; i++)
        {
            float width = i == rows.Length - 1 ? Mathf.Max(1, available - filled)
                : Mathf.Max(gap, Mathf.Round(available * (float)rows[i].Value / (float)total));
            ColorBlock(b.CurrentContainer, width, height, rows[i].Color);
            filled += width;
        }
        b.End();

        for (int i = 0; i < rows.Length; i++)
        {
            if (i % 3 == 0) b.BeginRow(36, TextAnchor.MiddleLeft);
            var row = rows[i];
            b.BeginRow(10, TextAnchor.MiddleLeft);
            Width(b.CurrentContainer, 376);
            ColorBlock(b.CurrentContainer, 14, 14, row.Color);
            Label(b, row.Name, 18, Grey, wrap: false);
            b.AddFlexibleSpace();
            Label(b, money ? Money(row.Value) : Number(row.Value), 18, Cream, wrap: false);
            b.End();
            if (i % 3 == 2 || i == rows.Length - 1) b.End();
        }
    }

    private static void ColorBlock(RectTransform parent, float width, float height, Color color)
    {
        var rect = Rect(parent, "block");
        var fill = rect.gameObject.AddComponent<Image>();
        fill.color = color;
        fill.raycastTarget = false;
        var size = rect.gameObject.AddComponent<LayoutElement>();
        size.minWidth = size.preferredWidth = width;
        size.minHeight = size.preferredHeight = height;
        size.flexibleHeight = size.flexibleWidth = 0;
    }

    internal static RectTransform Rect(Transform parent, string name)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }
    internal static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
    internal static void Vertical(RectTransform rect, float spacing)
    {
        var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = spacing;
        layout.childControlHeight = layout.childControlWidth = layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
    }
}
