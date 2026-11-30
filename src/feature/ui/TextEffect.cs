using System;
using TMPro;
using UnityEngine;

namespace ProbablyOverhaul.Presentation;

/// <summary>A reusable declaration. The factory creates one playback for one mounted label.</summary>
public interface ITextEffect
{
    ITextPlayback Start(TMP_Text label);
}

public sealed class TextEffect : ITextEffect
{
    public static readonly TextEffect Typewriter = new(label => new RevealText(label, new TypewriterTiming(.025f)));
    public static readonly TextEffect Swing = new(label => new Sway(label));
    private readonly Func<TMP_Text, ITextPlayback> factory;
    public TextEffect(Func<TMP_Text, ITextPlayback> factory)
    {
        this.factory = factory ?? throw new ArgumentNullException(nameof(factory));
    }
    public static TextEffect Reveal(float charactersPerSecond)
    {
        if (!float.IsFinite(charactersPerSecond) || charactersPerSecond <= 0) throw new ArgumentOutOfRangeException(nameof(charactersPerSecond));
        return Reveal(new TypewriterTiming(1 / charactersPerSecond));
    }
    public static TextEffect Reveal(TypewriterTiming timing) => new(label => new RevealText(label,timing));
    public static TextEffect Reveal(TypewriterTiming timing, float startScale, float duration, Action glyphAppeared = null) =>
        new(label => new RevealText(label, timing, startScale, duration, glyphAppeared));
    public ITextPlayback Start(TMP_Text label) => factory(label) ?? throw new InvalidOperationException("The text effect returned no playback.");

    private sealed class RevealText : ITextPlayback
    {
        private readonly TMP_Text label;
        private readonly TypewriterTiming timing;
        private int count;
        private float delay;
        private int visible;
        private int pendingLayoutFrames;
        private readonly float initialScale, duration;
        private readonly Action glyphAppeared;
        private float elapsed;
        private float[] births;
        private int firstAnimating;
        internal RevealText(TMP_Text label, TypewriterTiming timing, float startScale = 1, float duration = 0, Action glyphAppeared = null)
        {
            if (!float.IsFinite(startScale) || !float.IsFinite(duration) || duration < 0) throw new ArgumentOutOfRangeException(nameof(duration));
            this.label = label; this.timing = timing;
            initialScale = startScale; this.duration = duration; this.glyphAppeared = glyphAppeared;
            label.maxVisibleCharacters = int.MaxValue;
            label.ForceMeshUpdate(true);
            count = label.textInfo.characterCount;
            label.maxVisibleCharacters = 0;
            if (duration > 0)
            {
                label.OnPreRenderText += ScaleGlyphs;
                label.GetComponent<TextWaveSpans>()?.AfterGlyphScaling();
            }
        }
        public bool Tick(float seconds)
        {
            if (count == 0 && label.text.Length != 0)
            {
                label.ForceMeshUpdate();
                count = label.textInfo.characterCount;
                if (count == 0 && ++pendingLayoutFrames <= 2) return true;
            }
            if (duration > 0 && (births == null || births.Length < count)) births = new float[count];
            elapsed += seconds;
            delay -= seconds;
            while (visible < count && delay <= 0)
            {
                var chars = label.textInfo.characterInfo;
                var letter = chars[visible++].character;
                if (births != null) births[visible - 1] = elapsed + delay;
                glyphAppeared?.Invoke();
                delay += timing.Delay(letter, visible < count ? chars[visible].character : (char?)null);
            }
            if (label.maxVisibleCharacters != visible) label.maxVisibleCharacters = visible;
            if (births != null && firstAnimating < visible)
            {
                while (firstAnimating < visible && elapsed - births[firstAnimating] >= duration) firstAnimating++;
                label.havePropertiesChanged = true;
                label.SetVerticesDirty();
            }
            return visible < count || delay > 0 || births != null && firstAnimating < visible;
        }
        private void ScaleGlyphs(TMP_TextInfo info)
        {
            if (births == null) return;
            for (int i = firstAnimating; i < visible && i < info.characterCount; i++)
            {
                var character = info.characterInfo[i];
                if (!character.isVisible) continue;
                var vertices = info.meshInfo[character.materialReferenceIndex].vertices;
                int start = character.vertexIndex;
                var midpoint = (vertices[start] + vertices[start + 2]) * .5f;
                float age = Mathf.Clamp01((elapsed - births[i]) / duration);
                float scale = 1 + (initialScale - 1) * (1 - age) * (1 - age);
                for (int corner = start; corner < start + 4; corner++) vertices[corner] = midpoint + (vertices[corner] - midpoint) * scale;
            }
        }
        public void Finish() { if (label != null) { label.OnPreRenderText -= ScaleGlyphs; label.maxVisibleCharacters = int.MaxValue; label.havePropertiesChanged = true; label.SetVerticesDirty(); } }
        public void Dispose() => Finish();
    }

    private sealed class Sway : ITextPlayback
    {
        private readonly RectTransform rect;
        private readonly Quaternion rest;
        private float time;
        internal Sway(TMP_Text label) { rect = label.rectTransform; rest = rect.localRotation; }
        public bool Tick(float seconds)
        {
            time += seconds;
            rect.localRotation = rest * Quaternion.Euler(0,0,5 * Mathf.Sin(time * 4));
            return true;
        }
        public void Finish() { if (rect != null) rect.localRotation = rest; }
        public void Dispose() => Finish();
    }
}

/// <summary>Seconds after each displayed glyph. TMP resolves rich-text markup before timing.</summary>
public readonly struct TypewriterTiming
{
    private readonly float normal, middle, end;
    private readonly bool collapsePunctuation, pauseAtNewline, pauseAtEnd;
    public TypewriterTiming(float normal, float? middle = null, float? end = null, bool collapsePunctuation = false,
        bool pauseAtNewline = true, bool pauseAtEnd = true)
    {
        this.normal = normal; this.middle = middle ?? normal; this.end = end ?? normal;
        if (!float.IsFinite(normal) || !float.IsFinite(this.middle) || !float.IsFinite(this.end) ||
            normal < 0 || this.middle < 0 || this.end < 0) throw new ArgumentOutOfRangeException(nameof(normal));
        this.collapsePunctuation = collapsePunctuation; this.pauseAtNewline = pauseAtNewline; this.pauseAtEnd = pauseAtEnd;
    }
    public TypewriterTiming AtSpeed(float speed)
    {
        if (!float.IsFinite(speed) || speed <= 0) throw new ArgumentOutOfRangeException(nameof(speed));
        return new TypewriterTiming(normal / speed, middle / speed, end / speed, collapsePunctuation, pauseAtNewline, pauseAtEnd);
    }
    internal float Delay(char value, char? next)
    {
        if (!next.HasValue && !pauseAtEnd || !pauseAtNewline && value is '\n' or '\r') return 0;
        if (collapsePunctuation && next.HasValue && char.IsPunctuation(value) && char.IsPunctuation(next.Value)) return normal;
        return value switch { ')' or ',' or '-' or ':' or ';' => middle, '!' or '.' or '?' => end, _ => normal };
    }
}

public interface ITextPlayback : IDisposable
{
    /// <summary>Return true while another frame is needed.</summary>
    bool Tick(float unscaledSeconds);
    void Finish();
}

/// <summary>Effect lifetime belongs to this label. Hidden or finished text does no per-frame work.</summary>
public sealed class TextPlayback : MonoBehaviour
{
    private ITextPlayback player;
    public bool IsPlaying => player != null && enabled;
    public static TextPlayback Show(TMP_Text label, string value, ITextEffect effect = null)
    {
        var host = label.GetComponent<TextPlayback>();
        if (host != null) host.Release();
        label.renderMode = TextRenderFlags.Render;
        TextWaveSpans.Bind(label, value);
        label.text = value;
        if (effect == null) return host;
        if (host == null) host = label.gameObject.AddComponent<TextPlayback>();
        host.enabled = false;
        host.player = effect.Start(label) ?? throw new InvalidOperationException("The text effect returned no playback.");
        host.enabled = true;
        return host;
    }
    public void Finish()
    {
        if (!IsPlaying) return;
        enabled = false;
        player.Finish();
    }
    private void Update()
    {
        try { if (!player.Tick(Time.unscaledDeltaTime)) Finish(); }
        catch { enabled = false; throw; }
    }
    public void Release()
    {
        var current = player; player = null; enabled = false;
        current?.Dispose();
    }
    private void OnDestroy() => Release();
}
