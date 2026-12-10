using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

/// <summary>Bind a declaration to the controls of one open inventory.</summary>
internal sealed class ShopInventoryControls : IInventoryWindowControls
{
    private readonly ItemInventoryWindow content;
    private readonly ShopViewResources art;
    private readonly Func<string, string> caption;
    private readonly Action<int, RectTransform> mountSlots;
    private readonly Func<RectTransform, Vector2> mountButtons;
    private readonly Action<string> showHint;
    private readonly WindowMount[] slotMounts;
    private bool mountedCommands;
    public IGameItem Item { get; }

    internal ShopInventoryControls(IGameItem item, ItemInventoryWindow content, ShopViewResources art,
        Func<string, string> caption, Action<int, RectTransform> mountSlots, Func<RectTransform, Vector2> mountButtons,
        Action<string> showHint = null)
    {
        Item = item;
        this.content = content;
        this.art = art;
        this.caption = caption;
        this.mountSlots = mountSlots;
        this.mountButtons = mountButtons;
        this.showHint = showHint;
        slotMounts = new WindowMount[content.Layout.SectionCount];
    }

    internal void ResizeSlots(int section, Vector2 size) => slotMounts[section].SetSize(size);

    public WindowElement SectionRow(params MachineSection[] sections) => SectionGrid(0, sections);

    public WindowElement SectionGrid(int columns, params MachineSection[] sections)
    {
        if (columns < 0) throw new ArgumentOutOfRangeException(nameof(columns));
        if (sections == null) throw new ArgumentNullException(nameof(sections));
        var parts = (MachineSection[])sections.Clone();
        if (parts.Length == 0 || Array.IndexOf(parts, null) >= 0)
            throw new ArgumentException("A row needs nonempty machine sections.", nameof(sections));
        string ResolveTitle(WindowMount mount, MachineSection section) =>
            section.TitleKey == null ? null
            : section.TitleTable != null ? mount.Translate(section.TitleTable, section.TitleKey)
            : caption(section.TitleKey);
        return mount =>
        {
            var row = new ShopMachinePanelRow(mount.Root, art, columns);
            bool ready = false;
            void Arrange()
            {
                if (ready && row.Arrange()) mount.SetSize(mount.Root.sizeDelta);
            }
            for (int i = 0; i < parts.Length; i++)
            {
                var section = parts[i];
                var parent = row.Add(ResolveTitle(mount, section), art.Art(section.Icon), section.Inset, section.FillHeight);
                int index = i;
                if (section.TitleKey != null && section.Icon == null)
                    mount.Lifetime.LanguageChanged?.Invoke(mount, () => { row.SetTitle(index, ResolveTitle(mount, section)); Arrange(); });
                var child = new UnityWindowMount(parent, "Section content", art.Font, mount.Lifetime, size =>
                {
                    row.Measure(index, Mathf.CeilToInt(size.x), Mathf.CeilToInt(size.y));
                    Arrange();
                }, fillHeight: section.FillHeight);
                var element = section.Content(this) ?? throw new InvalidOperationException("A machine section returned no content.");
                element(child);
                section.Visible?.Watch(mount, visible => { row.SetVisible(index, visible); Arrange(); });
            }
            ready = true;
            Arrange();
        };
    }

    public WindowElement Slots(int storageSection) => mount =>
    {
        if ((uint)storageSection >= (uint)slotMounts.Length) throw new ArgumentOutOfRangeException(nameof(storageSection));
        if (slotMounts[storageSection] != null) throw new InvalidOperationException("An interactive storage region is already mounted in this window.");
        slotMounts[storageSection] = mount;
        mountSlots(storageSection, mount.Root);
        var grid = content.Layout.Region(storageSection);
        mount.SetSize(new Vector2(content.Layout.VisibleWidth(storageSection), grid.Height) * art.CellSize);
    };

    public WindowElement CommandButtons() => mount =>
    {
        if (content.Commands == null) throw new InvalidOperationException("This window has no command provider.");
        if (mountedCommands) throw new InvalidOperationException("The command strip is already mounted in this window.");
        mountedCommands = true;
        mount.SetSize(mountButtons(mount.Root));
    };

    public WindowElement ItemIcon(WindowValue<ShopSpriteReference> sprite, int width, int height) => mount =>
    {
        if (sprite == null || width <= 0 || height <= 0) throw new ArgumentException("An item icon needs a source and a positive size.");
        // Size/layout mounts use a top-left pivot; Image aligns its aspect-fitted quad to its own pivot.
        var icon = WindowUI.Stretch(mount.Root, "Artwork");
        var image = WindowUI.Image(icon, null, Color.white);
        image.preserveAspect = true;
        sprite.Watch(mount, reference =>
        {
            image.sprite = reference == null ? null : art.Art(reference) ?? art.UnknownItem;
            image.enabled = image.sprite != null;
        });
        mount.SetSize(new Vector2(width, height));
    };

    public WindowElement ItemButton(ShopSpriteReference sprite, WindowCaption tooltip, Action onClick,
        WindowValue<bool> selected = null, WindowValue<bool> highlighted = null, WindowValue<bool> enabled = null, int size = 22) => mount =>
    {
        if (size <= 4) throw new ArgumentOutOfRangeException(nameof(size));
        if (onClick == null) throw new ArgumentNullException(nameof(onClick));
        var box = mount.Root;
        var frame = WindowUI.Image(box, art.MachineSkin.Flat, art.MachineSkin.SocketColor);
        frame.raycastTarget = true;
        var border = WindowUI.Image(WindowUI.Stretch(box, "Border"), art.Border ?? art.Inside, Color.clear);
        border.type = Image.Type.Sliced;
        border.fillCenter = false;
        border.raycastTarget = false;
        var iconRect = WindowUI.Stretch(box, "Icon");
        iconRect.offsetMin = new Vector2(3, 3);
        iconRect.offsetMax = new Vector2(-3, -3);
        var icon = iconRect.gameObject.AddComponent<Image>();
        icon.sprite = art.Art(sprite) ?? art.UnknownItem;
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        var button = WindowUI.Button(box, frame, () =>
        {
            if (mount.AcceptsInput && (enabled?.Read() ?? true)) onClick();
        });
        button.transition = Selectable.Transition.ColorTint;
        enabled?.Watch(mount, active =>
        {
            button.interactable = active;
            icon.color = active ? Color.white : new Color(1f, 1f, 1f, .55f);
        });
        void RefreshState()
        {
            bool isSelected = selected?.Read() == true;
            bool isHighlighted = highlighted?.Read() == true;
            frame.color = isSelected ? new Color(0.28f, 0.38f, 0.32f, 1f) : isHighlighted ? new Color(0.20f, 0.30f, 0.25f, 1f) : art.MachineSkin.SocketColor;
            border.color = isSelected ? new Color(0.42f, 0.86f, 0.56f, 1f) : isHighlighted ? new Color(0.86f, 0.72f, 0.32f, 1f) : Color.clear;
        }
        selected?.Watch(mount, _ => RefreshState());
        highlighted?.Watch(mount, _ => RefreshState());
        if (selected == null && highlighted == null) RefreshState();
        if (tooltip != null && showHint != null)
        {
            string hintText = null;
            bool hovered = false;
            tooltip.Watch(mount, next =>
            {
                hintText = next;
                if (hovered) showHint(hintText);
            });
            var tracker = box.gameObject.AddComponent<ItemButtonHover>();
            tracker.Changed = inside =>
            {
                hovered = inside;
                showHint(inside ? hintText : null);
            };
            mount.OnClose(() => { if (hovered) showHint(null); });
        }
        mount.SetSize(new Vector2(size, size));
    };

    private sealed class ItemButtonHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal Action<bool> Changed;
        public void OnPointerEnter(PointerEventData _) => Changed?.Invoke(true);
        public void OnPointerExit(PointerEventData _) => Changed?.Invoke(false);
        private void OnDisable() => Changed?.Invoke(false);
    }
}
