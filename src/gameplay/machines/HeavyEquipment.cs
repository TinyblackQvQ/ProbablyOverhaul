using ProbablyOverhaul.NewGame;
using System.Collections.Generic;
using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Machines;

/// <summary>Equipment which can supply an off-grid store advertises the effect while operational.</summary>
public static class LocalPower
{
    public static readonly HeldItemEffect Supplying = new();
    public static readonly PlayerPropertyKey<bool> OffGrid = new("ps::player_property/off_grid");
    internal static readonly ResourceId Reactor = StockItem.Item("makeshift_reactor");
}

internal static class HeavyEquipment
{
    internal static ShopSpriteReference Sprite(string name) => new(new ResourceId("ps", "sprite", "equipment/" + name));
    internal static void Register(ItemWriter w, ItemDefinition definition, string label, int price, string sprite, params string[] categories)
    {
        definition.DefaultUnitValue = price;
        definition.DefaultName = label;
        Sprite(sprite).Bind(definition);
        foreach (var category in categories) definition.AddCategory(w.Categories.Get(StockItem.Category(category)));
        w.Register(definition);
    }
    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.MachineManuals, MachineInstructions.RegisterVanillaManuals);
        plan.OnPostRegister(BuiltInFlows.Items, MachineInstructions.Register);
        plan.OnRegister(BuiltInFlows.NightServices, w =>
        {
            w.Edit(w.Shop.TryRouteOverflow).RegBefore(static (ref FunctionCall<(ShopGrid Grid, IGameItem Item), bool> call) =>
            {
                var (grid, item) = call.Arguments;
                if (HopperRoutes.Of(grid.Session)?.TryOverflow(grid.InventoryRegion, item) == true) call.Return(true);
            });
            w.Edit(w.Shop.Night.Early).RegBefore(static (ref FunctionCall<(ShopSession Shop, IReadOnlyList<IGameItem> Items), ValueTuple> call) =>
                call.Arguments.Shop.Get<ProjectorDisplay>().SetBonus(0));
            w.OnShopCreated(shop =>
            {
                shop.Set(new ProjectorDisplay(shop));
                shop.Set(new HopperRoutes(shop));
                shop.Events.Subscribe<CompletedNightPhase>(step =>
                {
                    if (shop.TryGet<HopperRoutes>(out var routes)) routes.RunWindow((int)step.Phase + 1);
                });
            });
        });
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            var id = LocalPower.Reactor;
            var texts = Array.ConvertAll(new[] { "integrity", "decay", "upgrades", "charge", "no_power", "critical" },
                field => w.Texts.Bind(id, field));
            var electronics = w.Items.Get(StockItem.Item("common_electronic"));
            var def = new ItemDefinition(id, ShapeGrid.Rectangle(5, 3), b =>
            {
                var reactor = new LocalReactor(electronics, texts);
                b.Add<IReactorIntegrity>(reactor);
                b.Add<INightPowerGenerator>(reactor);
                b.Add<IEarlyItemProcessor>(reactor);
                b.Add<IItemDropTarget>(reactor);
                b.Add<IItemInfoProvider>(reactor);
            });
            Register(w, def, "Makeshift Reactor", 0, "reactor", "machine", "protected_property");
            Toolbox.Register(w);
            HopperContent.Register(w);
            StorageCoordinator.Register(w);
            MirageProjector.Register(w);
        });
    }
    internal static void OfferReactor(ShopSession shop, ItemDefinition reactor)
    {
        if (shop.Get<ShopNightServices>().UsesLocalPower && shop.Player.HeldItems.Count(reactor) == 0)
            ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(reactor.Id, item => ((IItemValueOverride)item).CustomUnitValue = 150);
    }
    internal static void OfferPair(ShopSession shop)
    {
        ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(HopperContent.Intake);
        ICustomerStock.Find(shop.CurrentVisit)?.TryOffer(HopperContent.Outlet);
    }

    internal static void ReturnProduct(IGameItem device, ShopSession shop, IGameItem product)
    {
        if (InventoryRegion.Of(device).TryPlace(product)) return;
        shop.RestoreItem(product);
    }
}

internal sealed class LocalReactor : ItemComponent, IReactorIntegrity, INightPowerGenerator, IEarlyItemProcessor,
    IItemDropTarget, IItemInfoProvider, IItemStateComponent
{
    private static readonly ResourceId waste = StockItem.Item("nuclear_waste");
    private static readonly ResourceId ending = new("ps", "ending", "reactor");
    private readonly ItemDefinition electronics;
    private readonly TextRef[] text;
    private int health = 100, capacity = 100, upgrades, wasteProgress;
    private string[] readings;
    private long revision = -1;
    public ItemDropHandlers OnDropItem { get; }
    internal LocalReactor(ItemDefinition electronics, TextRef[] text)
    {
        this.electronics = electronics;
        this.text = text;
        OnDropItem = new ItemDropHandlers(this, Upgrade, CanUpgrade);
    }
    private int Decay => 18 - upgrades;
    private int Charge => Math.Min(4, 1 + upgrades / 5);
    protected override void OnCreated() => UpdateState();
    private void UpdateState()
    {
        readings = null;
        LocalPower.Supplying.SetActive(Owner, health > 25);
        MarkDataChanged();
    }
    private bool CanUpgrade(IGameItem material) => upgrades < 18 && material.Definition == electronics;
    private bool Upgrade(IGameItem material)
    {
        if (!CanUpgrade(material)) return false;
        upgrades++;
        UpgradeMaterial.Consume(material);
        UpdateState();
        ItemSound.Play(Owner,GameAudio.Ratchet);
        return true;
    }
    public bool CanRepair(int restored, int lost) => restored > 0 && lost >= 0 && health < capacity;
    public bool TryRepair(int restored, int lost)
    {
        if (!CanRepair(restored, lost)) return false;
        capacity = Math.Max(0, capacity - lost);
        health = (int)Math.Min(capacity, (long)health + restored);
        UpdateState();
        return true;
    }
    public void SettleNightPower()
    {
        var shop = ChargingEquipment.ShopOf(Owner);
        if (shop == null) return;
        int lost = Math.Min(health, Decay);
        health -= lost;
        wasteProgress += lost;
        UpdateState();
        if (wasteProgress >= 160)
        {
            wasteProgress -= 160;
            HeavyEquipment.ReturnProduct(Owner, shop, shop.ItemFactory.Create(waste));
        }
        if (health == 0) shop.Get<RunOutcome>().FinishRun(ending);
        else
        {
            if (health <= 25) shop.Get<ShopNightServices>().AddNightReportLine(text[4]);
            if (health <= Decay) shop.Get<ShopNightServices>().AddNightReportLine(text[5]);
        }
    }
    public void ProcessEarly(ItemProcessTrigger trigger)
    {
        if (trigger == ItemProcessTrigger.Overnight && health > 25) PowerCharging.ChargeAdjacent(Owner, Charge);
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (readings == null || revision != text[0].Revision)
        {
            revision = text[0].Revision;
            readings = new[] { text[0].Format(health, capacity), text[1].Format(Decay), text[2].Format(upgrades, 18), text[3].Format(Charge) };
        }
        foreach (string line in readings) output.Add(new ItemInfoEntry(line));
        if (health <= 25) output.Add(new ItemInfoEntry(text[4].Value));
        if (health <= Decay && Decay > 0) output.Add(new ItemInfoEntry(text[5].Value));
    }
    public string StateKey => "probablystolen::component/local_reactor";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["health"] = health, ["capacity"] = capacity, ["upgrades"] = upgrades, ["waste"] = wasteProgress };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["health"]?.Type != JTokenType.Integer || data["capacity"]?.Type != JTokenType.Integer ||
            data["upgrades"]?.Type != JTokenType.Integer || data["waste"]?.Type != JTokenType.Integer)
            throw new ArgumentException("Invalid reactor state.");
        int cap = (int)data["capacity"], hp = (int)data["health"], mods = (int)data["upgrades"], progress = (int)data["waste"];
        if ((uint)cap > 100 || hp < 0 || hp > cap || (uint)mods > 18 || (uint)progress >= 160) throw new ArgumentException("Invalid reactor state.");
        capacity = cap; health = hp; upgrades = mods; wasteProgress = progress;
        UpdateState();
    }
}
