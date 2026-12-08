using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

// A drawing in parent-first order. Only the window builder binds inputs and executes actions.
public class ShopPanelArtwork
{
    public class Layer
    {
        public string Name { get; set; }
        public string Text { get; set; }
        public System.Func<string> LocalizedText;
        public int Parent { get; set; }
        public TradeTabletArtwork.Bounds Bounds;
        public TradeTabletArtwork.Plate? Image;
        public TradeTabletArtwork.Caption? Caption;
        public bool Visible { get; set; }
        public bool Clip { get; set; }
        public System.Action<RectTransform> BuildLayout;
        public Vector3 Scale;
        public Quaternion Rotation;
    }
    public float ScrollSensitivity { get; set; }
    public ScrollRect.MovementType ScrollMovement;
    public bool ScrollInertia { get; set; }
    public float ScrollDeceleration { get; set; }
    public Scrollbar.Direction BarDirection;
    public readonly List<Layer> Layers = new();
    public readonly Dictionary<string,int> Slots = new();
    public RectTransform[] Build(RectTransform parent)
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
