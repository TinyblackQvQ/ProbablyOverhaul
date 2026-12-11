// TEMP-PARITY: 101-rev4 manufacturing catalog, editor labels and vanilla recycling definitions.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Manufacturing.Editor;
using ProbablyOverhaul.Recycling;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Trading;

internal static class Rev4ManufacturingCatalogChecks
{
    internal static void Run(ContentRegistration content, Action<bool, string> check)
    {
        var items = content.Items;
        var factory = content.ItemFactory;
        IGameItem item(string name) => factory.Create(StockItem.Item(name));
        var placements = content.Results.Get(BuiltInFlows.GunModPlacements);
        var compactors = content.Results.Get(BuiltInFlows.MaterialCompactorKinds);
        using var db = item("double_barrel_shotgun");
        using var compactorItem = factory.Create(RecyclingContent.ScrapCompactorId);
        using var vest = item("armor_vest_edc");
        using var plate = item("armor_titan10");
        check(placements.VanillaSource != null && placements.VanillaSource.Placements.Count == 116,
            $"embedded vanilla gun_mod_placements loaded (got {placements.VanillaSource?.Placements.Count})");
        // All 3 new guns, 2 frames, 6 mods, 10 chips registered
        string[] expectedIds =
        {
            "double_barrel_shotgun", "decker_smg", "stinger_smg",
            "stinger_smg_frame", "decker_smg_frame",
            "scope_variable", "scope_compact", "sight_ar_reflex", "grip_express", "double_barrel_stock", "double_barrel_pistol_grip",
            "printer_chip_double_barrel_stock", "printer_chip_double_barrel_pistol_grip", "printer_chip_grip_express",
            "printer_chip_scope_compact", "printer_chip_scope_variable", "printer_chip_sight_ar_reflex",
            "printer_chip_barrel", "printer_chip_stinger_smg_frame", "printer_chip_decker_smg_frame",
            "printer_chip_double_barrel_shotgun"
        };
        foreach (string id in expectedIds)
            check(items.TryGet(StockItem.Item(id), out _), $"item registered: {id}");

        var stingerFrame = factory.Create(StockItem.Item("stinger_smg_frame"));
        var deckerFrame = factory.Create(StockItem.Item("decker_smg_frame"));
        check(stingerFrame.Shape.Grid.Width == 4 && stingerFrame.Shape.Grid.Height == 2 && stingerFrame.BaseUnitValue == 110, "stinger_smg_frame 4x2 val 110");
        check(deckerFrame.Shape.Grid.Width == 4 && deckerFrame.Shape.Grid.Height == 2 && deckerFrame.BaseUnitValue == 130, "decker_smg_frame 4x2 val 130");
        stingerFrame.Destroy();
        deckerFrame.Destroy();

        check(db.TryGet<IItemManufacturer>(out var dbMaker) && dbMaker.Id.Id == "spacer", "double_barrel_shotgun manufacturer spacer");
        check(db.Shape.Grid.Width == 7 && db.Shape.Grid.Height == 2 && db.BaseUnitValue == 100, "double_barrel_shotgun 7x2 val 100");
        // CNC-only chips (scope_variable, sight_ar_reflex)
        var programs = content.Results.Get(BuiltInFlows.PrintPrograms);
        var varProg = programs.First(p => p.Id.Id == "scope_variable");
        var arProg = programs.First(p => p.Id.Id == "sight_ar_reflex");
        check(!varProg.RequiresMetal && varProg.RequiresCnc && varProg.Materials.Any(m => m.ItemId.Id == "glass_cullet" && m.Count == 2),
            "scope_variable CNC-only using 2 glass_cullet");
        check(!arProg.RequiresMetal && arProg.RequiresCnc && arProg.Materials.Any(m => m.ItemId.Id == "glass_cullet" && m.Count == 1),
            "sight_ar_reflex CNC-only using 1 glass_cullet");

        check(compactors.Kinds.Count == 6, "6 vanilla compactor kinds");
        var organizerItem = factory.Create(RecyclingContent.PartsOrganizerId);
        check(organizerItem.Get<ShopSpriteReference>().Id.Id.EndsWith("/part_organizer", StringComparison.Ordinal), "parts_organizer singular sprite");
        check(!organizerItem.Categories.Contains(StockItem.Category("container")), "compactor lacks container category");
        check(items.Get(RecyclingContent.PartsOrganizerId).DefaultUnitValue == 300, "compactor base value 300");
        organizerItem.Destroy();

        var filamentItem = factory.Create(RecyclingContent.FilamentSpoolId);
        check(filamentItem.Get<ShopSpriteReference>().Id.Id.EndsWith("/fillament_spool", StringComparison.Ordinal), "filament_spool sprite typo matches upstream");
        check(filamentItem.Categories.Contains(StockItem.Category("gunsmith_supply")), "filament_spool carries gunsmith_supply");
        filamentItem.Destroy();

        check(compactorItem.Description.Contains("Scrap Metal", StringComparison.Ordinal) &&
              compactorItem.Description.Contains("20", StringComparison.Ordinal), "compactor description formatted");
        check(items.Get(RecyclingContent.GlassCulletId).DefaultUnitValue == 15, "glass_cullet value 15");
        var beerProg = content.Results.Get(BuiltInFlows.PrintPrograms)[new ResourceId("ps", "print_program", "empty_beer_bottle")];
        var wineProg = content.Results.Get(BuiltInFlows.PrintPrograms)[new ResourceId("ps", "print_program", "wine_bottle")];
        check(beerProg.Count == 7 && beerProg.Work == 16 && wineProg.Count == 3 && wineProg.Work == 24, "glass bottle chip definitions");

        // Static formatting helpers.
        check(GunModEditorState.StateTag(2, true) == "<color=#7a9d4a>[DRAW]</color>", "table draw tag is green uppercase");
        check(GunModEditorState.StateTag(1, true) == "<color=#7a9d4a>[FIT]</color>", "table fit tag is green uppercase");
        check(GunModEditorState.StateTag(0, true) == "<color=#be514c>[NO]</color>", "table blocked tag is red uppercase");
        check(GunModEditorState.StateTag(2, false) == "<color=#8397bb>[draw]</color>", "code draw tag is slate lowercase");
        check(GunModEditorState.StateTag(1, false) == "<color=#8397bb>[fit]</color>", "code fit tag is slate lowercase");
        check(GunModEditorState.StateTag(0, false) == "<color=#8397bb>[no]</color>", "code blocked tag is slate lowercase");

        foreach (var id in new[] { "armor_titan10", "armor_titan10l", "armor_titan10h", "armor_titan10s", "armor_titan9", "armor_vest_edc" })
        {
            using var piece = item(id);
            check(piece.TryGet<IArmorCondition>(out var cond) && cond.Capacity > 0, id + " instantiates with ArmorCondition");
        }

        check(ReadTooltip(vest).Contains("Plate: none", StringComparison.Ordinal), "empty vest tooltip shows missing plate line");
        check(vest.TryGet<IItemManufacturer>(out var mfg) && mfg.DisplayColor == "#be514c", "armor_vest_edc carries armada manufacturer color #be514c");

        var plateTip = ReadTooltip(plate);
        check(plateTip.Contains("Accuracy: -5", StringComparison.Ordinal) && plateTip.Contains("Dodge: -5", StringComparison.Ordinal),
            "armor tooltip renders accuracy and dodge even when Mitigation is 0");

        // Confirm en.csv and zh-CN.csv carry all 24 fallback keys when running inside the repository tree.
        var root = FindRepoRoot(AppContext.BaseDirectory);
        if (root != null)
        {
            string[] keys =
            {
                "component/armor_condition:plate_label", "component/armor_condition:efficiency", "component/armor_condition:mitigation",
                "component/armor_condition:protection", "component/armor_condition:resilience", "component/armor_condition:accuracy",
                "component/armor_condition:dodge", "component/armor_condition:label", "component/armor_condition:plate",
                "component/armor_condition:plate_none", "manufacturer/armada:name",
                "item/armor_titan10:name", "item/armor_titan10:description",
                "item/armor_titan10l:name", "item/armor_titan10l:description",
                "item/armor_titan10h:name", "item/armor_titan10h:description",
                "item/armor_titan10s:name", "item/armor_titan10s:description",
                "item/armor_titan9:name", "item/armor_titan9:description",
                "item/armor_vest_edc:name", "item/armor_vest_edc:description", "item/armor_vest_edc:flavor"
            };
            foreach (var file in new[] { "en.csv", "zh-CN.csv" })
            {
                var text = File.ReadAllText(Path.Combine(root, "assets", "i18n", file));
                foreach (var key in keys)
                    check(text.Contains(key + ",", StringComparison.Ordinal), file + " contains " + key);
            }
        }

    }

    private static string FindRepoRoot(string path)
    {
        for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "assets/i18n/en.csv"))) return dir.FullName;
        throw new DirectoryNotFoundException("Unable to locate the translation catalog.");
    }

    private sealed class ListWriter : List<ItemInfoEntry>, IItemInfoWriter { }

    private static string ReadTooltip(IGameItem item)
    {
        var writer = new ListWriter();
        var ctx = new ItemInfoContext(item, ItemInfoView.Details);
        foreach (var prov in item.Components.Contracts.Select(p => p.Value).OfType<IItemInfoProvider>().Distinct())
            prov.WriteInfo(in ctx, writer);
        return string.Join("\n", writer.Select(e => e.Text));
    }
}
