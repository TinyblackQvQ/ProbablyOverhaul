using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using UnityEngine;

namespace ProbablyOverhaul.Unity.Visuals;

public interface ISpriteLayerSource
{
    void Prepare(Resources.ResourceId id);
    RenderLayerContent GetLayer(Resources.ResourceId id);
}

public interface IRenderable
{
    /// <summary>Resolves the layer from its current state, which is null for an unbound layer.</summary>
    RenderLayerContent Resolve(IGameItem item, IRenderState state);
}

public static class RenderableExtensions
{
    /// <summary>Requests a new result for one binding of this renderable.</summary>
    public static void RequestRedraw(this IRenderable renderable, RenderLayerBinding target)
    {
        if (target == null) throw new ArgumentNullException(nameof(target));
        if (!ReferenceEquals(renderable, target.Content))
            throw new ArgumentException("The renderable is not installed in this layer binding.", nameof(renderable));
        target.RequestRedraw();
    }
}

/// <summary>Consumes the composite of all preceding layers and replaces that prefix with its result.</summary>
public interface IWithPrevTexture : IRenderable
{
    /// <summary>The prefix carries the texture, its valid UV region and its item-local bounds.</summary>
    RenderLayerContent Resolve(IGameItem item, IRenderState state, RenderLayerContent prefix);
}

/// <summary>A source of visual changes. Attached states notify on the render queue's thread.</summary>
public interface IRenderState
{
    event Action Changed;
}

public interface IRenderAssets : ISharableComponent
{
    IReadOnlyList<RenderLayer> Layers { get; }
}

/// <summary>Marker indicating that this item's layers render the item's base body sprite directly.</summary>
public interface IReplacesBaseSprite : IItemComponent { }

public readonly struct RenderLayerContent
{
    internal static readonly Rect ItemBounds = new Rect(0, 0, 1, 1);
    private readonly Color32? tint;
    public Color32 Tint => tint ?? new Color32(255, 255, 255, 255);
    public Texture Texture { get; }
    public Material Material { get; }
    public Rect Uv { get; }
    /// <summary>
    /// Draw rectangle relative to the item. (0, 0) is its bottom-left and (1, 1) is its top-right.
    /// Null uses the item rectangle for an ordinary layer or inherits the input bounds for a prefix effect.
    /// </summary>
    public Rect? Bounds { get; }
    /// <summary>Counter-clockwise quarter turns (0..3) applied when drawing this layer into <see cref="Bounds"/>.</summary>
    public int QuarterTurns { get; }
    /// <summary>Horizontally mirrors source UVs prior to applying <see cref="QuarterTurns"/>.</summary>
    public bool FlipX { get; }

    public RenderLayerContent(Texture texture, Material material = null, Rect? uv = null) : this(texture, material, uv, null, null, 0, false) { }
    private RenderLayerContent(Texture texture, Material material, Rect? uv, Color32? tint, Rect? bounds, int quarterTurns, bool flipX)
    {
        this.tint = tint;
        Texture = texture;
        Material = material;
        Uv = uv ?? ItemBounds;
        Bounds = bounds;
        QuarterTurns = (quarterTurns % 4 + 4) % 4;
        FlipX = flipX;
    }

    public RenderLayerContent(Texture texture, Rect bounds, Material material = null, Rect? uv = null)
        : this(texture, material, uv)
    {
        if (!float.IsFinite(bounds.xMin) || !float.IsFinite(bounds.yMin)
            || !float.IsFinite(bounds.xMax) || !float.IsFinite(bounds.yMax)
            || bounds.xMax <= bounds.xMin || bounds.yMax <= bounds.yMin)
            throw new ArgumentOutOfRangeException(nameof(bounds), "Draw bounds must be finite and have positive area.");
        Bounds = bounds;
    }

    /// <summary>Maps an item-local rectangle into this texture's UVs. An expanded rectangle may sample outside Uv.</summary>
    public Rect GetUvForBounds(Rect bounds)
    {
        var source = Bounds ?? ItemBounds;
        var offset = bounds.position - source.position;
        return new Rect(Uv.x + offset.x / source.width * Uv.width, Uv.y + offset.y / source.height * Uv.height,
            bounds.width / source.width * Uv.width, bounds.height / source.height * Uv.height);
    }

    private RenderLayerContent(RenderLayerContent source, Color32 tint)
        : this(source.Texture, source.Material, source.Uv, tint, source.Bounds, source.QuarterTurns, source.FlipX) { }
    public RenderLayerContent WithTint(Color32 color) => new(this, color);
    public RenderLayerContent WithTransform(int quarterTurns, bool flipX) =>
        new(Texture, Material, Uv, tint, Bounds, quarterTurns, flipX);

    internal bool Matches(RenderLayerContent other) => ReferenceEquals(Texture, other.Texture)
        && ReferenceEquals(Material, other.Material) && tint.Equals(other.tint) && Uv.Equals(other.Uv)
        && Nullable.Equals(Bounds, other.Bounds) && QuarterTurns == other.QuarterTurns && FlipX == other.FlipX;
}

public class RenderLayer
{
    public string Id { get; }
    public IRenderable Content { get; }
    public Func<IGameItem, IRenderState> SelectState { get; }

    public RenderLayer(string id, IRenderable content) : this(id, content, null) { }

    public RenderLayer(string id, IRenderable content, Func<IGameItem, IRenderState> selectState)
    {
        if (string.IsNullOrEmpty(id)) throw new ArgumentException("A layer ID is required.", nameof(id));
        Id = id;
        Content = content ?? throw new ArgumentNullException(nameof(content));
        SelectState = selectState;
    }
}

/// <summary>Edits a definition during content setup. Build publishes a separate read-only snapshot.</summary>
public class ItemVisualBuilder
{
    private readonly List<LayerEdit> layers = new List<LayerEdit>();

    public IReadOnlyList<LayerEdit> Layers => layers;

    public static ItemVisualBuilder From(IRenderAssets existing)
    {
        var builder = new ItemVisualBuilder();
        if (existing?.Layers != null)
            foreach (var layer in existing.Layers)
                builder.layers.Add(new LayerEdit(layer));
        return builder;
    }

    public LayerEdit Layer(string id) => layers[FindLayer(id)];

    public void AddLayer(string id, IRenderable content) => InsertLayer(layers.Count, id, content);

    public void InsertLayer(int index, string id, IRenderable content)
    {
        foreach (var layer in layers)
            if (string.Equals(layer.Id, id, StringComparison.Ordinal))
                throw new ArgumentException("Layer ID already exists: " + id, nameof(id));
        layers.Insert(index, new LayerEdit(new RenderLayer(id, content)));
    }

    public void MoveLayer(string id, int index)
    {
        if ((uint)index >= (uint)layers.Count) throw new ArgumentOutOfRangeException(nameof(index));
        int from = FindLayer(id);
        var layer = layers[from];
        layers.RemoveAt(from);
        layers.Insert(index, layer);
    }

    public IRenderAssets Build()
    {
        var snapshot = new RenderLayer[layers.Count];
        for (int i = 0; i < snapshot.Length; i++)
            snapshot[i] = new RenderLayer(layers[i].Id, layers[i].Content, layers[i].SelectState);
        return new RenderAssets(snapshot);
    }

    private int FindLayer(string id)
    {
        for (int i = 0; i < layers.Count; i++)
            if (string.Equals(layers[i].Id, id, StringComparison.Ordinal)) return i;
        throw new KeyNotFoundException("Unknown render layer: " + id);
    }

    public class LayerEdit
    {
        public string Id { get; }
        public IRenderable Content { get; private set; }
        public Func<IGameItem, IRenderState> SelectState { get; private set; }

        internal LayerEdit(RenderLayer layer) { Id = layer.Id; Content = layer.Content; SelectState = layer.SelectState; }

        public void SetContent(IRenderable renderable) =>
            Content = renderable ?? throw new ArgumentNullException(nameof(renderable));

        /// <summary>Selects the state once per item binding. Null clears the association.</summary>
        public void BindState(Func<IGameItem, IRenderState> selectState) => SelectState = selectState;
    }

    public class RenderAssets : IRenderAssets
    {
        public IReadOnlyList<RenderLayer> Layers { get; }
        public RenderAssets(params RenderLayer[] layers) => Layers = Array.AsReadOnly(layers == null ? Array.Empty<RenderLayer>() : (RenderLayer[])layers.Clone());
    }
}
