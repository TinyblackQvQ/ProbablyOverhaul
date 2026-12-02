using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

internal sealed class ModuleReadoutChecks : ContentMod
{
    private static readonly ResourceId mixed = ResourceId.Parse("readout::item/mixed");
    private static readonly ResourceId special = ResourceId.Parse("readout::item/special");
    internal ModuleReadoutChecks() : base("readout") { }
    private sealed class Universal : IMachineModule, ISharableComponent
    {
        public ModuleStats BaseStats => new(7, 0, 0);
        public ModuleStats Contribution => new(19, 0, 0);
    }
    private sealed class Treatment : IPurifierModule, IMachineModule, ISharableComponent
    {
        // This object also implements the generic contract, but neither definition binds it under that contract.
        public ModuleStats BaseStats => new(99, 0, 0);
        public ModuleStats Contribution => BaseStats;
        public int QualityBonus => 23;
        public int PerformanceBonus => 0;
    }
    private sealed class Rows : List<ItemInfoEntry>, IItemInfoWriter { }
    public override void ConfigureRegistration(RegistrationPlan plan) =>
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            var purifier = new Treatment();
            var universal = new Universal();
            w.Register(new ItemDefinition(special, ShapeGrid.SingleCell, b => b.Add<IPurifierModule>(purifier)));
            var item = new ItemDefinition(mixed, ShapeGrid.SingleCell, b =>
            {
                b.Add<IPurifierModule>(purifier);
                b.Add<IMachineModule>(universal);
            });
            item.WithModuleEffect(w);
            w.Register(item);
        });

    internal static void Verify(ContentRegistration content)
    {
        content.Texts.ForSource("ps").Register("en", new Dictionary<string,string> { ["tooltip/module:bullet"] = "{0}" });
        content.Texts.ForSource("readout").Register("en", new Dictionary<string,string> { ["item/mixed:module_effect"] = "External effect" });
        foreach (var id in new[] { special, mixed })
        {
            using var item = content.ItemFactory.Create(id);
            var rows = new Rows();
            ItemInformation.Write(item, ItemInfoView.Details, rows);
            if (rows.Count(r => r.Presentation == ModuleAffixText.Header) != 1 ||
                !rows.Any(r => r.Text.Contains(id.Equals(mixed) ? "+19%" : "+23%")) ||
                id.Equals(mixed) && !rows.Any(r => r.Text == "External effect"))
                throw new InvalidOperationException("Module readout for independently registered " + id);
        }
    }
}
