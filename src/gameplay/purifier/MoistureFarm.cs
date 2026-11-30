using System;
using System.Collections.Generic;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Machines;

internal sealed class MoistureFarm : ProcessingWorkstation
{
    private const int Bottle = 36, Note = 37;
    private static readonly Resources.ResourceId NoteId = StockItem.Item("postit");
    private static readonly ShopSpriteReference Dry = StockItem.Art("moisture_farm"), Collecting = StockItem.Art("moisture_farm", "collecting");
    private readonly TextRef output;
    private int sharing = 1;
    private MoistureFarm(WorkstationDefinition def, ItemBuilder b, TextRef output)
        : base(def, b.Factory, Note + 1, Accepts, output, output, true, Modules) => this.output = output;

    private static bool Accepts(IGameItem item, int index) => index switch
    {
        0 => item.TryGet<IItemPower>(out _),
        Bottle => item.TryGet<ILiquidContainer>(out _) && item.TryGet<ILiquidCapacity>(out _),
        Note => item.Definition.Id.Equals(NoteId),
        _ => Modules.ContainsIndex(index) && item.TryGet<IMachineModule>(out _)
    };
    private ModuleStats Stats()
    {
        ModuleStats stats = default;
        foreach (var p in Storage.Contents)
            if (Modules.ContainsIndex(p.OriginIndex) && p.Item.TryGet<IMachineModule>(out var module)) stats += module.Contribution;
        return stats;
    }
    private static int Cost(ModuleStats stats) => (int)Math.Clamp(6 - 6L * stats.Efficiency / 100, 0, int.MaxValue);
    private int FreeSpace() => At(Bottle) is { } item ? (int)Math.Max(0, item.Get<ILiquidCapacity>().Microlitres - item.Get<ILiquidContainer>().Contents.Volume) : 0;
    private int OutputVolume(ModuleStats stats) => (int)Math.Clamp(Math.Round(850000d * (1 + stats.Performance / 100d) / (1 + (sharing - 1) * .25)), 0, int.MaxValue);

    // The normal overnight phase already owns this snapshot. Capture the eligible count before any collector draws power or fills its bottle.
    internal static void MeasureSharedAir(IReadOnlyList<IGameItem> items)
    {
        List<MoistureFarm> farms = null;
        int running = 0;
        foreach (var item in items)
            if (item.TryGet<MoistureFarm>(out var farm))
            {
                (farms ??= new()).Add(farm);
                if (farm.FreeSpace() > 0 && farm.Powered(Cost(farm.Stats()))) running++;
            }
        if (farms != null)
            foreach (var farm in farms) farm.sharing = Math.Max(1, running);
    }
    public override bool ProcessOnce(ItemProcessTrigger trigger)
    {
        if (Busy || FreeSpace() <= 0) return false;
        var stats = Stats();
        int cost = Cost(stats), amount = Math.Min(FreeSpace(), OutputVolume(stats));
        if (amount == 0 || !Powered(cost)) return false;
        int grade = (50L + stats.Quality) switch { < 0 => 5, < 50 => 4, < 100 => 3, < 150 => 2, < 200 => 1, _ => 0 };
        var bottle = At(Bottle);
        var liquid = bottle.Get<ILiquidContainer>();
        Busy = true;
        try
        {
            var portion = WaterStock.Sample(liquid.Contents.Catalog, amount, grade);
            int purity = WaterStock.Purity(portion);
            bool labeled = bottle.TryGet<IWaterQualityLabel>(out var label);
            long start = liquid.Contents.Volume;
            if (labeled && start > 0) purity = (int)((start * label.DisplayPurity + (long)amount * purity) / (start + amount));
            var wear = LiquidTransfer.FilterIncoming(bottle, portion);
            if (!liquid.SetContents(LiquidThermodynamics.Mix(liquid.Contents, portion), () => Draw(cost))) return false;
            wear?.Invoke();
            if (labeled) label.SetLabel(purity, false);
            ModuleAffixes.AfterRun(Storage, Modules);
            return true;
        }
        finally { Busy = false; }
    }
    private int infoVersion = -1, infoSharing;
    private ItemInfoEntry info;
    public override void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter writer)
    {
        int version = item.Components.InformationVersion;
        if (infoVersion != version || infoSharing != sharing || infoLanguage != output.Value)
        {
            infoLanguage = output.Value;
            info = new ItemInfoEntry(output.Format(OutputVolume(Stats()) / 1000, sharing));
            infoVersion = version;
            infoSharing = sharing;
        }
        writer.Add(info);
    }
    private string infoLanguage;
    internal static void Register(ItemWriter writer)
    {
        var id = StockItem.Item("moisture_farm");
        var texts = writer.Texts.ForSource(id.Source);
        var detail = texts.Bind(id, "collection_rate", "Collection: {0} mL per cycle ({1} sharing the air).");
        texts.Register("zh", new Dictionary<string,string> { [detail.LocalKey] = "每周期集水 {0} 毫升（共 {1} 台分享空气）。" });
        var def = new WorkstationDefinition(id, ShapeGrid.Rectangle(3, 3), (b,d) =>
        {
            var farm = new MoistureFarm(d,b,detail);
            farm.Bind(b, new(FarmPanel.Socket(0), null, FarmPanel.Battery, FarmPanel.Power),
                new(Modules, "mech_purifier_label_module"), new(FarmPanel.Socket(Bottle), "mech_purifier_label_container"),
                new(FarmPanel.Socket(Note), null, FarmPanel.Note, FarmPanel.NoteIcon));
            b.Add<MoistureFarm>(farm);
            b.Add<IItemSpriteVariant>(new FarmArtwork(_ => farm.At(0) != null && farm.At(Bottle) != null ? Collecting : Dry));
        }) { DefaultName = "Moisture Farm", DefaultUnitValue = 350 };
        Dry.Bind(def);
        foreach (string category in new[] { "machine", "container", "manufacture", "standard_machine" })
            def.AddCategory(writer.Categories.Get(StockItem.Category(category)));
        writer.Register(def); writer.SetWindowBuilder(id, ItemInventoryWindow.FromItem);
    }
}
