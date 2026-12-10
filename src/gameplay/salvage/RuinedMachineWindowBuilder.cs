using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Salvage;

/// <summary>Builds the three-section Ruined Machine window using the UI localization table and hiding the Cache panel until revealed.</summary>
public class RuinedMachineWindowBuilder : IItemWindow, ISharableComponent
{
    public const string SectionTitleTable = "UI";

    public static readonly RuinedMachineWindowBuilder Instance = new();

    public ItemWindowContent Build(IGameItem item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        if (item.TryGet<IRuinedMachine>(out var machine))
        {
            var shop = SalvageContent.ShopHolder(item)?.Session;
            if (shop == null || !shop.IsCustomerStock(item))
                machine.EnsurePopulated();
        }
        if (!item.TryGet<IItemInventoryPanel>(out var layout) || machine == null)
            return ItemInventoryWindow.FromItem(item);

        WindowChanges changed = (mount, refresh) =>
        {
            machine.Changed += refresh;
            mount.OnClose(() => machine.Changed -= refresh);
        };
        var cacheVisible = new WindowValue<bool>(() => machine.IsCacheRevealed, changed);

        return new ItemInventoryWindow(layout, commands: null, localize: null, body: controls => controls.SectionRow(
            MachineSection.Inventory(layout, 0).WithTitleTable(SectionTitleTable),
            MachineSection.Inventory(layout, 1).WithTitleTable(SectionTitleTable),
            MachineSection.Inventory(layout, 2).WithTitleTable(SectionTitleTable).WithVisible(cacheVisible)),
            sectionFrames: true);
    }
}
