using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity.Visuals;

/// <summary>Get the application's queue from the mounted runtime. All its views share the PO clock.</summary>
public class ItemRenderQueue : IRuntimeUpdates, Components.IComponent
{
    private readonly int threadId = Environment.CurrentManagedThreadId;
    private readonly Queue<ItemRenderBinding> pending = new Queue<ItemRenderBinding>();
    private readonly RenderStatePhase frameStates = new RenderStatePhase();
    private readonly RenderStatePhase fixedStates = new RenderStatePhase();
    private bool flushing;
    public bool HasPendingChanges { get { RequireThread(); return pending.Count > 0; } }

    internal void RequireThread()
    {
        if (Environment.CurrentManagedThreadId != threadId)
            throw new InvalidOperationException("Rendering requires the thread that owns the render queue.");
    }

    public void OnUpdate(double elapsedSeconds)
    {
        RequireThread();
        frameStates.Tick(elapsedSeconds, static (state, elapsed) => state.Frame.OnUpdate(elapsed));
    }

    public void OnFixedUpdate(double elapsedSeconds)
    {
        RequireThread();
        fixedStates.Tick(elapsedSeconds, static (state, elapsed) => state.Fixed.OnFixedUpdate(elapsed));
    }

    void ILateUpdatable.OnLateUpdate(double elapsedSeconds)
    {
        if (pending.Count != 0) Flush();
    }

    internal void SetActive(RenderStateRegistration state, bool active)
    {
        state.Active = active;
        if (state.FrameNode != null) frameStates.SetActive(state.FrameNode, active);
        if (state.FixedNode != null) fixedStates.SetActive(state.FixedNode, active);
    }

    internal void Enqueue(ItemRenderBinding binding) => pending.Enqueue(binding);

    public void Flush()
    {
        RequireThread();
        if (flushing) return;
        flushing = true;
        try
        {
            int remaining = pending.Count;
            while (remaining-- > 0) pending.Dequeue().Present();
        }
        finally { flushing = false; }
    }
}

/// <summary>One binding per item. Attach all of that item's active views to it on the Unity thread.</summary>
public class ItemRenderBinding : IDisposable
{
    private readonly IGameItem item;
    private readonly ItemRenderQueue queue;
    private readonly RenderPrefix prefix;
    private readonly Queue<RenderLayerBinding> pending = new Queue<RenderLayerBinding>();
    private readonly List<ItemRenderView> views = new List<ItemRenderView>();
    private readonly List<RenderStateRegistration> states = new List<RenderStateRegistration>();
    private IRenderState[] layerStates;
    private int activeViews;
    private bool scheduled;
    private bool disposed;
    private bool flushing;

    public IReadOnlyList<RenderLayerBinding> Layers { get; }
    internal int FirstVisibleLayer => prefix?.FirstVisibleLayer ?? 0;
    internal bool IncludesBaseInPrefix => prefix != null && prefix.IncludesBase && FirstVisibleLayer > 0;

    public ItemRenderBinding(IGameItem item, ItemRenderQueue queue) : this(item, queue, null, null) { }

    public ItemRenderBinding(IGameItem item, ItemRenderQueue queue, int prefixWidth, int prefixHeight)
        : this(item, queue, () => new UnityPrefixCompositor(prefixWidth, prefixHeight), null) { }

    public ItemRenderBinding(IGameItem item, ItemRenderQueue queue, int prefixWidth, int prefixHeight,
        Func<RenderLayerContent> readBaseLayer)
        : this(item, queue, () => new UnityPrefixCompositor(prefixWidth, prefixHeight), readBaseLayer) { }

    public ItemRenderBinding(IGameItem item, ItemRenderQueue queue, Func<IPrefixCompositor> createCompositor)
        : this(item, queue, createCompositor, null) { }

    public ItemRenderBinding(IGameItem item, ItemRenderQueue queue, Func<IPrefixCompositor> createCompositor,
        Func<RenderLayerContent> readBaseLayer)
    {
        this.item = item ?? throw new ArgumentNullException(nameof(item));
        this.queue = queue ?? throw new ArgumentNullException(nameof(queue));
        RequireThread();
        var assets = item.Get<IRenderAssets>();
        var layers = new RenderLayerBinding[assets.Layers.Count];
        bool hasPrefix = false;
        for (int i = 0; i < layers.Length; i++)
        {
            layers[i] = new RenderLayerBinding(this, assets.Layers[i], i);
            hasPrefix |= layers[i].PrefixEffect != null;
        }
        if (hasPrefix) prefix = new RenderPrefix(layers, createCompositor,
            item.TryGet<IReplacesBaseSprite>(out _) ? null : readBaseLayer);
        Layers = Array.AsReadOnly(layers);
        try
        {
            for (int i = 0; i < layers.Length; i++)
            {
                var state = assets.Layers[i].SelectState?.Invoke(item);
                if (state == null) continue;
                (layerStates ??= new IRenderState[layers.Length])[i] = state;
                state.Changed += layers[i].RequestRedraw;
                if (FindState(state) == null) AddState(state);
            }
            item.Destroyed += OnItemDestroyed;
            RequestRedraw();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public RenderLayerBinding Layer(string id)
    {
        foreach (var layer in Layers)
            if (string.Equals(layer.Id, id, StringComparison.Ordinal)) return layer;
        throw new KeyNotFoundException("Unknown render layer: " + id);
    }

    public ItemRenderView Attach(RectTransform parent)
    {
        RequireThread();
        if (disposed) throw new ObjectDisposedException(nameof(ItemRenderBinding));
        if (parent == null) throw new ArgumentNullException(nameof(parent));
        var view = parent.gameObject.AddComponent<ItemRenderView>();
        views.Add(view);
        try { view.Bind(this); }
        catch { view.Dispose(); throw; }
        return view;
    }

    /// <summary>Opt-in Update/FixedUpdate run once per state while this item has an active view.</summary>
    public IDisposable RegisterState(IRenderState state)
    {
        RequireThread();
        if (disposed) throw new ObjectDisposedException(nameof(ItemRenderBinding));
        if (state == null) throw new ArgumentNullException(nameof(state));
        if (FindState(state) != null) throw new InvalidOperationException("Render state is already registered for this item.");
        return AddState(state);
    }

    private RenderStateRegistration FindState(IRenderState state)
    {
        foreach (var existing in states)
            if (ReferenceEquals(existing.State, state)) return existing;
        return null;
    }

    private RenderStateRegistration AddState(IRenderState state)
    {
        var registration = new RenderStateRegistration(this, state);
        states.Add(registration);
        if (activeViews != 0) queue.SetActive(registration, true);
        return registration;
    }

    internal void UnregisterState(RenderStateRegistration registration)
    {
        RequireThread();
        if (registration.Active) queue.SetActive(registration, false);
        states.Remove(registration);
    }

    internal void RequireThread() => queue.RequireThread();

    public void RequestRedraw()
    {
        RequireThread();
        prefix?.InvalidateBase();
        for (int i = 0; i < Layers.Count; i++) Layers[i].RequestRedraw();
    }

    public void RequestBaseRedraw()
    {
        RequireThread();
        if (disposed || prefix == null) return;
        prefix.InvalidateBase();
        Schedule();
    }

    public void Flush()
    {
        RequireThread();
        if (flushing) return;
        flushing = true;
        try
        {
            int remaining = pending.Count;
            while (!disposed && remaining-- > 0)
            {
                var layer = pending.Dequeue();
                layer.Pending = false;
                if (layer.PrefixEffect == null) layer.Apply(layer.Content.Resolve(item, StateFor(layer)));
                if (!disposed) prefix?.Invalidate(layer);
            }
            if (!disposed) prefix?.Resolve(this);
        }
        finally { flushing = false; }
    }

    private IRenderState StateFor(RenderLayerBinding layer) => layerStates?[layer.Index];

    internal RenderLayerContent ResolvePrefix(RenderLayerBinding layer, RenderLayerContent input)
    {
        var result = layer.PrefixEffect.Resolve(item, StateFor(layer), input);
        return result.Bounds.HasValue ? result : new RenderLayerContent(result.Texture,
            input.Bounds ?? RenderLayerContent.ItemBounds, result.Material, result.Uv).WithTint(result.Tint);
    }

    internal void Enqueue(RenderLayerBinding layer)
    {
        RequireThread();
        if (disposed || layer.Pending) return;
        layer.Pending = true;
        pending.Enqueue(layer);
        Schedule();
    }

    internal void Detach(ItemRenderView view)
    {
        views.Remove(view);
    }

    internal void ActivateView()
    {
        if (++activeViews == 1)
        {
            foreach (var state in states) queue.SetActive(state, true);
            RequestRedraw();
        }
        Schedule();
    }

    internal void DeactivateView()
    {
        if (activeViews == 0) throw new InvalidOperationException("No active render view to deactivate.");
        if (--activeViews == 0)
            foreach (var state in states) queue.SetActive(state, false);
    }

    private void Schedule()
    {
        if (scheduled || disposed || activeViews == 0 || (pending.Count == 0 && prefix?.HasDirty != true)) return;
        scheduled = true;
        queue.Enqueue(this);
    }

    internal void Present()
    {
        scheduled = false;
        if (disposed || activeViews == 0) return;
        try { Flush(); }
        finally { Schedule(); }
    }

    private void OnItemDestroyed(IGameItem _) => Dispose();

    public void Dispose()
    {
        RequireThread();
        if (disposed) return;
        disposed = true;
        item.Destroyed -= OnItemDestroyed;
        while (views.Count > 0) views[views.Count - 1].Dispose();
        if (layerStates != null)
        {
            for (int i = 0; i < layerStates.Length; i++)
                if (layerStates[i] != null) layerStates[i].Changed -= Layers[i].RequestRedraw;
            layerStates = null;
        }
        while (states.Count > 0) states[states.Count - 1].Dispose();
        pending.Clear();
        foreach (var layer in Layers) layer.Release();
        prefix?.Dispose();
    }
}

public class RenderLayerBinding
{
    private readonly ItemRenderBinding owner;
    private readonly RenderLayer definition;
    internal IRenderable Content => definition.Content;
    internal int Index { get; }
    internal IWithPrevTexture PrefixEffect { get; }
    internal int PrefixIndex { get; set; } = -1;
    internal int NextPrefixIndex { get; set; } = -1;
    internal bool Pending { get; set; }
    public string Id => definition.Id;
    public RenderLayerContent Current { get; private set; }
    public bool HasResult { get; private set; }
    public event Action<RenderLayerContent> Changed;

    internal RenderLayerBinding(ItemRenderBinding owner, RenderLayer definition, int index)
    {
        this.owner = owner;
        this.definition = definition;
        Index = index;
        PrefixEffect = definition.Content as IWithPrevTexture;
    }

    public void RequestRedraw() => owner.Enqueue(this);

    internal void Apply(RenderLayerContent next)
    {
        if (HasResult && Current.Matches(next)) return;
        Current = next;
        HasResult = true;
        Changed?.Invoke(next);
    }

    internal void Release() => Changed = null;
}

public class ItemRenderView : MonoBehaviour, IDisposable
{
    private readonly List<ViewLayer> layers = new List<ViewLayer>();
    private ItemRenderBinding binding;
    private bool observing;

    internal void Bind(ItemRenderBinding value)
    {
        binding = value;
        for (int i = value.FirstVisibleLayer; i < value.Layers.Count; i++)
        {
            var layer = value.Layers[i];
            var node = new GameObject(layer.Id, typeof(RectTransform), typeof(RawImage));
            var image = node.GetComponent<RawImage>();
            image.raycastTarget = false;
            image.enabled = false;
            var viewLayer = new ViewLayer(layer, image, (RectTransform)transform);
            layers.Add(viewLayer);
            var rect = image.rectTransform;
            rect.SetParent(transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        if (isActiveAndEnabled) Observe();
    }

    public void Dispose()
    {
        if (binding == null) return;
        binding.RequireThread();
        Release();
        Destroy(this);
    }

    private void OnEnable() => Observe();
    private void OnDisable() => StopObserving();
    private void OnDestroy() => Release();

    private void OnRectTransformDimensionsChange()
    {
        if (!observing) return;
        foreach (var layer in layers) layer.OnParentResized();
    }

    private void Observe()
    {
        if (binding == null || observing) return;
        observing = true;
        binding.ActivateView();
        foreach (var layer in layers) layer.Bind();
    }

    private void StopObserving()
    {
        if (!observing) return;
        observing = false;
        foreach (var layer in layers) layer.Unbind();
        binding.DeactivateView();
    }

    private void Release()
    {
        StopObserving();
        foreach (var layer in layers) layer.Dispose();
        layers.Clear();
        var previous = binding;
        binding = null;
        previous?.Detach(this);
    }

    private sealed class ViewLayer : IDisposable
    {
        private readonly RenderLayerBinding layer;
        private readonly RawImage image;
        private readonly RectTransform parent;
        private Rect? bounds;

        internal ViewLayer(RenderLayerBinding layer, RawImage image, RectTransform parent)
        {
            this.layer = layer;
            this.image = image;
            this.parent = parent;
        }

        internal void Bind()
        {
            layer.Changed += Apply;
            if (!layer.HasResult) return;
            if (Nullable.Equals(bounds, layer.Current.Bounds)) OnParentResized();
            Apply(layer.Current);
        }

        internal void Unbind() => layer.Changed -= Apply;

        private int quarterTurns;

        private void Apply(RenderLayerContent value)
        {
            if (image == null) return;
            image.texture = value.Texture;
            image.material = value.Material;
            var uv = value.Uv;
            image.uvRect = value.FlipX ? new Rect(uv.xMax, uv.y, -uv.width, uv.height) : uv;
            image.color = value.Tint;
            if (!Nullable.Equals(bounds, value.Bounds) || quarterTurns != value.QuarterTurns)
            {
                bounds = value.Bounds;
                quarterTurns = value.QuarterTurns;
                ApplyBounds();
            }
            image.enabled = value.Texture != null || value.Material != null;
        }

        internal void OnParentResized()
        {
            if ((bounds.HasValue || quarterTurns != 0) && image != null) ApplyBounds();
        }

        private void ApplyBounds()
        {
            var rect = image.rectTransform;
            var draw = bounds ?? RenderLayerContent.ItemBounds;
            var size = parent.rect.size;
            if (quarterTurns == 0)
            {
                rect.localRotation = Quaternion.identity;
                rect.offsetMin = Vector2.Scale(draw.min, size);
                rect.offsetMax = Vector2.Scale(draw.max - Vector2.one, size);
                return;
            }
            rect.pivot = new Vector2(0.5f, 0.5f);
            var min = Vector2.Scale(draw.min, size);
            var max = Vector2.Scale(draw.max, size);
            var center = (min + max) * 0.5f;
            float vw = max.x - min.x, vh = max.y - min.y;
            float uw = (quarterTurns & 1) == 1 ? vh : vw;
            float uh = (quarterTurns & 1) == 1 ? vw : vh;
            var half = new Vector2(uw * 0.5f, uh * 0.5f);
            rect.offsetMin = center - half;
            rect.offsetMax = center + half - size;
            rect.localRotation = Quaternion.Euler(0f, 0f, quarterTurns * 90f);
        }

        public void Dispose()
        {
            if (image == null) return;
            image.enabled = false;
            Destroy(image.gameObject);
        }
    }
}
