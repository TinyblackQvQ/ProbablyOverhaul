using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

internal static class AquaticProviderChecks
{
    private static readonly ResourceId Eel = ResourceId.Parse("ps::item/eel");

    private sealed class Resident : IAquaticStock, IAquaticHarvestTraits
    {
        public bool UsesStandardRemediation { get; set; }
        public bool PelletProof { get; set; }
        public int Treatments, StaleTreatments;
        public float StandardLoad;
        public bool Dead { get; private set; }
        public FishForm Form => FishForm.Fish;
        public AquaticWaterLoad WaterLoad => new(0, 3, 20);
        public int GeneratedPower => 0;
        public ResourceId Species => Eel;
        public StockHabitat Habitat => StockHabitat.Water;
        public float Weight => 200;
        public int Age => 1;
        public bool Female => false;
        public void Kill() => Dead = true;
        public IEnumerable<IGameItem> CreateCuts(IItemFactory factory) => Array.Empty<IGameItem>();
        public void OnPowerLoss() { }
        public void ApplyWaterConditions(float waterRatio, float wastePercent, bool powered) { }
        public void TreatWater(GameLiquid sample, Func<Chemical, Chemical, int, int> convert, bool powered, int capacity)
        {
            Treatments++;
            convert(sample.Catalog.Get(RasWaterCycle.WasteId), sample.Catalog.Get(RasWaterCycle.WaterId), 100);
        }
    }

    private sealed class Info : IItemInfoWriter
    {
        public readonly List<string> Lines = new();
        public void Add(ItemInfoEntry entry) => Lines.Add(entry.Text);
    }

    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnPostRegister(AgricultureFlows.FishSpecies, w =>
            w.Edit(w.Get(Eel).TankTreatHandler).RegAfter((ref FunctionCall<FishTankTreatmentContext, ValueTuple> call) =>
            {
                if (call.Arguments.Stock.Owner.Get<IAquaticStock>() is Resident resident) resident.StaleTreatments++;
            }));
        plan.OnPostRegister(BuiltInFlows.Items, w =>
        {
            w.Items.Get(Eel).Extend(b =>
            {
                var resident = new Resident();
                b.Set<IHarvestableStock>(resident);
                b.Set<IAquaticStock>(resident);
            });
            var tank = (RasDefinition)w.Items.Get(RasRules.RasId);
            w.Edit(tank.TreatWaterHandler).RegAfter((ref FunctionCall<RasTreatmentContext, float> call) =>
            {
                if (call.Arguments.Residents == null) return;
                foreach (var item in call.Arguments.Residents)
                    if (item.TryGet<IAquaticStock>(out var stock) && stock is Resident resident)
                        resident.StandardLoad = call.Arguments.RemediationMl;
            });
        });
    }

    internal static void Run(ContentRegistration content)
    {
        using var item = content.ItemFactory.Create(Eel);
        var resident = (Resident)item.Get<IAquaticStock>();
        var stock = item.Get<FishStock>();
        stock.State.Eaten = stock.State.PelletKcal = 100;
        content.Texts.ForSource("ps").Register(content.Texts.Locale, new Dictionary<string,string>
        {
            ["tooltip/aquaculture:trait_pellet_proof"] = "audit trait",
            ["tooltip/aquaculture:pellet_share_trash"] = "audit penalty {0}",
            ["tooltip/aquaculture:pellet_share"] = "audit share {0}"
        });
        foreach (bool immune in new[] { true, false })
        {
            resident.PelletProof = immune;
            var info = new Info();
            ItemInformation.Write(item, ItemInfoView.Details, info);
            if (info.Lines.Contains("audit trait") != immune ||
                info.Lines.Any(line => line?.Contains("audit penalty") == true) == immune ||
                info.Lines.Any(line => line?.Contains("audit share") == true) != immune)
                throw new InvalidOperationException("The fish details ignored the installed harvest's pellet tolerance.");
        }

        using var ras = content.ItemFactory.Create(RasRules.RasId);
        using var tank = content.ItemFactory.Create("ps::item/ras_water_tank");
        var liquid = tank.Get<ILiquidContainer>();
        var waste = content.Chemicals.Get(RasWaterCycle.WasteId);
        liquid.SetAmount(content.Chemicals.Get(RasWaterCycle.WaterId), 100_000);
        liquid.SetAmount(waste, 500);
        if (!ras.Get<IRasMachine>().TryPutItem(tank,1) || !ras.Get<IAquaticHabitat>().Enclosure.TryPlace(item))
            throw new InvalidOperationException("Cannot stock the tank for the resident's water treatment.");
        var processor = ras.Get<IItemProcessor>();
        processor.ProcessOnce(ItemProcessTrigger.Overnight);
        if (resident.StandardLoad != 0 || resident.Treatments != 1 || resident.StaleTreatments != 0 || liquid.Contents.GetAmount(waste) != 400)
            throw new InvalidOperationException("Resident-specific treatment was skipped, duplicated or combined with unwanted ordinary remediation.");
        resident.UsesStandardRemediation = true;
        processor.ProcessOnce(ItemProcessTrigger.Overnight);
        if (resident.StandardLoad != resident.WaterLoad.RemediationMl || resident.Treatments != 2 ||
            resident.StaleTreatments != 0 || liquid.Contents.GetAmount(waste) != 300)
            throw new InvalidOperationException("An independent resident cannot combine ordinary and custom water treatment.");
        resident.Kill();
        processor.ProcessOnce(ItemProcessTrigger.Overnight);
        if (resident.StandardLoad != 0 || resident.Treatments != 2 || resident.StaleTreatments != 0)
            throw new InvalidOperationException("A dead resident continued purifying the water.");
    }
}
