using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Registers the programmable 3D printer chip policy, per-registration program catalog, and item (ps::item/programmable_printer_chip).</summary>
public static class ProgrammablePrintChipContent
{
    public static readonly ResourceId ItemId = StockItem.Item("programmable_printer_chip");
    public static int BaseUnitValue { get; } = 400;

    public static void Configure(RegistrationPlan plan)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));
        plan.OnRegister(BuiltInFlows.ProgrammableChipPolicies, static writer =>
            writer.Register(new ProgrammableChipPolicyDefinition(ProgrammableChipPolicyDefinition.DefaultId)));

        ProgrammableChipCatalog publishedCatalog = null;
        ProgrammableChipTexts sharedTexts = null;

        plan.OnRegister(BuiltInFlows.Items, writer =>
        {
            sharedTexts = new ProgrammableChipTexts(writer.Texts.ForSource(ItemId.Source), ItemId);
            var art = new ShopSpriteReference("Items/items_tool", "programmable_printer_chip");
            var def = new ItemDefinition(ItemId, ShapeGrid.Rectangle(3, 1), b =>
            {
                b.Add<ShopSpriteReference>(art);
                var chip = new ProgrammablePrintChip(() => publishedCatalog, sharedTexts);
                b.Add<ProgrammablePrintChip>(chip);
                b.Add<IProgrammablePrintChip>(chip);
                b.Add<IPrintProgram>(chip);
                b.Add<IItemTargetTool>(chip);
                b.Add<IItemDropSource>(chip);
            })
            {
                DefaultName = "Programmable 3D Printer Chip",
                DefaultUnitValue = BaseUnitValue,
                DefaultDescription = "A blank 3D Printer Chip with a memory. Use it on another 3D Printer Chip to scan its recipe, then activate this to select a recipe."
            };
            writer.Register(def);
            writer.SetWindowBuilder(ItemId, Unity.ProgrammablePrintChipWindow.Bind());
        });

        plan.OnPostRegister(BuiltInFlows.Items, writer =>
        {
            var labels = new ResourceId(ResourceId.VanillaSource, "label", "printer");
            var texts = writer.Texts.ForSource(ResourceId.VanillaSource);
            var fields = new Dictionary<string, TextRef>();
            TextRef Text(string field, string fallback)
            {
                if (!fields.TryGetValue(field, out var result))
                    fields[field] = result = texts.Bind(labels, field, fallback);
                return result;
            }
            PrintMaterial ResolveMaterial(PrintMaterialSpec spec)
            {
                string fallback = writer.Items.TryGet(spec.ItemId, out var matDef) ? matDef.DefaultName : spec.ItemId.Id;
                return new PrintMaterial(spec.ItemId, spec.Count, writer.Texts.ForSource(spec.ItemId.Source).Bind(spec.ItemId, "name", fallback), spec.CountedInUses);
            }

            var entries = new Dictionary<ResourceId, ProgrammableChipCatalog.Entry>();
            foreach (var programDef in writer.Results.Get(BuiltInFlows.PrintPrograms))
            {
                var resolved = new PrintMaterial[programDef.Materials.Count];
                for (int i = 0; i < resolved.Length; i++) resolved[i] = ResolveMaterial(programDef.Materials[i]);
                var stockProgram = new StockPrintProgram(programDef, Text, resolved);
                string fallbackName = writer.Items.TryGet(programDef.ChipItemId, out var chipDef) && !string.IsNullOrEmpty(chipDef.DefaultName)
                    ? chipDef.DefaultName
                    : programDef.ChipName;
                var nameRef = writer.Texts.ForSource(programDef.ChipItemId.Source).Bind(programDef.ChipItemId, "name", fallbackName);
                entries[programDef.ChipItemId] = new ProgrammableChipCatalog.Entry(programDef.ChipItemId, stockProgram, nameRef, programDef.Scannable);
            }
            var policies = writer.Results.Get(BuiltInFlows.ProgrammableChipPolicies);
            Func<IGameItem, IGameItem, bool> canScan = policies.TryGet(ProgrammableChipPolicyDefinition.DefaultId, out var policy)
                ? policy.CanScanTarget.Value
                : static (_, _) => true;
            publishedCatalog = new ProgrammableChipCatalog(entries, canScan);
        });
    }
}
