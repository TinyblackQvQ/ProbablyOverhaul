using System;
using System.Collections.Generic;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public partial class UnityShopScene
{
    private static readonly Resources.ResourceId ControlClick = new("ps","sound","interface_click");
    private void PlayControlClick() => Audio.Channel<Audio.EffectsChannel>().Play(ControlClick);
    private readonly Dictionary<IGameItem, InventoryWindow> openInventories = new(ItemReferenceComparer.Instance);
    private readonly List<IGameItem> closedInventories = new();

    private sealed class FramelessPanelWindow : Scenes.IWindow, Scenes.IWindowFocus, Presentation.IPositionedWindow
    {
        private readonly RectTransform layer;
        private Scenes.WindowHost host;
        private readonly Action closeOwner;
        public RectTransform Surface { get; }
        public RectTransform Root => Surface;

        internal FramelessPanelWindow(RectTransform layer, RectTransform body, Action close)
        {
            this.layer = layer;
            closeOwner = close;
            Surface = new GameObject("Custom item panel", typeof(RectTransform)).GetComponent<RectTransform>();
            Surface.SetParent(layer, false);
            Surface.anchorMin = Surface.anchorMax = new Vector2(0, 1);
            Surface.pivot = new Vector2(0, 1);
            Surface.sizeDelta = body.sizeDelta;
            WindowInput.BindSurface(Surface, this);
            Surface.gameObject.AddComponent<ShopPaperDrag>().Focus = () => host?.Focus(this);

            body.SetParent(Surface, false);
            body.anchorMin = Vector2.zero;
            body.anchorMax = Vector2.one;
            body.offsetMin = body.offsetMax = Vector2.zero;

            var cancel = Surface.gameObject.AddComponent<MenuCancel>();
            cancel.Callback = () => closeOwner?.Invoke();
            Surface.gameObject.SetActive(false);
        }

        internal void FitContent(Vector2 size) => Surface.sizeDelta = size;

        public void Mount(Scenes.WindowHost windowHost)
        {
            host = windowHost;
            Surface.gameObject.SetActive(true);
        }

        public void BringToFront() => Surface.SetAsLastSibling();

        public void Unmount()
        {
            if (closeOwner != null) closeOwner();
            else Hide();
        }

        internal void Hide()
        {
            if (Surface != null) Surface.gameObject.SetActive(false);
        }
    }

    private readonly Dictionary<IGameItem, (Scenes.IWindow Window, RectTransform Surface, Action Hide, Action<Vector2> Fit, ShopWindowTarget Target, WindowLifetime Lifetime, bool ReadOnly)> customWindows = new(ItemReferenceComparer.Instance);

    private readonly Dictionary<IGameItem, (ShopWindowTarget Target, Scenes.IWindow Window, bool ReadOnly)> componentWindows = new(ItemReferenceComparer.Instance);

    private event Action WindowLanguageChanged;
    private WindowLifetime ItemWindowLifetime(ShopWindowTarget target) =>
        new(visuals.ControlSkin, () => shop.CanOpenWindow(target), shop.Text, (mount, refresh) =>
        {
            WindowLanguageChanged += refresh;
            mount.OnClose(() => WindowLanguageChanged -= refresh);
        }, CoalesceUi);

    private void ReleaseComponentWindow(Scenes.IWindow window)
    {
        IGameItem owner = null;
        foreach (var entry in componentWindows)
            if (ReferenceEquals(entry.Value.Window, window)) { owner = entry.Key; break; }
        if (owner != null) componentWindows.Remove(owner);
    }

    private sealed class InventoryWindow
    {
        internal ShopWindowTarget Target;
        internal bool ReadOnly { get; set; }
        internal ShopArea Area => Target.Area;
        internal IGameItem Item => Target.Item;
        internal Func<bool> KeepOpen;
        internal IItemInventoryPanel Layout;
        internal IItemCommands CommandPresentation;
        internal IItemStorageAccess Storage;
        internal ShopFloatingWindow Frame;
        internal ShopInventoryControls Controls;
        internal WindowLifetime Lifetime;
        internal (RectTransform Parent, SlotGrid Grid)[] Regions;
        internal RectTransform Body;
        internal readonly List<Image> Icons = new();
        internal readonly HashSet<IGameItem> Selection = new(ItemReferenceComparer.Instance);
        internal readonly List<ShopInnerSlot> Cells = new();
        internal readonly Dictionary<int, ShopInnerSlot> CellsByIndex = new();
        internal readonly Dictionary<IGameItem, Image> ContentsIcons = new(ItemReferenceComparer.Instance);
        internal readonly List<Button> Commands = new();
        internal int Revision { get; set; }
        internal int CommandRevision { get; set; }
        internal bool HasLayout { get; set; }
        internal bool HasCommands { get; set; }
    }

    private static RectTransform RegionAt(Transform parent, string name, int x, int y, int width, int height)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    private static void FillRegion(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    public bool OpenItemWindow(ShopArea area, IGameItem item, WindowPlacement? placement = null) =>
        PresentItemWindow(new ShopWindowTarget(area, item), placement: placement);

    public bool IsItemWindowOpen(IGameItem item) =>
        item != null && (openInventories.ContainsKey(item) || customWindows.ContainsKey(item) || componentWindows.ContainsKey(item));

    public int OpenItemWindowSignature
    {
        get
        {
            unchecked
            {
                int hash = 17;
                foreach (var key in openInventories.Keys) hash = hash * 31 + key.GetHashCode();
                foreach (var key in customWindows.Keys) hash = hash * 31 + key.GetHashCode();
                foreach (var key in componentWindows.Keys) hash = hash * 31 + key.GetHashCode();
                return hash;
            }
        }
    }

    private bool ToggleItemWindow(ShopWindowTarget target, RectTransform anchor, Vector2? screenPoint)
    {
        var item = target.Item;
        if (openInventories.ContainsKey(item)) { CloseInventory(item); return true; }
        if (customWindows.ContainsKey(item)) { CloseCustomWindow(item); return true; }
        if (componentWindows.TryGetValue(item, out var existing)) { Windows.Close(existing.Window); return true; }
        if (ReferenceEquals(readingTarget?.Item,item)) { CloseDocument(); return true; }
        return PresentItemWindow(target, anchor, screenPoint: screenPoint);
    }

    private static bool OpensToolView(IGameItem item) =>
        item.TryGet<IItemWindow>(out var window) && (window is ITargetToolWindow report
            ? report.HasResult(item) : item.TryGet<Gameplay.IItemInspectionTool>(out _));

    public void PresentInspection(ShopWindowTarget target)
    {
        if (target?.Item == null) return;
        bool canRead = shop.CanOpenWindow(target, readOnly: true);
        var built = canRead ? ItemWindows.Build(target.Item) : null;
        var inspected = built is ItemHostedWindow builtHosted && builtHosted.Window is InspectionWindow builtInspection
            ? builtInspection.Target
            : target.Item;
        foreach (var pair in componentWindows)
        {
            if (pair.Value.Window is InspectionWindow open && ReferenceEquals(open.Target, inspected) &&
                shop.CanOpenWindow(pair.Value.Target, pair.Value.ReadOnly) &&
                IsInspectionTargetPresent(pair.Key, open.Target) &&
                Windows.Focus(pair.Value.Window))
            {
                open.Invalidate();
                return;
            }
        }
        if (componentWindows.TryGetValue(target.Item, out var existing))
            Windows.Close(existing.Window);
        if (customWindows.ContainsKey(target.Item)) CloseCustomWindow(target.Item);
        if (built != null && PresentItemWindow(target, null, null, null, built)) return;
        if (!canRead) return;
        var item = target.Item;
        ItemWindowContent view = item.TryGet<IInspectionView>(out var custom)
            ? custom.BuildInspection()
            : item.TryGet<IItemAppraisal>(out _) || item.TryGet<IAppraisalValue>(out _) || ItemInspection.HasLayers(item)
                ? new ItemHostedWindow(new InspectionWindow(item), readOnly: true)
                : null;
        if (view != null) PresentItemWindow(target, null, null, null, view);
    }

    private bool IsInspectionTargetPresent(IGameItem host, IGameItem inspected)
    {
        if (inspected == null || inspected.Lifecycle != ItemLifecycle.Alive) return false;
        if (ReferenceEquals(host, inspected)) return true;
        return shop.Player.HeldItems.Contains(inspected) || (shop.CanAccess(ShopArea.FrontCounter) && shop.IsCustomerStock(inspected));
    }

    public bool PresentItemWindow(ShopWindowTarget target, RectTransform anchor = null, WindowPlacement? placement = null,
        Vector2? screenPoint = null) =>
        PresentItemWindow(target, anchor, placement, screenPoint, prebuilt: null);

    private bool PresentItemWindow(ShopWindowTarget target, RectTransform anchor, WindowPlacement? placement,
        Vector2? screenPoint, ItemWindowContent prebuilt)
    {
        var item = target.Item;
        if (!shop.CanOpenWindow(target, readOnly: true)) return false;
        if (prebuilt is null or ItemPanelWindow && customWindows.TryGetValue(item, out var custom))
        {
            if (shop.CanOpenWindow(custom.Target, custom.ReadOnly)) { Windows.Focus(custom.Window); return true; }
            CloseCustomWindow(item);
        }
        if (prebuilt is null or ItemInventoryWindow && openInventories.TryGetValue(item, out var existing))
        {
            if (shop.CanOpenWindow(existing.Target, existing.ReadOnly)) { Windows.Focus(existing.Frame); return true; }
            CloseInventory(item);
        }
        if (prebuilt is null or ItemHostedWindow && componentWindows.TryGetValue(item, out var existingWindow))
        {
            if (shop.CanOpenWindow(existingWindow.Target, existingWindow.ReadOnly) && Windows.Focus(existingWindow.Window)) return true;
            Windows.Close(existingWindow.Window);
        }
        var content = prebuilt ?? ItemWindows.Build(item);
        if (content == null || !shop.CanOpenWindow(target, content.ReadOnly)) return false;
        if (!placement.HasValue && content.OpenBesideItem)
        {
            if (anchor == null && !target.Pocket.HasValue && GetView(target.Area).ItemImages.TryGetValue(target.Root, out var icon)) anchor = icon.rectTransform;
            placement = WindowPlacement.Beside(anchor);
        }
        switch (content)
        {
            case ItemServiceWindow service when Windows.IsRegistered(service.Id):
                Windows.Open(service.Id);
                return true;
            case ItemHostedWindow customView:
                Windows.Mount(customView.Window);
                if (Windows.IsMounted(customView.Window))
                {
                    componentWindows[item] = (target, customView.Window, customView.ReadOnly);
                    if (customView.Window is IPositionedWindow surface) placement?.Apply(surface.Surface, Windows);
                }
                return true;
            case ItemDocumentWindow document:
                CloseDocument();
                if (visuals.Documents == null || !visuals.Documents.TryGetValue(document.PageSet, out var layout)) return false;
                readingTarget = target;
                paperWindow = new ShopDocumentWindow(layout, document, item, WindowRoot, shop, Audio.Channel<Audio.EffectsChannel>(), () => { readingTarget = null; paperWindow = null; });
                Windows.Mount(paperWindow);
                placement?.Apply((RectTransform)layout.Panel.transform, Windows);
                return true;
            case ItemPageWindow pages:
                OpenPages(item, pages.PageCount, pages.Draw, target, pages.CustomFrame);
                if (ActivePagePlacementSurface != null) placement?.Apply(ActivePagePlacementSurface, Windows);
                return true;
            case ItemInventoryWindow inventory:
                return OpenItemInventory(target, inventory, placement, screenPoint);
            case ItemPanelWindow panel:
                var body = new GameObject("Item panel", typeof(RectTransform)).GetComponent<RectTransform>();
                Scenes.IWindow customWindow = null;
                RectTransform panelSurface = null;
                Action<Vector2> fitCustom = null;
                var lifetime = ItemWindowLifetime(target);
                lifetime.CloseWindow = () => CloseCustomWindow(item);
                try
                {
                    if (panel.Content != null)
                    {
                        body.sizeDelta = Vector2.zero;
                        var mount = new UnityWindowMount(body, "Panel content", visuals.Font, lifetime, size =>
                        {
                            if (fitCustom == null) body.sizeDelta = size;
                            else fitCustom(size);
                        });
                        panel.Content(mount);
                    }
                    else body.sizeDelta = new Vector2(panel.Width, panel.Height);

                    if (panel.Frameless)
                    {
                        var frameless = new FramelessPanelWindow(windowLayer, body, () => CloseCustomWindow(item));
                        customWindow = frameless;
                        panelSurface = frameless.Surface;
                        fitCustom = frameless.FitContent;
                        if (panel.Content != null) frameless.FitContent(body.sizeDelta);
                        else panel.Mount(body);
                        customWindows.Add(item, (frameless, panelSurface, frameless.Hide, fitCustom, target, lifetime, panel.ReadOnly));
                        CancelSelection();
                        var size = panelSurface.sizeDelta;
                        panelSurface.anchoredPosition = new Vector2((root.rect.width - size.x) / 2, (size.y - root.rect.height) / 2);
                        Windows.Mount(frameless);
                    }
                    else
                    {
                        var frame = new ShopFloatingWindow(windowLayer, body, visuals, item.DisplayName, () => CloseCustomWindow(item));
                        customWindow = frame;
                        panelSurface = frame.Root;
                        fitCustom = size => frame.FitContent(body, size);
                        if (panel.Content != null) frame.FitContent(body, body.sizeDelta);
                        else panel.Mount(body);
                        customWindows.Add(item, (frame, panelSurface, frame.Hide, fitCustom, target, lifetime, panel.ReadOnly));
                        OpenWindow(frame);
                    }
                    placement?.Apply(panelSurface, Windows);
                }
                catch
                {
                    customWindows.Remove(item);
                    try { lifetime.Dispose(); }
                    finally { UnityEngine.Object.Destroy(panelSurface == null ? body.gameObject : panelSurface.gameObject); }
                    throw;
                }
                return true;
            default:
                return false;
        }
    }

    private void CloseCustomWindow(IGameItem item)
    {
        if (!customWindows.Remove(item, out var window)) return;
        RememberStorageTabs(item, window.Surface);
        try { window.Lifetime.Dispose(); }
        finally
        {
            window.Hide?.Invoke();
            if (window.Surface != null) UnityEngine.Object.Destroy(window.Surface.gameObject);
        }
    }

    /// <summary>Build controls in this opening's header. Each subscriber receives its own sized mount,
    /// the active control skin and input guard. Use OnClose to release external subscriptions.</summary>
    public event Action<IGameItem,WindowMount> InventoryWindowToolbar;
    private bool OpenItemInventory(ShopWindowTarget target, ItemInventoryWindow content, WindowPlacement? placement, Vector2? screenPoint)
    {
        var item = target.Item;
        var storage = item.Storage;
        if (storage == null) return false;
        var body = new GameObject("Item inventory", typeof(RectTransform)).GetComponent<RectTransform>();
        var view = new InventoryWindow { Target = target, ReadOnly = content.ReadOnly, Layout = content.Layout, KeepOpen = content.KeepOpen, Storage = storage, Body = body };
        try
        {
            BuildInventoryWindow(view, content);
            openInventories.Add(item, view);
            UpdateInventoryWindow(view);
            OpenWindow(view.Frame);
            var frame = view.Frame.Root;
            var positions = shop.Get<InventoryWindowPositions>();
            if (placement.HasValue) placement.Value.Apply(frame, Windows);
            else if (positions.TryGet(item, out var saved))
                frame.anchoredPosition = ShopFloatingWindow.ClampPosition(new Vector2(saved.x, saved.y), frame.sizeDelta, windowLayer.rect.size);
            else WindowPlacement.AtScreenPoint(screenPoint ?? (Vector2)Input.mousePosition, visuals.InventoryWindowOffset).Apply(frame);
            var moved = positions.Track(item, frame.anchoredPosition.x, frame.anchoredPosition.y);
            view.Frame.Moved = point => moved(point.x, point.y);
            if (item.TryGet<Gameplay.IItemInteractionSounds>(out var sounds) && sounds.Open is { } open)
                Audio.Channel<Audio.EffectsChannel>().Play(open);
            content.Opened?.Invoke();
            return true;
        }
        catch
        {
            if (openInventories.ContainsKey(item)) CloseInventory(item);
            else
            {
                try { view.Lifetime?.Dispose(); }
                finally { UnityEngine.Object.Destroy(view.Frame == null ? body.gameObject : view.Frame.Root.gameObject); }
            }
            throw;
        }
    }

    private void BuildInventoryWindow(InventoryWindow view, ItemInventoryWindow content)
    {
        var target = view.Target;
        var item = target.Item;
        var body = view.Body;
        string Caption(string key) => content.Localize != null ? content.Localize(key) : shop.Text("Mechanic", key);
        if (content.Body != null)
        {
            body.sizeDelta = Vector2.zero;
            view.Lifetime = ItemWindowLifetime(target);
            view.Regions = new (RectTransform, SlotGrid)[content.Layout.SectionCount];
            view.Controls = new ShopInventoryControls(item, content, visuals, Caption,
                (section, parent) => AddInventoryCells(view, section, parent, 0, 0),
                parent =>
                {
                    AddInventoryCommands(view, content.Commands, parent, Caption);
                    return ShopMachinePanelRow.ArrangeCommands(visuals, view.Commands);
                },
                SetControlHint);
            var mount = new UnityWindowMount(body, "Machine layout", visuals.Font, view.Lifetime, size =>
            {
                if (view.Frame == null) body.sizeDelta = size;
                else if (content.SectionFrames) { body.sizeDelta = size; view.Frame.FitPanelRow(size); }
                else view.Frame.FitContent(body, size, fitTitle: view.Cells.Count == 1 && view.Cells[0].Backdrop != null);
            });
            var build = content.Body(view.Controls) ?? throw new InvalidOperationException("A machine window returned no content.");
            build(mount);
        }
        else BuildPlainInventory(view, content, Caption);
        view.Frame = new ShopFloatingWindow(windowLayer, body, visuals, item.DisplayName, () => CloseInventory(item), panelRow: content.SectionFrames);
        if (!content.SectionFrames && view.Cells.Count == 1 && view.Cells[0].Backdrop != null)
            view.Frame.FitContent(body, body.sizeDelta);
        if (InventoryWindowToolbar != null)
        {
            view.Lifetime ??= ItemWindowLifetime(target);
            var toolbar = view.Frame.CreateToolbar();
            foreach (Action<IGameItem,WindowMount> build in InventoryWindowToolbar.GetInvocationList())
            {
                var mount = new UnityWindowMount(toolbar,"Toolbar controls",visuals.Font,view.Lifetime,_ => view.Frame.FitToolbar());
                build(item,mount);
            }
            view.Frame.FitToolbar();
        }
        var backgroundSlot = view.Frame.ContentSurface.gameObject.AddComponent<ShopInnerSlot>();
        backgroundSlot.Scene = this; backgroundSlot.Target = target; backgroundSlot.MainIndex = backgroundSlot.Index = -1;
    }

    private Sprite ResolveCellBackdrop(IItemInventoryPanel layout, int section, int slotIndex, bool available) =>
        layout is IStyledInventoryPanel styled && styled.CellBackdrop(section, slotIndex, available) is { } reference
            ? visuals.Art(reference) ?? visuals.FixtureCell
            : visuals.FixtureCell;

    private void AddInventoryCells(InventoryWindow view, int section, RectTransform parent, int left, int top)
    {
        var target = view.Target;
        var grid = view.Layout.Region(section);
        var size = visuals.CellSize;
        var backdrop = visuals.Art((view.Layout as ISocketInventoryPanel)?.SocketBackdrop(section));
        if (view.Regions != null) view.Regions[section] = (parent, grid);
        for (int y = 0; y < grid.Height; y++)
            for (int x = 0; x < grid.Width; x++)
            {
                int slotIndex = grid.Index(x, y);
                var rect = RegionAt(parent, "Slot", left + x * size, top + y * size, size, size);
                var background = rect.gameObject.AddComponent<Image>();
                var baseSprite = ResolveCellBackdrop(view.Layout, section, slotIndex, view.Storage.GetSlot(slotIndex) != null);
                background.sprite = baseSprite;
                var slot = rect.gameObject.AddComponent<ShopInnerSlot>();
                slot.BaseBackground = baseSprite;
                if (backdrop != null)
                {
                    background.color = Color.clear;
                    background.canvasRenderer.cullTransparentMesh = false;
                    var inset = WindowUI.Stretch(rect, "Socket");
                    inset.offsetMin = Vector2.one;
                    inset.offsetMax = -Vector2.one;
                    var fill = inset.gameObject.AddComponent<Image>();
                    fill.sprite = visuals.MachineSkin.Flat;
                    fill.color = visuals.MachineSkin.SocketColor;
                    fill.raycastTarget = false;
                    var ghost = WindowUI.Stretch(rect, "Empty socket").gameObject.AddComponent<Image>();
                    ghost.sprite = backdrop;
                    ghost.color = new Color(.5f, .5f, .5f, .5f);
                    ghost.raycastTarget = false;
                    slot.Backdrop = ghost;
                }
                slot.Background = background;
                slot.Scene = this;
                slot.Target = target;
                slot.Index = grid.Index(x, y);
                slot.Column = x;
                slot.Section = section;

                slot.Read = (cell, screenPoint) =>
                {
                    if (!shop.CanOpenWindow(view.Target, readOnly: true) || cell.MainIndex < 0) return;
                    int slotIndex = cell.MainIndex;
                    var child = view.Storage.GetSlot(slotIndex).Item;
                    if (child != null) DoubleClickItem(new ShopWindowTarget(target, view.Storage, slotIndex, child), cell.Icon?.rectTransform ?? (RectTransform)cell.transform, screenPoint);
                };
                view.Cells.Add(slot);
                view.CellsByIndex.Add(slot.Index, slot);
            }
    }

    private void BuildPlainInventory(InventoryWindow view, ItemInventoryWindow content, Func<string, string> caption)
    {
        var layout = view.Layout;
        var body = view.Body;
        var size = visuals.CellSize;
        int left = 0, height = 0;
        for (int section = 0; section < layout.SectionCount; section++)
        {
            var grid = layout.Region(section);
            var title = layout.SectionTitleKey(section);
            int top = title == null ? 0 : 19;
            if (title != null)
            {
                var header = RegionAt(body, "Section", left, 0, Math.Max(48, grid.Width * size), top);
                var label = WindowUI.Text(header, visuals.Font, title == "power" && content.Localize == null ? visuals.Ui(title) : caption(title), 12, top);
                FillRegion(label.rectTransform);
            }
            AddInventoryCells(view, section, body, left, top);
            left += Math.Max(grid.Width * size, title == null ? 0 : 52) + 8;
            height = Math.Max(height, top + size * grid.Height);
        }
        if (content.Commands is { Count: > 0 } commands)
        {
            var described = commands as IItemPanelCommands;
            int count = commands.Count;
            string groupTitle = described?.TitleKey == null ? null : caption(described.TitleKey);
            int controlHeight = 30 * count + 4 * Math.Max(0, count - 1);
            int top = groupTitle == null ? 0 : 19;
            if (top != 0)
            {
                var header = RegionAt(body, "Controls title", left, 0, 126, top);
                FillRegion(WindowUI.Text(header, visuals.Font, groupTitle, 12, top).rectTransform);
            }
            var column = WindowUI.Column(RegionAt(body, "Controls", left, top, 126, controlHeight), "Controls", 126, controlHeight);
            column.GetComponent<VerticalLayoutGroup>().spacing = 4;
            left += 126;
            height = Math.Max(height, top + controlHeight);
            AddInventoryCommands(view, commands, column, caption);
        }
        if (layout.SectionCount == 1 && layout.SectionTitleKey(0) == null && view.Commands.Count == 0)
            body.sizeDelta = view.Cells.Count == 1 && view.Cells[0].Backdrop != null
                ? view.Cells[0].Backdrop.sprite.rect.size : new Vector2(layout.VisibleWidth(0) * size, height);
        else body.sizeDelta = new Vector2(Math.Max(0, left - (view.Commands.Count == 0 ? 8 : 0)), height);
    }

    private static string CommandLabel(IItemCommands commands, int index, Func<string, string> translate)
    {
        var key = commands.LabelKey(index);
        if (key != null && translate(key) is { } text && text != key) return text;
        return commands.Label(index);
    }

    private void AddInventoryCommands(InventoryWindow view, IItemCommands commands, Transform parent, Func<string, string> caption)
    {
        view.CommandPresentation = commands;
        int count = commands.Count;
        for (int i = 0; i < count; i++)
        {
            int index = i;
            string label = CommandLabel(commands, i, caption);
            void Execute()
            {
                PlayControlClick();
                shop.TryExecutePanelCommand(view.Target, commands, index);
                UpdateInventoryWindow(view);
            }
            var button = view.Controls == null ? AddAction(parent, label, Execute) : resources.Button(parent, label, Execute);
            if (view.Controls == null && button.GetComponentInChildren<TMP_Text>() is { } buttonText)
            {
                buttonText.enableWordWrapping = false;
                buttonText.overflowMode = TextOverflowModes.Ellipsis;
                buttonText.enableAutoSizing = true;
                buttonText.fontSizeMin = 7;
                buttonText.fontSizeMax = Mathf.Max(7, visuals.MachineSkin != null && visuals.MachineSkin.ButtonSize > 0 ? visuals.MachineSkin.ButtonSize : 12);
                buttonText.margin = new Vector4(4, 2, 4, 2);
            }
            view.Commands.Add(button);
        }
    }

    private InventoryWindow dragInventory, selectedInventory;
    private int bandCompletedFrame = -1;
    private PointerEventData innerPointer;
    private bool innerBand;
    private ShopInnerSlot innerStart;
    private Vector2Int innerPivot;
    internal void BeginInnerDrag(ShopInnerSlot slot, PointerEventData data)
    {
        ReleaseLayoutPreview();
        ClearLongPress();
        if (data.button != PointerEventData.InputButton.Left || !openInventories.TryGetValue(slot.Target.Item, out var view) ||
            !shop.CanOpenWindow(view.Target)) return;
        if (visuals.QuickMove?.Invoke() != null) return;
        if (slot.Item != null)
        {
            var slotTarget = new ShopWindowTarget(slot.Target, view.Storage, slot.MainIndex, slot.Item);
            if (DispatchPointerInteraction(slotTarget, Gameplay.ItemInteractionKind.DragBegin,
                Gameplay.ToolTarget.ForItem(slot.Item, shop.IsCustomerStock(slot.Target.Root)),
                0, 1, data.pressPosition, !shop.CanInteractWith(slotTarget)) != Gameplay.ItemInteractionResult.Pass) return;
            if (!CanExportFromInventory(view, slot.Item)) return;
        }
        if (selectedInventory != view) ClearInventorySelection();
        selectedInventory = view;
        ClearGroup();
        innerPointer = data;
        data.eligibleForClick = false;
        dragInventory = view; innerStart = slot; innerBand = slot.Item == null;
        if (innerBand || !view.Selection.Contains(slot.Item)) view.Selection.Clear();
        else if (view.Selection.RemoveWhere(it => !CanExportFromInventory(view, it)) > 0) SelectionChanged?.Invoke();
        if (innerBand) { selectionBand.gameObject.SetActive(true); selectionBand.SetAsLastSibling(); }
        else
        {
            var region = view.Layout.Region(slot.Section);
            int start = slot.Index - region.Start;
            innerPivot = new Vector2Int(start % region.Width, start / region.Width);

            var startRect = (RectTransform)slot.transform;
            var corner = startRect.TransformPoint(new Vector3(startRect.rect.xMin, startRect.rect.yMax));
            dragCellOffset = PointerPoint(RectTransformUtility.WorldToScreenPoint(data.pressEventCamera, corner)) - PointerPoint(data.pressPosition);
            if (view.Selection.Add(slot.Item)) SelectionChanged?.Invoke();
            BeginHandling(slot.Item);
            formation = new ShopFormation(innerPivot.x, innerPivot.y, 0, false, view.Selection.Count == 1);
            if (view.Selection.Count > 1) PaintInnerSelection(view);
            int i = 0;
            var press = PointerPoint(data.pressPosition);
            foreach (var child in view.Selection)
            {
                if (!view.ContentsIcons.TryGetValue(child, out var icon)) continue;
                ShowDragImage(i++,icon,child,press,data.pressEventCamera);
                icon.gameObject.SetActive(false);
            }
            for (; i < ghostImages.Count; i++) ghostImages[i].gameObject.SetActive(false);
            dragGhost.gameObject.SetActive(true); dragGhost.SetAsLastSibling();
        }
        InnerDrag(data);
    }

    internal void InnerDrag(PointerEventData data)
    {
        var view = dragInventory;
        if (view == null) return;
        if (!innerBand)
        {
            dragGhost.anchoredPosition = PointerPoint(data.position);
            PreviewInventoryDrag(data);
            return;
        }
        var a = PointerPoint(data.pressPosition); var b = PointerPoint(data.position);
        var bounds = Rect.MinMaxRect(Mathf.Min(a.x,b.x), Mathf.Min(a.y,b.y), Mathf.Max(a.x,b.x), Mathf.Max(a.y,b.y));
        selectionBand.anchoredPosition = bounds.center; selectionBand.sizeDelta = bounds.size;
        view.Selection.Clear();
        foreach (var cell in view.Cells)
        {
            if (cell.Item == null || !cell.gameObject.activeInHierarchy || !CanExportFromInventory(view, cell.Item) ||
                InventoryOrganization.IsPinned(cell.Item)) continue;
            var rect = (RectTransform)cell.transform;
            Vector2 Corner(Vector2 local) => PointerPoint(RectTransformUtility.WorldToScreenPoint(data.pressEventCamera, rect.TransformPoint(local)));
            var min = Corner(rect.rect.min); var max = Corner(rect.rect.max);
            if (bounds.Overlaps(Rect.MinMaxRect(min.x, min.y, max.x, max.y))) view.Selection.Add(cell.Item);
        }
        PaintInnerSelection(view);
    }
    private static bool CanExportFromInventory(InventoryWindow view, IGameItem item) =>
        item != null && (view.Storage is not IItemExportPolicy export || export.CanExportItem(item));

    private static int FindInventorySection(IItemInventoryPanel panel, int originIndex, int fallbackSection)
    {
        if (panel == null) return fallbackSection;
        for (int s = 0; s < panel.SectionCount; s++)
            if (panel.Region(s).ContainsIndex(originIndex)) return s;
        return fallbackSection;
    }

    private static int EffectiveInnerSection(InventoryWindow view, int defaultSection)
    {
        if (view?.Layout == null || view.Selection.Count <= 1 || defaultSection < 0) return defaultSection;
        var region = view.Layout.Region(defaultSection);
        foreach (var item in view.Selection)
            if (view.Layout.TryGetPlacement(item, out var place) && !region.ContainsIndex(place.OriginIndex)) return -1;
        return defaultSection;
    }

    private void UpdateInnerOrientation()
    {
        var view = dragInventory;
        if (EffectiveInnerSection(view, innerStart.Section) < 0) return;
        bool slid = CenterSingleGhost();
        if (!ReadDragOrientation(view.Selection, innerPivot.x, innerPivot.y))
        {
            if (slid) PreviewInventoryDrag(innerPointer);
            return;
        }
        int i = 0;
        foreach (var child in view.Selection)
        {
            if (!view.ContentsIcons.ContainsKey(child) || !view.Layout.TryGetPlacement(child, out var place)) continue;
            var region = view.Layout.Region(FindInventorySection(view.Layout, place.OriginIndex, innerStart.Section));
            if (region.Width <= 0) continue;
            int index = place.OriginIndex - region.Start;
            var p = formation.Project(child.Shape, index % region.Width, index / region.Width);
            var rect = ghostImages[i++].rectTransform;
            OrientGhost(rect, p.X - innerPivot.x, p.Y - innerPivot.y, p.Grid, p.Rotation, p.Flipped);
        }
        ClearPlacementPreview();
        InnerDrag(innerPointer);
    }

    private void ClearInventorySelection()
    {
        if (selectedInventory == null) return;
        selectedInventory.Selection.Clear(); SelectionChanged?.Invoke();
        PaintInnerSelection(selectedInventory);
        selectedInventory = null;
    }

    private void PaintInnerSelection(InventoryWindow view)
    {
        foreach (var cell in view.Cells)
        {
            bool locked = cell.Item != null && !CanExportFromInventory(view, cell.Item);
            bool selected = !locked && cell.Item != null && view.Selection.Contains(cell.Item);
            if (cell.Backdrop == null) cell.Background.sprite = selected ? visuals.SelectionCell : cell.BaseBackground ?? visuals.FixtureCell;
            if (cell.Backdrop != null && selected)
            {
                if (cell.Overlay == null)
                {
                    var overlay = WindowUI.Stretch((RectTransform)cell.transform, "Slot state").gameObject.AddComponent<Image>();
                    overlay.raycastTarget = false;
                    cell.Overlay = overlay;
                }
                cell.Overlay.sprite = visuals.SelectionCell;
                cell.Overlay.color = new Color(visuals.CellInk.r, visuals.CellInk.g, visuals.CellInk.b, .55f);
                cell.Overlay.enabled = true;
            }
            else if (cell.Overlay != null) cell.Overlay.enabled = false;
        }
    }
    internal void EndInnerDrag(PointerEventData data)
    {
        var view = dragInventory;
        if (view == null) return;
        try
        {
            if (innerBand) { InnerDrag(data); bandCompletedFrame = Time.frameCount; SelectionChanged?.Invoke(); return; }
            if (!shop.CanOpenWindow(view.Target)) return;
            var travel = data.pointerCurrentRaycast.gameObject?.GetComponentInParent<OutingGridInput>();
            if (travel != null)
            {
                if (travel.Owner.DropFrom(new InventorySurface(shop,view.Target,view.Layout,view.Storage,EffectiveInnerSection(view, innerStart.Section)),
                    view.Selection,formation,innerPivot,travel,data)) RefreshAfterInventoryAction();
                return;
            }
            var drop = DropCell(data);
            var fixture = data.pointerCurrentRaycast.gameObject?.GetComponentInParent<ShopFixtureDrop>();
            var inner = data.pointerCurrentRaycast.gameObject?.GetComponentInParent<ShopInnerSlot>();
            var occupied = drop.HasValue ? GetView(drop.Value.Area).Grid.GetItem(drop.Value.Cell.x, drop.Value.Cell.y) : inner?.Item;
            if (view.Selection.Count == 1)
            {
                ShopWindowTarget draggedSource = null;
                foreach (var cell in view.Cells)
                {
                    if (cell.Item == null || cell.Index != cell.MainIndex || !view.Selection.Contains(cell.Item)) continue;
                    draggedSource = new ShopWindowTarget(view.Target, view.Storage, cell.Index, cell.Item);
                    break;
                }
                if (draggedSource != null)
                {
                    var endTarget = occupied != null && !view.Selection.Contains(occupied)
                        ? Gameplay.ToolTarget.ForItem(occupied, shop.IsCustomerStock(occupied))
                        : fixture != null ? Gameplay.ToolTarget.ForControl(fixture.ControlKey)
                        : Gameplay.ToolTarget.Empty;
                    if (DispatchPointerInteraction(draggedSource, Gameplay.ItemInteractionKind.DragEnd, endTarget,
                        0, 1, data.position, endTarget.IsReadOnly) != Gameplay.ItemInteractionResult.Pass)
                    {
                        RefreshAfterInventoryAction(drop?.Area);
                        return;
                    }
                }
            }
            if (inner != null && occupied != null && !view.Selection.Contains(occupied) && TryExchangeAtPointer(data))
            {
                UpdateInventories();
                return;
            }
            if (occupied != null && !view.Selection.Contains(occupied))
            {
                var target = drop.HasValue ? new ShopWindowTarget(drop.Value.Area, occupied) :
                    new ShopWindowTarget(inner.Target, openInventories[inner.Target.Item].Storage, inner.MainIndex, occupied);
                ShopWindowTarget reading = null;
                foreach (var cell in view.Cells)
                {
                    if (cell.Item == null || cell.Index != cell.MainIndex || !view.Selection.Contains(cell.Item)) continue;
                    var source = new ShopWindowTarget(view.Target, view.Storage, cell.Index, cell.Item);
                    if (shop.DropOn(source, target) == Gameplay.ItemDropResult.Accept && source.Item.Lifecycle == ItemLifecycle.Alive && OpensToolView(source.Item)) reading = source;
                }
                RefreshAfterInventoryAction(drop?.Area);
                if (reading != null) PresentInspection(reading);
                return;
            }
            if (inner != null || drop.HasValue && (view.Selection.Count == 1 || formation.Changed || PreciseModifier() ||
                shop.UsesLayout(new InventorySurface(shop, view.Target, view.Layout, view.Storage, EffectiveInnerSection(view, innerStart.Section)),
                    new InventorySurface(shop, drop.Value.Area))))
            {
                PlaceInventorySelection(data);
                return;
            }
            if (!drop.HasValue && fixture == null) return;
            if (!drop.HasValue && fixture != null && view.Selection.Count == 1)
            {
                foreach (var cell in view.Cells)
                {
                    if (cell.Item == null || cell.Index != cell.MainIndex || !view.Selection.Contains(cell.Item)) continue;
                    if (!cell.Item.TryGet<Gameplay.IEquippable>(out _)) break;
                    var source = new ShopWindowTarget(view.Target, view.Storage, cell.Index, cell.Item);
                    if (shop.TryUseTool(source, Gameplay.ToolTarget.ForControl(fixture.ControlKey), out bool opensWindow))
                    {
                        RefreshAfterInventoryAction();
                        if (opensWindow && cell.Item.Lifecycle == ItemLifecycle.Alive) PresentInspection(source);
                        return;
                    }
                    break;
                }
            }
            if (fixture != null && fixture.Facility.FullId != null)
            {
                var selected = new System.Collections.Generic.HashSet<IGameItem>(view.Selection, ItemReferenceComparer.Instance);
                var fromSurface = new InventorySurface(shop, view.Target, view.Layout, view.Storage, EffectiveInnerSection(view, innerStart.Section));
                if (shop.DropIntoFacility(fromSurface, selected, fixture.Facility) > 0)
                {
                    foreach (var cell in view.Cells)
                        if (cell.Item != null && selected.Contains(cell.Item) && !fromSurface.Locate(cell.Item, out _))
                            view.Selection.Remove(cell.Item);
                    UpdateInventoryWindow(view);
                    UpdateInventories();
                }
                return;
            }
            var dest = GetView(drop?.Area ?? fixture.Area);
            var grid = shop.GetGrid(view.Area);
            int host = grid.Position(view.Target.Root).MainIndex;
            foreach (var cell in view.Cells)
            {
                var child = cell.Item;
                if (child == null || cell.MainIndex != cell.Index || !view.Selection.Contains(child) ||
                    !ReferenceEquals(view.Storage.GetSlot(cell.Index)?.Item, child)) continue;
                if (shop.TryEject(view.Area, host % grid.Width, host / grid.Width, cell.Index, drop?.Area ?? fixture.Area, null, view.Target, formation))
                    view.Selection.Remove(child);
            }
            RefreshItems(dest); UpdateInventoryWindow(view); PaintInnerSelection(view);
        }
        finally
        {
            if (!innerBand)
            {
                EndHandling();
                ClearPlacementPreview();
                ClearInventorySelection();
                foreach (var icon in view.ContentsIcons.Values) icon.gameObject.SetActive(true);
                foreach (var ghost in ghostImages) itemLayers.Show(ghost, null);
                dragGhost.gameObject.SetActive(false);
            }
            ReleaseLayoutPreview();
            innerPointer = null;
            selectionBand.gameObject.SetActive(false); dragInventory = null; innerStart = null; innerBand = false;
        }
    }

    private void UpdateInventories()
    {
        foreach (var pair in componentWindows)
            if (!shop.CanOpenWindow(pair.Value.Target, pair.Value.ReadOnly) ||
                (pair.Value.Window is InspectionWindow openInspection && !IsInspectionTargetPresent(pair.Key, openInspection.Target)))
                closedInventories.Add(pair.Key);
        foreach (var item in closedInventories)
            if (componentWindows.Remove(item, out var entry)) Windows.Close(entry.Window);
        closedInventories.Clear();
        foreach (var pair in customWindows)
            if (!shop.CanOpenWindow(pair.Value.Target, pair.Value.ReadOnly)) closedInventories.Add(pair.Key);
        foreach (var item in closedInventories) CloseCustomWindow(item);
        closedInventories.Clear();
        foreach (var pair in openInventories)
            if (pair.Value.KeepOpen?.Invoke() != false && shop.CanOpenWindow(pair.Value.Target, pair.Value.ReadOnly)) UpdateInventoryWindow(pair.Value);
            else closedInventories.Add(pair.Key);
        foreach (var item in closedInventories) CloseInventory(item);
        closedInventories.Clear();
    }

    private void UpdateInventoryWindow(InventoryWindow view)
    {
        if (view.CommandPresentation is { } commands)
        {
            int? revision = (commands as IItemPanelCommandRevision)?.CommandRevision;
            if (!view.HasCommands || revision != view.CommandRevision) UpdateCommandButtons(view, commands);
            view.HasCommands = true;
            view.CommandRevision = revision.GetValueOrDefault();
        }
        if (view.HasLayout && view.Layout.Revision == view.Revision) return;
        view.HasLayout = true;
        view.Revision = view.Layout.Revision;
        SyncInventoryRegions(view);
        UpdateInventoryCells(view);
    }

    // Resize only changed slot sections after a layout revision. Other controls retain focus and subscriptions.
    private void SyncInventoryRegions(InventoryWindow view)
    {
        if (view.Regions == null) return;
        List<int> changed = null;
        for (int i = 0; i < view.Regions.Length; i++)
        {
            var (parent, previous) = view.Regions[i];
            if (parent == null) continue;
            var next = view.Layout.Region(i);
            if (next.Start != previous.Start || next.Width != previous.Width || next.Height != previous.Height)
                (changed ??= new()).Add(i);
        }
        if (changed == null) return;
        if (dragInventory == view) CancelInventoryDrag();
        // Remove the old indices for all changed sections before reusing any of them.
        for (int i = view.Cells.Count - 1; i >= 0; i--)
        {
            var cell = view.Cells[i];
            if (!changed.Contains(cell.Section)) continue;
            view.CellsByIndex.Remove(cell.Index);
            view.Cells.RemoveAt(i);
            cell.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(cell.gameObject);
        }
        foreach (int section in changed)
        {
            AddInventoryCells(view, section, view.Regions[section].Parent, 0, 0);
            var region = view.Regions[section].Grid;
            if (region.Width == 0 || region.Height == 0) view.Controls?.ResizeSlots(section, Vector2.zero);
        }
    }

    private void UpdateCommandButtons(InventoryWindow view, IItemCommands commands)
    {
        for (int i = 0; i < view.Commands.Count; i++)
        {
            var button = view.Commands[i];
            bool unlocked = commands.CanExecute(i);
            if (view.HasCommands && button.interactable == unlocked) continue;
            button.interactable = unlocked;
            if (view.Controls == null) continue;
            button.image.color = unlocked ? Color.white : visuals.MachineSkin.DisabledTint;
            button.GetComponentInChildren<TMP_Text>().color = unlocked ? visuals.ButtonTextColor : visuals.MachineSkin.DisabledText;
        }
    }

    private void UpdateInventoryCells(InventoryWindow view)
    {
        InvalidateToolTargets();
        int icons = 0;
        view.ContentsIcons.Clear();
        var styled = view.Layout as IStyledInventoryPanel;
        foreach (var cell in view.Cells)
        {
            var region = view.Layout.Region(cell.Section);
            bool inVisibleWidth = cell.Column < view.Layout.VisibleWidth(cell.Section);
            var slot = inVisibleWidth ? view.Storage.GetSlot(cell.Index) : null;
            bool available = slot != null;
            bool showCell = available || (inVisibleWidth && styled != null && styled.ShowUnavailableCell(cell.Section, cell.Index));
            cell.gameObject.SetActive(showCell);
            cell.MainIndex = -1;
            cell.Item = null;
            cell.Icon = null;
            if (!showCell) continue;
            if (cell.Backdrop == null)
            {
                var baseSprite = ResolveCellBackdrop(view.Layout, cell.Section, cell.Index, available);
                cell.BaseBackground = baseSprite;
                cell.Background.sprite = baseSprite;
            }
            cell.Background.raycastTarget = available;
            if (view.Controls != null && (cell.Backdrop == null || region.Width > 1 || region.Height > 1) && cell.Index == region.Start)
                view.Controls.ResizeSlots(cell.Section, new Vector2(view.Layout.VisibleWidth(cell.Section), region.Height) * visuals.CellSize);
            if (!available)
            {
                if (cell.Overlay != null) cell.Overlay.enabled = false;
                continue;
            }
            var child = slot is ModuleOccupy marker ? marker.MainSlot.Item : slot.Item;
            if (cell.Backdrop != null)
            {
                var socketSize = region.Width == 1 && region.Height == 1
                    ? cell.Backdrop.sprite.rect.size
                    : Vector2.one * visuals.CellSize;
                if (child != null && region.Width == 1 && region.Height == 1)
                {
                    var socketShape = child.Shape;
                    socketSize = new Vector2(socketShape.Grid.GetWidth(socketShape.Rotation), socketShape.Grid.GetHeight(socketShape.Rotation)) * visuals.CellSize;
                }
                ((RectTransform)cell.transform).sizeDelta = socketSize;
                cell.Backdrop.enabled = child == null;
                if (view.Controls != null && region.Width == 1 && region.Height == 1) view.Controls.ResizeSlots(cell.Section, socketSize);
                else if (view.Cells.Count == 1) view.Frame.FitContent(view.Body, socketSize);
            }
            if (child == null) continue;
            if (!view.Layout.TryGetPlacement(child, out var placement)) continue;
            cell.MainIndex = placement.MainIndex;
            cell.Item = child;
            if (slot is ModuleOccupy) continue;
            if (icons == view.Icons.Count) view.Icons.Add(CreateGraphic(view.Body, "Contents"));
            var image = view.Icons[icons++];
            image.transform.SetParent(cell.transform.parent, false);
            image.transform.SetAsLastSibling();
            image.gameObject.SetActive(true);
            view.ContentsIcons.Add(child, image);
            image.sprite = visuals.SpriteFor(child);
            image.preserveAspect = true;
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            var shape = child.Shape;
            int w = cell.Backdrop == null && region.Width == 1 && region.Height == 1 ? 1 : shape.Grid.GetWidth(shape.Rotation);
            int h = cell.Backdrop == null && region.Width == 1 && region.Height == 1 ? 1 : shape.Grid.GetHeight(shape.Rotation);
            int origin = placement.OriginIndex - region.Start, main = placement.MainIndex - region.Start;
            rect.anchoredPosition = ((RectTransform)cell.transform).anchoredPosition +
                new Vector2(origin % region.Width - main % region.Width, main / region.Width - origin / region.Width) * visuals.CellSize;
            rect.anchoredPosition += new Vector2(w,-h) * (.5f * visuals.CellSize);
            rect.pivot = new Vector2(.5f,.5f);
            rect.sizeDelta = new Vector2((shape.Rotation & 1) == 0 ? w : h, (shape.Rotation & 1) == 0 ? h : w) * visuals.CellSize;
            rect.localRotation = Quaternion.Euler(0,0,-90 * shape.Rotation);
            rect.localScale = new Vector3(shape.Flip?.Flipped == true ? -1 : 1, 1, 1);
            itemLayers.Show(image, child);
        }
        foreach (var cell in view.Cells)
            if (cell.Item != null) view.ContentsIcons.TryGetValue(cell.Item, out cell.Icon);
        for (int i = icons; i < view.Icons.Count; i++) { itemLayers.Show(view.Icons[i], null); view.Icons[i].gameObject.SetActive(false); }
        if (view.Selection.RemoveWhere(it => !view.ContentsIcons.ContainsKey(it) || !CanExportFromInventory(view, it)) > 0)
            SelectionChanged?.Invoke();
        PaintInnerSelection(view);
    }

    private void CancelInventoryDrag()
    {
        ClearPlacementPreview(); innerPointer = null; handledItem = null;
        dragInventory = null; innerStart = null; innerBand = false;
        selectionBand.gameObject.SetActive(false); dragGhost.gameObject.SetActive(false);
        foreach (var ghost in ghostImages) itemLayers.Show(ghost, null);
    }

    private void CloseInventory(IGameItem item, bool playSound = true)
    {
        if (!openInventories.Remove(item, out var view)) return;
        RememberStorageTabs(item, view.Frame?.Surface);
        if (playSound && item.Lifecycle == ItemLifecycle.Alive && item.TryGet<Gameplay.IItemInteractionSounds>(out var sounds) && sounds.Close is { } close)
            Audio.Channel<Audio.EffectsChannel>().Play(close);
        InvalidateToolTargets();
        if (selectedInventory == view) ClearInventorySelection();
        if (dragInventory == view) CancelInventoryDrag();
        foreach (var icon in view.Icons) itemLayers.Show(icon, null);
        try { view.Lifetime?.Dispose(); }
        finally
        {
            view.Frame.Hide();
            UnityEngine.Object.Destroy(view.Frame.Root.gameObject);
        }
    }
}

internal sealed class ShopInnerSlot : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler, IScrollHandler
{
    internal UnityShopScene Scene;
    internal ShopWindowTarget Target;
    internal IGameItem Item;
    internal Image Icon, Backdrop, Background, Preview, Overlay;
    internal Sprite BaseBackground;
    internal ShopArea Area => Target.Area;
    internal int Index { get; set; }
    internal int MainIndex { get; set; }
    internal int Column { get; set; }
    internal int Section { get; set; }
    internal Action<ShopInnerSlot,Vector2> Read;
    public void OnPointerDown(PointerEventData data)
    {
        if (data.button != PointerEventData.InputButton.Left || Item == null) return;
        var itemTarget = Scene.ResolveInnerTarget(this);
        if (itemTarget == null) return;
        if (Scene.Session.DispatchItemInput(itemTarget, new Gameplay.ItemInputEvent(Item, Gameplay.ItemInputKind.PointerDown,
            pointerButton: 0, screenX: data.pressPosition.x, screenY: data.pressPosition.y,
            target: Gameplay.ToolTarget.ForItem(Item, Scene.Session.IsCustomerStock(Target.Root)))) == Gameplay.ItemInputResult.Block)
            return;
        Scene.BeginLongPress(itemTarget, data.pressPosition);
    }
    public void OnPointerClick(PointerEventData data)
    {
        if (data.button == PointerEventData.InputButton.Right) { if (!Scene.CancelSecondaryAction()) Scene.ShowItemMenu(this, data.position); }
        else if (data.button == PointerEventData.InputButton.Left)
        {
            if (Scene.ConsumeLongPressTrigger() || Scene.PickInner(this) || Scene.QuickTransfer(this)) return;
            if (data.clickCount == 2) Read?.Invoke(this, data.position);
            else if (Item != null && Scene.ResolveInnerTarget(this) is { } itemTarget)
                Scene.DispatchPointerInteraction(itemTarget, Gameplay.ItemInteractionKind.Click,
                    Gameplay.ToolTarget.ForItem(Item, Scene.Session.IsCustomerStock(Target.Root)),
                    0, data.clickCount, data.position, !Scene.Session.CanInteractWith(itemTarget));
        }
    }
    public void OnPointerEnter(PointerEventData data) => Scene.HoverSlot(this, data);
    public void OnPointerExit(PointerEventData data) => Scene.HoverSlot(this, null);
    public void OnScroll(PointerEventData data) => Scene.ScrollItemHover(data.scrollDelta.y);
    private void OnDisable() => Scene?.HoverSlot(this, null);
    public void OnBeginDrag(PointerEventData data) => Scene.BeginInnerDrag(this, data);
    public void OnDrag(PointerEventData data) => Scene.InnerDrag(data);
    public void OnEndDrag(PointerEventData data) => Scene.EndInnerDrag(data);
}
