using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity.Visuals;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class ShopItemLayers : IDisposable
{
    private sealed class Shared
    {
        internal ItemRenderBinding Binding;
        internal int Users;
    }
    private readonly ShopViewResources resources;
    private readonly ItemRenderQueue queue;
    private readonly Dictionary<IGameItem, Shared> items = new(ItemReferenceComparer.Instance);
    private readonly Dictionary<Image, (IGameItem Item, ItemRenderView View, IRenderState SpriteState, Action Refresh)> views = new();
    internal ShopItemLayers(GameObject scene, ShopViewResources resources)
    {
        this.resources = resources;
        queue = scene.AddComponent<UnityItemRenderer>().Queue;
    }

    internal void Show(Image icon, IGameItem item)
    {
        if (views.TryGetValue(icon, out var old))
        {
            if (ReferenceEquals(old.Item, item)) return;
            icon.enabled = true;
            if (old.SpriteState != null) old.SpriteState.Changed -= old.Refresh;
            if (!ReferenceEquals(old.View, null))
            {
                old.View.Dispose();
                var previous = items[old.Item];
                if (--previous.Users == 0) { previous.Binding.Dispose(); items.Remove(old.Item); }
            }
            views.Remove(icon);
        }
        if (item == null) return;
        ItemRenderView view = null;
        if (item.TryGet<IRenderAssets>(out _))
        {
            if (!items.TryGetValue(item, out var shared))
            {
                var size = icon.sprite != null ? icon.sprite.rect.size : icon.rectTransform.rect.size;
                shared = new Shared { Binding = new ItemRenderBinding(item, queue, Mathf.Max(1, Mathf.RoundToInt(size.x)), Mathf.Max(1, Mathf.RoundToInt(size.y))) };
                items.Add(item, shared);
            }
            view = shared.Binding.Attach(icon.rectTransform);
            shared.Users++;
            if (item.TryGet<IReplacesBaseSprite>(out _)) icon.enabled = false;
        }
        item.TryGet<IItemSpriteVariant>(out var variant);
        var state = variant as IRenderState;
        if (ReferenceEquals(view, null) && state == null) return;
        Action refresh = null;
        if (state != null)
        {
            refresh = () =>
            {
                queue.RequireThread();
                icon.sprite = resources.Art(variant.Art) ?? resources.UnknownItem;
            };
            state.Changed += refresh;
        }
        views.Add(icon, (item, view, state, refresh));
    }

    public void Dispose()
    {
        foreach (var entry in views.Values)
            if (entry.SpriteState != null) entry.SpriteState.Changed -= entry.Refresh;
        foreach (var pair in items.Values) pair.Binding.Dispose();
        items.Clear();
        views.Clear();
    }
}
