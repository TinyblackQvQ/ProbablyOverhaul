using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity.Visuals;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public class ShopItemLayers : IDisposable
{
    private sealed class Shared
    {
        internal ItemRenderBinding Binding;
        internal int Users { get; set; }
    }

    private sealed class Entry
    {
        internal IGameItem Item;
        internal ItemRenderView View;
        internal PreserveAspectHost AspectHost;
        internal IRenderState SpriteState;
        internal Action Refresh;
    }

    private sealed class PreserveAspectHost : MonoBehaviour
    {
        internal Image Icon;
        internal RectTransform Host;

        private void OnRectTransformDimensionsChange() => Sync();

        internal void Sync()
        {
            if (Host == null || Icon == null) return;
            Vector2 min, max;
            if (!Icon.preserveAspect || Icon.sprite == null)
            {
                min = Vector2.zero;
                max = Vector2.one;
            }
            else
            {
                var rect = Icon.rectTransform.rect;
                var spriteSize = Icon.sprite.rect.size;
                if (rect.width <= 0f || rect.height <= 0f || spriteSize.x <= 0f || spriteSize.y <= 0f)
                {
                    min = Vector2.zero;
                    max = Vector2.one;
                }
                else
                {
                    float rectRatio = rect.width / rect.height;
                    float spriteRatio = spriteSize.x / spriteSize.y;
                    if (spriteRatio > rectRatio)
                    {
                        float pad = (1f - rectRatio / spriteRatio) * 0.5f;
                        min = new Vector2(0f, pad);
                        max = new Vector2(1f, 1f - pad);
                    }
                    else
                    {
                        float pad = (1f - spriteRatio / rectRatio) * 0.5f;
                        min = new Vector2(pad, 0f);
                        max = new Vector2(1f - pad, 1f);
                    }
                }
            }
            if (Host.anchorMin != min) Host.anchorMin = min;
            if (Host.anchorMax != max) Host.anchorMax = max;
            if (Host.offsetMin != Vector2.zero) Host.offsetMin = Vector2.zero;
            if (Host.offsetMax != Vector2.zero) Host.offsetMax = Vector2.zero;
        }
    }

    private readonly ShopViewResources resources;
    private readonly ItemRenderQueue queue;
    private readonly Func<Action, Action> coalesce;
    private readonly Dictionary<IGameItem, Shared> items = new(ItemReferenceComparer.Instance);
    private readonly Dictionary<Image, Entry> views = new();

    public ShopItemLayers(ItemRenderQueue queue, ShopViewResources resources)
        : this(queue, resources, null) { }

    public ShopItemLayers(ItemRenderQueue queue, ShopViewResources resources, Func<Action, Action> coalesce)
    {
        this.resources = resources;
        this.queue = queue;
        this.coalesce = coalesce;
    }

    public void Show(Image icon, IGameItem item)
    {
        if (views.TryGetValue(icon, out var old))
        {
            if (ReferenceEquals(old.Item, item))
            {
                old.AspectHost?.Sync();
                return;
            }
            icon.enabled = true;
            if (old.SpriteState != null) old.SpriteState.Changed -= old.Refresh;
            if (!ReferenceEquals(old.View, null))
            {
                old.View.Dispose();
                var previous = items[old.Item];
                if (--previous.Users == 0) { previous.Binding.Dispose(); items.Remove(old.Item); }
            }
            if (old.AspectHost != null)
            {
                if (old.AspectHost.Host != null) UnityEngine.Object.Destroy(old.AspectHost.Host.gameObject);
                UnityEngine.Object.Destroy(old.AspectHost);
            }
            views.Remove(icon);
        }
        if (item == null) return;
        ItemRenderView view = null;
        Shared sharedBinding = null;
        PreserveAspectHost aspectHost = null;
        if (item.TryGet<IRenderAssets>(out _))
        {
            if (!items.TryGetValue(item, out sharedBinding))
            {
                var size = icon.sprite != null ? icon.sprite.rect.size : icon.rectTransform.rect.size;
                if (size.x < 1f || size.y < 1f)
                    size = new Vector2(item.Shape.Grid.Width, item.Shape.Grid.Height) * resources.CellSize;
                sharedBinding = new Shared
                {
                    Binding = new ItemRenderBinding(item, queue, Mathf.Max(1, Mathf.RoundToInt(size.x)),
                        Mathf.Max(1, Mathf.RoundToInt(size.y)), () => resources.SpriteContent(item))
                };
                items.Add(item, sharedBinding);
            }

            var hostGo = new GameObject("Item layers", typeof(RectTransform));
            var hostRect = (RectTransform)hostGo.transform;
            hostRect.SetParent(icon.rectTransform, false);
            aspectHost = icon.gameObject.AddComponent<PreserveAspectHost>();
            aspectHost.Icon = icon;
            aspectHost.Host = hostRect;
            aspectHost.Sync();

            view = sharedBinding.Binding.Attach(hostRect);
            sharedBinding.Users++;
            if (item.TryGet<IReplacesBaseSprite>(out _) || sharedBinding.Binding.IncludesBaseInPrefix)
                icon.enabled = false;
        }
        item.TryGet<IItemSpriteVariant>(out var variant);
        var state = variant as IRenderState;
        if (ReferenceEquals(view, null) && state == null) return;
        Action refresh = null;
        if (state != null)
        {
            Action apply = () =>
            {
                queue.RequireThread();
                if (icon == null || !views.TryGetValue(icon, out var current) || !ReferenceEquals(current.Item, item)) return;
                var next = resources.Art(variant.Art) ?? resources.UnknownItem;
                if (ReferenceEquals(icon.sprite, next)) return;
                icon.sprite = next;
                aspectHost?.Sync();
                sharedBinding?.Binding.RequestBaseRedraw();
            };
            refresh = coalesce != null ? coalesce(apply) : apply;
            state.Changed += refresh;
        }
        views.Add(icon, new Entry
        {
            Item = item,
            View = view,
            AspectHost = aspectHost,
            SpriteState = state,
            Refresh = refresh
        });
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
