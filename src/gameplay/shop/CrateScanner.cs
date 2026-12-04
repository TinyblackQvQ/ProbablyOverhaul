using System;
using System.Collections.Generic;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using UnityEngine;

namespace ProbablyOverhaul.Shop;

internal sealed class CrateScanner : IItemInspectionTool, IItemTargetTool, ITargetToolWindow
{
    private readonly IItemFactory factory;
    private const int Columns = 24, Rows = 12;
    private readonly struct Silhouette
    {
        internal readonly ShopSpriteReference Art;
        internal int X { get; }
        internal int Y { get; }
        internal int Width { get; }
        internal int Height { get; }
        internal Silhouette(ShopSpriteReference art, int x, int y, int width, int height)
        { Art = art; X = x; Y = y; Width = width; Height = height; }
    }
    private IReadOnlyList<Silhouette> images;
    internal CrateScanner(IItemFactory factory) => this.factory = factory;
    public bool CanInspect(IGameItem target) => target?.Lifecycle == ItemLifecycle.Alive &&
        target.Storage is ILockableStorage { IsLocked: true } && target.TryGet<ICrateManifest>(out _);
    public bool CanUseOn(IGameItem target) => CanInspect(target);
    public bool TryUseOn(IGameItem target) => TryInspect(target);
    public bool TryInspect(IGameItem target)
    {
        if (!CanInspect(target)) return false;
        var contents = target.Get<ICrateManifest>().Scan();
        var layout = new ShopGrid(Columns, Rows);
        var result = new List<Silhouette>(contents.Count);
        try
        {
            foreach (var type in contents)
            {
                var sample = factory.Create(type);
                try
                {
                    if (!layout.PlaceInFirstSpace(sample)) continue;
                    var shape = sample.Shape;
                    var index = layout.Position(sample).OriginIndex;
                    var art = sample.TryGet<IItemSpriteVariant>(out var variant) ? variant.Art :
                        sample.TryGet<ShopSpriteReference>(out var sprite) ? sprite : null;
                    result.Add(new Silhouette(art, index % Columns, index / Columns,
                        shape.Grid.GetWidth(shape.Rotation), shape.Grid.GetHeight(shape.Rotation)));
                }
                finally { if (!layout.Owns(sample)) sample.Destroy(); }
            }
            images = result;
        }
        finally { layout.DestroyContents(); }
        return true;
    }
    public bool HasResult(IGameItem tool) => images != null;
    public ItemWindowContent Build(IGameItem item) => images == null ? null : new ItemHostedWindow(new ScanWindow(images, item.DisplayName));

    private sealed class ScanWindow : IWindow, IPositionedWindow, IWindowFocus
    {
        private readonly IReadOnlyList<Silhouette> images;
        private readonly string title;
        private Unity.UnityShopScene scene;
        public RectTransform Surface { get; private set; }
        internal ScanWindow(IReadOnlyList<Silhouette> images, string title) { this.images = images; this.title = title; }
        public void Mount(WindowHost host)
        {
            scene = (Unity.UnityShopScene)host.Scene;
            var art = scene.ViewResources;
            int cell = art.CellSize;
            var body = WindowUI.Box(scene.WindowRoot, title, 0, 0, Columns * cell, Rows * cell);
            var text = scene.Session.Texts.ForSource("ps").Bind(StockItem.Item("xray_scanner"),"silhouette","Scanned Item");
            foreach (var image in images)
            {
                var sprite = image.Art == null ? art.UnknownItem : art.Art(image.Art) ?? art.UnknownItem;
                var slot = WindowUI.Box(body, "Silhouette", image.X * cell, image.Y * cell, image.Width * cell, image.Height * cell);
                var icon = WindowUI.Image(slot, sprite, Color.black);
                icon.raycastTarget = true;
                icon.preserveAspect = true;
                var hint = slot.gameObject.AddComponent<Unity.ShopControlHover>();
                hint.Enter = () => scene.SetControlHint(text.Value);
                hint.Exit = () => scene.SetControlHint(null);
            }
            Surface = new Unity.ShopFloatingWindow(scene.WindowRoot, body, art, title, () => host.Close(this)).Root;
            Unity.WindowInput.Bind(Surface, this);
            Surface.gameObject.SetActive(true);
        }
        public void BringToFront() => Surface.SetAsLastSibling();
        public void Unmount() { scene?.SetControlHint(null); if (Surface) UnityEngine.Object.Destroy(Surface.gameObject); }
    }
}
