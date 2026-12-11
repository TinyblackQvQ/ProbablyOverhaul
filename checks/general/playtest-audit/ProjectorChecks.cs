using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Shop;

internal static class ProjectorChecks
{
    private sealed class Rows : IItemInfoWriter
    {
        internal readonly List<string> Text = new();
        public void Add(ItemInfoEntry entry) => Text.Add(entry.Text);
    }

    internal static void Verify(ContentRegistration content, NewGameSetup setup, ItemRuntimeContext runtime,
        IReadOnlyDictionary<string,JObject> languages)
    {
        void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException("Mirage projector: " + message);
        }
        using var run = GameRun.Create(setup.CreateRequest(), content);
        run.Mount(runtime);
        var shop = run.Shop;
        shop.Mount(runtime);
        foreach (var existing in shop.Counter.ContainedItems.ToArray()) existing.Destroy();
        var factory = content.ItemFactory;
        IGameItem Item(string id) => factory.Create(new ResourceId("ps", "item", id));
        using var projector = Item("mirage_projector");
        var machine = projector.Get<IWorkstationAccess>();
        var panel = (ItemInventoryWindow)ItemWindows.Build(projector);
        var sections = (IMachineInventoryPanel)panel.Layout;
        Require(projector.Shape.Grid.Width == 3 && projector.Shape.Grid.Height == 3 && projector.UnitValue == 400 &&
            projector.Categories.Contains(StockItem.Category("protected_property")), "native footprint, value and protection");
        Require(sections.SectionCount == 3 && sections.Region(1).Width == 7 && sections.Region(1).Height == 5 &&
            sections.HeaderIcon(0) != null && sections.SocketBackdrop(0) != null &&
            sections.HeaderIcon(2) != null && sections.SocketBackdrop(2) != null, "power, modules and note window");
        const string mask = "10000010001000001110000010001000001";
        for (int i = 0; i < mask.Length; ++i)
            Require((projector.Storage.GetSlot(1+i) != null) == (mask[i] == '0'), "window availability at " + i);
        using var plain = Item("postit");
        MirageProjector.InstallInstructions(factory, projector);
        var note = machine.GetSlot(36).Item;
        Require(note.Definition == plain.Definition && note.UnitValue == 0 && note.Categories.Contains(StockItem.Category("document")) &&
            note.Categories.Contains(StockItem.Category("protected_property")), "ordinary protected document used for manual");
        Require(shop.Counter.PlaceInFirstSpace(projector), "projector placed on back counter");
        var module = Item("system_module_performance");
        var battery = Item("energy_credit");
        var demand = projector.Get<IMachinePowerDraw>();
        var processor = projector.Get<IItemProcessor>();
        Require(demand.PowerDraw == 16 && !processor.ProcessOnce(ItemProcessTrigger.TurboBoost), "base draw and overnight-only operation");
        var config = module.Get<IConfigurableModuleStats>();
        config.SetBaseStats(new ModuleStats(19, 25, 9));
        int origin = machine.FindInput(module);
        Require(origin > 1 && !machine.CanPutItem(module, 1) && machine.TryPutItem(module, origin) &&
            demand.PowerDraw == 12, "masked module placement and efficiency");
        shop.Get<IShopNightCycle>().ProcessNight();
        Require(shop.Get<ProjectorDisplay>().Bonus == 0 && machine.TryPutItem(battery, 0), "unpowered night and battery installation");
        shop.Get<IShopNightCycle>().ProcessNight();
        Require(shop.Get<ProjectorDisplay>().Bonus == 108 && shop.Get<ShopAttraction>().Attractiveness == shop.Get<ShopAttraction>().AttractionBase.Value - shop.Get<ShopAttraction>().TrashPenalty + 108 &&
            ((StoredItemPower)battery.Get<IItemPower>()).Charge == 88, "nightly draw and calendar attractiveness");
        using var restored = factory.Restore(factory.Save(projector));
        var restoredNote = restored.Storage.GetSlot(36).Item;
        Require(restored.Storage.GetSlot(1) == null && restored.Storage.GetSlot(origin)?.Item != null &&
            restored.Get<IMachinePowerDraw>().PowerDraw == 12, "saved grid mask, module and charge");
        foreach (var (locale, table) in languages)
        {
            content.Texts.SetLocale(locale);
            string Native(string key) => (string)table[key] ?? (string)languages["en"][key] ?? throw new InvalidOperationException(key);
            Require(plain.DisplayName == Native("Item:item_postit_name") && plain.Description == restoredNote.Description &&
                restoredNote.DisplayName == Native("Item:item_projector_instruction_name") &&
                restoredNote.Get<IItemFlavorText>().Text == Native("Item:item_projector_instruction_flavor"), locale + " restored manual");
            var rows = new Rows();
            ItemInformation.Write(restored, ItemInfoView.Details, rows);
            Require(rows.Text.Contains(string.Format(content.Texts.Culture, Native("Mechanic:mech_projector_attractiveness_active"), 108)) &&
                panel.Localize("modules") == Native("Mechanic:mech_projector_label_module"), locale + " active tooltip and section title");
        }
        content.Texts.SetLocale("en");
        restoredNote.CustomName = "player label";
        Require(restoredNote.DisplayName == "player label", "manual respects a player's rename");
        var emptyCell = (StoredItemPower)battery.Get<IItemPower>();
        Require(emptyCell.TrySupply(emptyCell.Charge), "empty the installed battery");
        foreach (int efficiency in new[] { 100, 150 })
        {
            config.SetBaseStats(new ModuleStats(19, efficiency, 9));
            Require(demand.PowerDraw == 0 && processor.ProcessOnce(ItemProcessTrigger.Overnight) && emptyCell.Charge == 0,
                "zero draw at efficiency " + efficiency);
        }
        Require(module.Get<IModuleAffixes>().TryAddAffix(new ResourceId("ps","module_affix","degrading")), "install a working affix");
        var before = module.Get<IMachineModule>().BaseStats;
        shop.Get<IShopNightCycle>().ProcessNight();
        Require(module.Get<IMachineModule>().BaseStats.Performance == before.Performance - 1, "module acts once per powered night");
        var independent = new object();
        shop.Get<ShopAttraction>().AttractionAdjustment.SetModifier(independent, 7);
        var savedDisplay = shop.SaveData()["components"]?["probablystolen::component/projector_display"];
        Require((int?)savedDisplay?["bonus"] == shop.Get<ProjectorDisplay>().Bonus, "display owns its earned contribution");
        projector.Destroy();
        shop.Get<IShopNightCycle>().ProcessNight();
        Require(shop.Get<ProjectorDisplay>().Bonus == 0 && shop.Get<ShopAttraction>().AttractionAdjustment.Value == 7, "expiry withdraws only the projector contribution");
        shop.Get<ShopAttraction>().AttractionAdjustment.RemoveModifier(independent);
        Console.WriteLine($"Mirage projector: three window sections, 35 masked cells, manual and tooltip in {languages.Count} locales, night power, affixes, resale and restore.");
    }
}
