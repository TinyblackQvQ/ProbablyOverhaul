using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProbablyOverhaul.Unity.Visuals;

/// <summary>Owns one prefix texture. Its contents remain available until the next composition or disposal.</summary>
public interface IPrefixCompositor : IDisposable
{
    /// <summary>Returns a texture, its valid UV region, and the supplied item-local bounds.</summary>
    RenderLayerContent Compose(IReadOnlyList<RenderLayerContent> layers, Rect bounds);
}

public class RenderPrefix : IDisposable
{
    private readonly Stage[] stages;
    private readonly Func<IPrefixCompositor> createCompositor;
    private readonly Func<RenderLayerContent> readBaseLayer;
    private int firstDirty = int.MaxValue;
    private bool disposed;
    internal bool IncludesBase => stages.Length > 0 && stages[0].IncludeBase;
    internal bool HasDirty => firstDirty < stages.Length;
    public int FirstVisibleLayer { get; }

    internal RenderPrefix(RenderLayerBinding[] layers, Func<IPrefixCompositor> createCompositor,
        Func<RenderLayerContent> readBaseLayer = null)
    {
        this.createCompositor = createCompositor;
        this.readBaseLayer = readBaseLayer;
        var entries = new List<Stage>();
        int start = 0;
        for (int i = 0; i < layers.Length; i++)
        {
            var layer = layers[i];
            if (layer.PrefixEffect == null) continue;
            if (createCompositor == null)
                throw new InvalidOperationException("A prefix compositor is required by layer " + layer.Id + ".");
            layer.PrefixIndex = entries.Count;
            var inputs = new RenderLayerBinding[i - start];
            Array.Copy(layers, start, inputs, 0, inputs.Length);
            foreach (var input in inputs) input.NextPrefixIndex = entries.Count;
            bool includeBase = entries.Count == 0 && readBaseLayer != null;
            entries.Add(new Stage(layer, inputs, includeBase));
            start = i;
        }
        stages = entries.ToArray();
        FirstVisibleLayer = start;
    }

    internal void InvalidateBase()
    {
        if (stages.Length == 0 || !stages[0].IncludeBase) return;
        InvalidateInput(0);
    }

    internal void Invalidate(RenderLayerBinding layer)
    {
        if (layer.PrefixIndex >= 0) Mark(layer.PrefixIndex);
        else InvalidateInput(layer.NextPrefixIndex);
    }

    private void InvalidateInput(int index)
    {
        if (index < 0) return;
        stages[index].InputDirty = true;
        Mark(index);
    }

    private void Mark(int index)
    {
        stages[index].Dirty = true;
        if (index < firstDirty) firstDirty = index;
    }

    internal void Resolve(ItemRenderBinding binding)
    {
        int i = firstDirty;
        firstDirty = int.MaxValue;
        try
        {
            for (; !disposed && i < stages.Length; i++)
            {
                var stage = stages[i];
                if (!stage.Dirty) continue;
                if (stage.InputDirty)
                {
                    Rect? bounds = null;
                    int offset = 0;
                    if (stage.IncludeBase)
                    {
                        var baseContent = readBaseLayer();
                        stage.Contents[0] = baseContent;
                        offset = 1;
                        if (baseContent.Bounds.HasValue || baseContent.Texture != null || baseContent.Material != null)
                            bounds = baseContent.Bounds ?? RenderLayerContent.ItemBounds;
                    }
                    for (int j = 0; j < stage.Inputs.Length; j++)
                    {
                        var content = stage.Inputs[j].Current;
                        stage.Contents[offset + j] = content;
                        if (!content.Bounds.HasValue && content.Texture == null && content.Material == null) continue;
                        var rect = content.Bounds ?? RenderLayerContent.ItemBounds;
                        bounds = bounds is Rect combined
                            ? Rect.MinMaxRect(Math.Min(combined.xMin, rect.xMin), Math.Min(combined.yMin, rect.yMin),
                                Math.Max(combined.xMax, rect.xMax), Math.Max(combined.yMax, rect.yMax))
                            : rect;
                    }
                    if (stage.Compositor == null)
                    {
                        var compositor = createCompositor() ?? throw new InvalidOperationException("Prefix compositor factory returned null.");
                        if (disposed) { compositor.Dispose(); return; }
                        stage.Compositor = compositor;
                    }
                    stage.Prefix = stage.Compositor.Compose(stage.Contents, bounds ?? RenderLayerContent.ItemBounds);
                    if (disposed) return;
                    stage.InputDirty = false;
                }

                var layer = stage.Layer;
                var result = binding.ResolvePrefix(layer, stage.Prefix);
                if (disposed) return;
                // The effect or its input can update a GPU texture in place.
                if (layer.NextPrefixIndex >= 0)
                {
                    var next = stages[layer.NextPrefixIndex];
                    next.Dirty = next.InputDirty = true;
                }
                layer.Apply(result);
                stage.Dirty = false;
            }
        }
        catch
        {
            firstDirty = i;
            throw;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (var stage in stages)
        {
            stage.Compositor?.Dispose();
            stage.Compositor = null;
            stage.Prefix = default;
            Array.Clear(stage.Contents, 0, stage.Contents.Length);
        }
    }

    private sealed class Stage
    {
        internal readonly RenderLayerBinding Layer;
        internal readonly RenderLayerBinding[] Inputs;
        internal readonly RenderLayerContent[] Contents;
        internal readonly bool IncludeBase;
        internal IPrefixCompositor Compositor;
        internal RenderLayerContent Prefix;
        internal bool Dirty;
        internal bool InputDirty = true;

        internal Stage(RenderLayerBinding layer, RenderLayerBinding[] inputs, bool includeBase)
        {
            Layer = layer;
            Inputs = inputs;
            IncludeBase = includeBase;
            Contents = new RenderLayerContent[inputs.Length + (includeBase ? 1 : 0)];
        }
    }
}
