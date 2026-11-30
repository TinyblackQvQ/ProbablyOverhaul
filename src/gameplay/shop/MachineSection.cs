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
    WindowElement ItemIcon(WindowValue<ShopSpriteReference> sprite, int width, int height);
    WindowElement ItemButton(ShopSpriteReference sprite, WindowCaption tooltip, Action onClick,
        WindowValue<bool> selected = null, WindowValue<bool> highlighted = null, WindowValue<bool> enabled = null, int size = 22);
}

public delegate WindowElement MachineSectionBuilder(IInventoryWindowControls controls);

/// <summary>One framed section of a machine window. Its content can be any window element.</summary>
public sealed class MachineSection
{
    public string TitleKey { get; }
    public ShopSpriteReference Icon { get; }
    public bool Inset { get; }
    public bool FillHeight { get; }
    public MachineSectionBuilder Content { get; }

    public MachineSection(MachineSectionBuilder content, string titleKey = null, ShopSpriteReference icon = null, bool inset = true, bool fillHeight = false)
    {
        Content = content ?? throw new ArgumentNullException(nameof(content));
        TitleKey = titleKey;
        Icon = icon;
        Inset = inset;
        FillHeight = fillHeight;
    }

    public static MachineSection Inventory(IItemInventoryPanel layout, int section, MachineSectionBuilder content = null) =>
        new(content ?? (controls => controls.Slots(section)), layout.SectionTitleKey(section),
            (layout as IMachineInventoryPanel)?.HeaderIcon(section));

    public static MachineSection Actions(IItemCommands commands) =>
        new(controls => controls.CommandButtons(), (commands as IItemPanelCommands)?.TitleKey, inset: false);

    internal static MachineSection[] Standard(IMachineInventoryPanel layout, IItemCommands commands)
    {
        var result = new MachineSection[layout.SectionCount + (commands == null ? 0 : 1)];
        for (int i = 0; i < layout.SectionCount; ++i) result[i] = Inventory(layout, i);
        if (commands != null) result[layout.SectionCount] = Actions(commands);
        return result;
    }
}
