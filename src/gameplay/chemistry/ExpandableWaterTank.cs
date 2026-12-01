using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Chemistry;

internal sealed class ExpandableWaterTank : ItemComponent, ILiquidCapacity, IMaterialUpgradeTarget, IItemStateComponent, IItemStateReadComplete
{
    private const int Initial = 20_000_000, Maximum = 50_000_000;
    private static readonly Resources.ResourceId Scrap = StockItem.Item("scrap_metal");
    public int Microlitres { get; private set; } = Initial;
    private readonly LiquidPourTarget pour;
    private ExpandableWaterTank(LiquidPourTarget pour) => this.pour = pour;
    protected override void OnCreated() => pour.OnDropItem.Subscribe(UseMaterial);
    public ItemDropResult UseMaterial(IGameItem part, ItemDropPhase phase)
    {
        bool scrap = part.Definition.Id.Equals(Scrap);
        part.TryGet<IMetalMaterial>(out var ingot);
        if (!scrap && ingot == null) return ItemDropResult.Pass;
        if (Microlitres == Maximum || Owner.Components.Possession == null || !ReferenceEquals(Owner.Components.Possession, part.Components.Possession))
            return ItemDropResult.Reject;
        if (phase == ItemDropPhase.Preview) return ItemDropResult.Accept;
        int addition = scrap ? 2 : ingot.Purity switch
        { MetalPurity.Low => 4, MetalPurity.High => 8, MetalPurity.VeryHigh => 10, MetalPurity.Perfect => 14, _ => 6 };
        var price = (IItemValueOverride)Owner;
        long value = checked((price.CustomUnitValue ?? Owner.Definition.DefaultUnitValue) + part.UnitValue);
        Microlitres = Math.Min(Maximum, Microlitres + addition * 1_000_000);
        price.CustomUnitValue = value;
        UpgradeMaterial.Consume(part);
        ItemSound.Play(Owner,GameAudio.Ratchet);
        MarkDataChanged();
        return ItemDropResult.Accept;
    }
    public string StateKey => "ps::component/water_tank";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["capacity"] = Microlitres };
    public void ReadData(JObject data, int version)
    {
        int value = data.Value<int>("capacity");
        if (version != 1 || value < Initial || value > Maximum) throw new ArgumentException("Invalid tank capacity.");
        Microlitres = value;
        MarkDataChanged();
    }
    void IItemStateReadComplete.AfterRead()
    {
        if (Owner.Get<ILiquidContainer>().Contents.Volume > Microlitres) throw new ArgumentException("Tank contents exceed its capacity.");
    }
    internal static void Register(ItemWriter w, TextRef contents, TextRef label)
    {
        var water = w.Chemicals.Get(new Resources.ResourceId("ps","chemical","water"));
        var chemistry = w.Chemistry;
        StockItem.Define(w,"water_tank","Water Tank",350,StockItem.Art("water_tank"),4,4,b =>
        {
            var pour = new LiquidPourTarget();
            var tank = new ExpandableWaterTank(pour);
            b.Add<ILiquidCapacity>(tank);
            b.Add<IMaterialUpgradeTarget>(tank);
            b.Add<ILiquidPourTarget>(pour);
            b.Add<IItemDropTarget>(pour);
            new LiquidContainer(chemistry, maximumVolume: Maximum, contentsTitle: contents, labelTitle: label).Register(b);
            var mark = new WaterQualityLabel(water);
            b.Add<IWaterQualityLabel>(mark);
            b.Add<IWaterScanRecord>(mark);
        }, "household_good");
    }
}
