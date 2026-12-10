using System;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;

namespace ProbablyOverhaul.Shop;

/// <summary>Interactive controls bound to the item in this particular window.</summary>
public interface IInventoryWindowControls
{
    IGameItem Item { get; }
    WindowElement Slots(int storageSection);
    WindowElement CommandButtons();
    WindowElement SectionRow(params MachineSection[] sections);
    WindowElement SectionGrid(int columns, params MachineSection[] sections);
    WindowElement ItemIcon(WindowValue<ShopSpriteReference> sprite, int width, int height);
    WindowElement ItemButton(ShopSpriteReference sprite, WindowCaption tooltip, Action onClick,
        WindowValue<bool> selected = null, WindowValue<bool> highlighted = null, WindowValue<bool> enabled = null, int size = 22);
}

public delegate WindowElement MachineSectionBuilder(IInventoryWindowControls controls);

/// <summary>One framed section of a machine window. Its content can be any window element.</summary>
public class MachineSection
{
    public string TitleKey { get; }
    public string TitleTable { get; }
    public MachineSectionType SectionType { get; }
    public ShopSpriteReference Icon { get; }
    public bool Inset { get; }
    public bool FillHeight { get; }
    public WindowValue<bool> Visible { get; }
    public MachineSectionBuilder Content { get; }

    public MachineSection(MachineSectionBuilder content, string titleKey = null, ShopSpriteReference icon = null,
        bool inset = true, bool fillHeight = false, MachineSectionType sectionType = null)
    {
        Content = content ?? throw new ArgumentNullException(nameof(content));
        TitleKey = titleKey;
        Icon = icon;
        Inset = inset;
        FillHeight = fillHeight;
        SectionType = sectionType;
    }

    private MachineSection(MachineSection source, WindowValue<bool> visible, string titleTable)
    {
        Content = source.Content;
        TitleKey = source.TitleKey;
        TitleTable = titleTable;
        SectionType = source.SectionType;
        Icon = source.Icon;
        Inset = source.Inset;
        FillHeight = source.FillHeight;
        Visible = visible;
    }

    /// <summary>Return a copy whose framed panel visibility tracks <paramref name="visible"/> while open.</summary>
    public MachineSection WithVisible(WindowValue<bool> visible) => new(this, visible, TitleTable);

    /// <summary>Return a copy whose <see cref="TitleKey"/> resolves from a specific localization table instead of the default mechanic table.</summary>
    public MachineSection WithTitleTable(string table) => new(this, Visible, table);

    public static MachineSection Inventory(IItemInventoryPanel layout, int section, MachineSectionBuilder content = null) =>
        new(content ?? (controls => controls.Slots(section)), layout.SectionTitleKey(section),
            (layout as IMachineInventoryPanel)?.HeaderIcon(section));

    /// <summary>UI section backed by a logical <see cref="SlotsHandler"/> space (physical grid or virtual buffer).</summary>
    public static MachineSection SlotSpace(MachineSectionType type, Func<SlotsHandler, IInventoryWindowControls, WindowElement> content,
        ShopSpriteReference icon = null, bool inset = true, bool fillHeight = false)
    {
        if (type == null) throw new ArgumentNullException(nameof(type));
        if (content == null) throw new ArgumentNullException(nameof(content));
        return new(controls =>
            controls.Item.TryGetSectionLayout(out var layout) && layout.TryGetSection(type, out var handler)
                ? content(handler, controls)
                : mount => mount.SetSize(UnityEngine.Vector2.zero),
            type.Label?.Value ?? type.Id.Id, icon, inset, fillHeight, type);
    }

    public static MachineSection Actions(IItemCommands commands) =>
        new(controls => controls.CommandButtons(), (commands as IItemPanelCommands)?.TitleKey, inset: false);

    public static MachineSection[] Standard(IMachineInventoryPanel layout, IItemCommands commands)
    {
        bool hasCommands = commands != null && commands.Count > 0;
        var result = new MachineSection[layout.SectionCount + (hasCommands ? 1 : 0)];
        for (int i = 0; i < layout.SectionCount; ++i) result[i] = Inventory(layout, i);
        if (hasCommands) result[layout.SectionCount] = Actions(commands);
        return result;
    }
}
