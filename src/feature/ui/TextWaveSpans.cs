using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;

namespace ProbablyOverhaul.Presentation;

/// <summary>TMP supplies fresh, unmodified vertices when text, wrapping, or the typewriter changes.</summary>
internal sealed class TextWaveSpans : MonoBehaviour
{
    private struct Glyph
    {
        internal int Material, Vertex, Phase;
        internal bool Slide;
        internal float Amplitude, A, B, C, D;
    }
    private readonly List<Glyph> glyphs = new();
    private TMP_Text label;
    private float started;
    internal static void Bind(TMP_Text label, string value)
    {
        var spans = label.GetComponent<TextWaveSpans>();
        bool needed = value?.IndexOf("<link=\"po.wave/", StringComparison.Ordinal) >= 0 || value?.IndexOf("<link=\"po.slide/", StringComparison.Ordinal) >= 0;
        if (spans != null) spans.enabled = false;
        if (!needed) return;
        if (spans == null) spans = label.gameObject.AddComponent<TextWaveSpans>();
        spans.label = label;
        spans.started = Time.unscaledTime;
        spans.enabled = true;
    }
    private void OnEnable()
    {
        label ??= GetComponent<TMP_Text>();
        label.OnPreRenderText += Read;
    }
    internal void AfterGlyphScaling()
    {
        if (!isActiveAndEnabled) return;
        label.OnPreRenderText -= Read;
        label.OnPreRenderText += Read;
    }
    private void OnDisable() { label.OnPreRenderText -= Read; glyphs.Clear(); }
    private void Read(TMP_TextInfo info)
    {
        glyphs.Clear();
        for (int i = 0; i < info.linkCount; i++)
        {
            var span = info.linkInfo[i];
            string key = span.GetLinkID();
            bool slide = key.StartsWith("po.slide/", StringComparison.Ordinal);
            if ((!slide && !key.StartsWith("po.wave/", StringComparison.Ordinal)) ||
                !float.TryParse(key.Substring(slide ? 9 : 8), NumberStyles.Float, CultureInfo.InvariantCulture, out var scale)) continue;
            int end = Math.Min(span.linkTextfirstCharacterIndex + span.linkTextLength, label.maxVisibleCharacters);
            for (int j = span.linkTextfirstCharacterIndex; j < end; j++)
            {
                var ch = info.characterInfo[j];
                if (!ch.isVisible) continue;
                var v = info.meshInfo[ch.materialReferenceIndex].vertices;
                int k = ch.vertexIndex;
                glyphs.Add(new Glyph { Material = ch.materialReferenceIndex, Vertex = k, Phase = j, Slide = slide,
                    Amplitude = (slide ? 5f : 7.27f) * ch.scale * scale,
                    A = slide ? v[k].x : v[k].y, B = slide ? v[k+1].x : v[k+1].y,
                    C = slide ? v[k+2].x : v[k+2].y, D = slide ? v[k+3].x : v[k+3].y });
            }
        }
        Offset();
    }
    private void Offset()
    {
        float time = Time.unscaledTime - started;
        foreach (var g in glyphs)
        {
            var v = label.textInfo.meshInfo[g.Material].vertices;
            int k = g.Vertex;
            if (g.Slide)
            {
                float shift = g.Amplitude * Mathf.Sin(time * 3);
                v[k].x = g.A + shift; v[k+1].x = g.B - shift; v[k+2].x = g.C - shift; v[k+3].x = g.D + shift;
                continue;
            }
            float d = g.Amplitude * Mathf.Sin(time * 4 + g.Phase * .4f);
            v[k].y = g.A + d; v[k+1].y = g.B + d; v[k+2].y = g.C + d; v[k+3].y = g.D + d;
        }
    }
    private void LateUpdate()
    {
        if (glyphs.Count == 0 || label.havePropertiesChanged) return;
        Offset();
        label.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices);
    }
}
