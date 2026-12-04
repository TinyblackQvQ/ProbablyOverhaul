using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

// A drawing in parent-first order. Only the window builder binds inputs and executes actions.
internal sealed class ShopPanelArtwork
{
    internal sealed class Layer
    {
        internal string Name { get; set; }
        internal string Text { get; set; }
        internal System.Func<string> LocalizedText;
        internal int Parent { get; set; }
        internal TradeTabletArtwork.Bounds Bounds;
        internal TradeTabletArtwork.Plate? Image;
        internal TradeTabletArtwork.Caption? Caption;
        internal bool Visible { get; set; }
        internal bool Clip { get; set; }
        internal System.Action<RectTransform> BuildLayout;
        internal Vector3 Scale;
        internal Quaternion Rotation;
    }
    internal float ScrollSensitivity { get; set; }
    internal ScrollRect.MovementType ScrollMovement;
    internal bool ScrollInertia { get; set; }
    internal float ScrollDeceleration { get; set; }
    internal Scrollbar.Direction BarDirection;
    internal readonly List<Layer> Layers = new();
    internal readonly Dictionary<string,int> Slots = new();
    internal RectTransform[] Build(RectTransform parent)
    {
        var result = new RectTransform[Layers.Count];
        for (int i = 0; i < result.Length; i++)
        {
            var layer = Layers[i];
            var container = i == 0 ? parent : result[layer.Parent];
            RectTransform rect;
            if (layer.Caption is { } text)
            {
                var label = text.Build(container,layer.Name);
                label.text = layer.LocalizedText?.Invoke() ?? layer.Text;
                rect = label.rectTransform;
            }
            else if (layer.Image is { } plate) rect = plate.Build(container,layer.Name).rectTransform;
            else rect = layer.Bounds.Create(container,layer.Name);
            rect.localScale = layer.Scale;
            rect.localRotation = layer.Rotation;
            layer.BuildLayout?.Invoke(rect);
            if (layer.Clip) rect.gameObject.AddComponent<RectMask2D>();
            rect.gameObject.SetActive(i == 0 || layer.Visible);
            result[i] = rect;
        }
        return result;
    }
    internal ScrollRect BindScroll(RectTransform[] parts, RectTransform content)
    {
        RectTransform Part(string id) => Slot(parts,id);
        var scroll = Part("scroll").gameObject.AddComponent<ScrollRect>();
        scroll.content = content; scroll.viewport = Part("viewport"); scroll.horizontal = false;
        scroll.scrollSensitivity = ScrollSensitivity; scroll.movementType = ScrollMovement;
        scroll.inertia = ScrollInertia; scroll.decelerationRate = ScrollDeceleration;
        if (Slots.ContainsKey("bar") && Slots.ContainsKey("handle"))
        {
            var bar = Part("bar").gameObject.AddComponent<Scrollbar>();
            bar.handleRect = Part("handle"); bar.targetGraphic = bar.handleRect.GetComponent<Image>();
            if (bar.targetGraphic != null) bar.targetGraphic.raycastTarget = true;
            Presentation.WindowUI.ReceivePointer(Part("bar"));
            bar.direction = BarDirection; scroll.verticalScrollbar = bar;
        }
        Presentation.WindowUI.ReceivePointer(scroll.viewport);
        return scroll;
    }
    internal RectTransform Slot(RectTransform[] layers, string id) => layers[Slots[id]];
}
