using System;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Diagnostics;

internal sealed class RuntimeStatsOverlay : IDisposable
{
    private readonly RuntimeLoop loop;
    private readonly RuntimeStatsDisplay display;
    private readonly Transform parent;
    private readonly TMP_FontAsset font;
    private GameObject canvas;
    private Series fps, tps;
    private double displayedTarget;

    internal RuntimeStatsOverlay(Transform parent, TMP_FontAsset font, RuntimeLoop loop, RuntimeStatsDisplay display)
    {
        this.parent = parent;
        this.font = font;
        this.loop = loop;
        this.display = display;
        display.Changed += Refresh;
    }

    internal void ReadShortcuts()
    {
        if (!Input.GetKey(KeyCode.F3)) return;
        if (Input.GetKeyDown(KeyCode.F)) Toggle(RuntimeStat.FPS);
        if (Input.GetKeyDown(KeyCode.T)) Toggle(RuntimeStat.TPS);
    }

    private void Toggle(RuntimeStat metric) => display.SetVisible(metric, (display.Visible & metric) == 0);

    private void Refresh()
    {
        if (display.Visible == RuntimeStat.None) { Close(); return; }
        if (canvas == null)
        {
            canvas = new GameObject("PO debug stats", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvas.transform.SetParent(parent, false);
            var layer = canvas.GetComponent<Canvas>();
            layer.renderMode = RenderMode.ScreenSpaceOverlay;
            layer.sortingOrder = short.MaxValue;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            fps = new Series(canvas.transform, font, "FPS", new Color(.44f, .91f, .70f));
            tps = new Series(canvas.transform, font, "TPS", new Color(.98f, .77f, .42f));
            loop.SampleCompleted += Sample;
            loop.TickRateChanged += TargetChanged;
        }
        bool showFps = (display.Visible & RuntimeStat.FPS) != 0;
        fps.Show(showFps, 8, loop.ActualFramesPerSecond);
        displayedTarget = loop.TargetTicksPerSecond;
        tps.Show((display.Visible & RuntimeStat.TPS) != 0, showFps ? 66 : 8, loop.ActualTicksPerSecond, displayedTarget);
    }

    private void TargetChanged()
    {
        if (displayedTarget != loop.TargetTicksPerSecond) Refresh();
    }

    private void Sample()
    {
        fps.Sample(loop.ActualFramesPerSecond, null);
        tps.Sample(loop.ActualTicksPerSecond, loop.TargetTicksPerSecond);
    }

    private void Close()
    {
        loop.SampleCompleted -= Sample;
        loop.TickRateChanged -= TargetChanged;
        if (canvas != null) { canvas.SetActive(false); UnityEngine.Object.Destroy(canvas); }
        canvas = null;
        fps = tps = null;
    }

    public void Dispose() { display.Changed -= Refresh; Close(); }

    private sealed class Series
    {
        private readonly RectTransform panel;
        private readonly TMP_Text label;
        private readonly StatsGraph graph;
        private readonly string name;

        internal Series(Transform parent, TMP_FontAsset font, string name, Color color)
        {
            this.name = name;
            var background = WindowUI.Panel(parent, name);
            var image = background.GetComponent<Image>();
            image.color = new Color(.06f, .07f, .09f, .89f);
            image.raycastTarget = false;
            image.maskable = false;
            panel = (RectTransform)background.transform;
            panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.up;
            panel.sizeDelta = new Vector2(190, 55);
            var bounds = WindowUI.Stretch(panel, "Samples");
            bounds.offsetMin = new Vector2(6, 5);
            bounds.offsetMax = new Vector2(-6, -21);
            graph = bounds.gameObject.AddComponent<StatsGraph>();
            graph.color = color;
            graph.raycastTarget = false;
            graph.maskable = false;
            label = WindowUI.Label(WindowUI.Stretch(panel, "Rate"), font, 13, TextAlignmentOptions.TopLeft);
            label.rectTransform.offsetMin = new Vector2(6, 0);
            label.rectTransform.offsetMax = new Vector2(-5, -2);
            label.color = color;
            label.raycastTarget = false;
            label.maskable = false;
        }

        internal void Show(bool visible, int top, double? actual, double? target = null)
        {
            if (!visible && panel.gameObject.activeSelf) graph.Clear();
            panel.gameObject.SetActive(visible);
            panel.anchoredPosition = new Vector2(8, -top);
            if (visible) DrawLabel(actual, target);
        }

        internal void Sample(double? actual, double? target)
        {
            if (!panel.gameObject.activeSelf || !actual.HasValue) return;
            graph.Append(actual.Value);
            DrawLabel(actual, target);
        }

        private void DrawLabel(double? actual, double? target)
        {
            string rate = actual.HasValue ? actual.Value.ToString(target.HasValue ? "0.0" : "0.#") : "—";
            label.text = target.HasValue ? $"{name}  {rate} / {target.Value:0.0}" : $"{name}  {rate}";
        }
    }
}

/// <summary>Up to sixty one-second samples in one UI mesh, oldest on the left.</summary>
internal sealed class StatsGraph : MaskableGraphic
{
    private readonly double[] samples = new double[60];
    private int next, count;
    internal void Clear() { next = count = 0; SetVerticesDirty(); }
    internal void Append(double value)
    {
        samples[next] = value;
        next = (next + 1) % samples.Length;
        if (count < samples.Length) count++;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var bounds = rectTransform.rect;
        double peak = 1;
        for (int i = 0; i < count; i++) peak = Math.Max(peak, samples[i]);
        float width = bounds.width / samples.Length;
        for (int i = 0; i < count; i++)
        {
            double value = samples[(next - count + samples.Length + i) % samples.Length];
            float x = bounds.xMax - (count - i) * width;
            float y = bounds.yMin + (float)(value / peak) * bounds.height;
            int first = mesh.currentVertCount;
            mesh.AddVert(new Vector2(x, bounds.yMin), color, Vector2.zero);
            mesh.AddVert(new Vector2(x, y), color, Vector2.zero);
            mesh.AddVert(new Vector2(x + width, y), color, Vector2.zero);
            mesh.AddVert(new Vector2(x + width, bounds.yMin), color, Vector2.zero);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);
        }
    }
}
