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
    public static readonly HeldItemEffect DoubledOutput = new();
    public static readonly HeldItemEffect HasStoredEnergy = new();
    public static readonly PlayerPropertyKey<bool> OffGrid = new("ps::player_property/off_grid");
    internal static readonly ResourceId Reactor = StockItem.Item("makeshift_reactor");

    public static bool HasDoubledOutput(ShopSession shop) =>
        shop?.Player.HeldItems.Count(DoubledOutput) > 0;

    public static long AvailableStoredEnergy(ShopSession shop)
    {
        if (shop == null || shop.Player.HeldItems.Count(HasStoredEnergy) == 0) return 0;
        long total = 0;
        foreach (var item in shop.OwnedItems())
        {
            if (item.TryGet<IStoredElectricityProvider>(out var provider) && provider.StoredEnergy > 0)
                total = total > long.MaxValue - provider.StoredEnergy ? long.MaxValue : total + provider.StoredEnergy;
        }
        return total;
    }

    public static long DrawStoredEnergy(ShopSession shop, long amount)
    {
        if (shop == null || amount <= 0 || shop.Player.HeldItems.Count(HasStoredEnergy) == 0) return 0;
        long remaining = amount;
        foreach (var item in shop.OwnedItems())
        {
            if (remaining <= 0) break;
            if (!item.TryGet<IStoredElectricityProvider>(out var provider) || provider.StoredEnergy <= 0) continue;
            int request = (int)Math.Min(int.MaxValue, remaining);
            remaining -= provider.DrawStoredEnergy(request);
        }
        return amount - remaining;
    }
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
            var texts = new Dictionary<string, TextRef>(StringComparer.Ordinal);
            void Bind(string field, string fallback = null) =>
                texts[field] = fallback == null ? w.Texts.Bind(id, field) : w.Texts.ForSource(id.Source).Bind(id, field, fallback);
            Bind("integrity");
            Bind("decay");
            Bind("upgrades");
            Bind("charge");
            Bind("no_power");
            Bind("critical");
            Bind("points", "Upgrade points: {0}");
            Bind("energy", "Stored charge: {0}/{1} kJ");
            Bind("generation", "Stored charge gain per night: {0} kJ");
            Bind("junk_loss", "Maximum integrity lost per junk repair: {0}");
            Bind("unlock_rule", "A node unlocks once a connected node is fully upgraded.");
            Bind("node_integrity", "Integrity {0}");
            Bind("node_integrity_desc", "Each level lowers the integrity loss per night by {0}.");
            Bind("node_charge", "Charge {0}");
            Bind("node_charge_desc", "Charges adjacent batteries and machines by {0} more each night.");
            Bind("node_generation", "Generation {0}");
            Bind("node_generation_desc", "Each level raises the stored charge gain per night by {0} kJ.");
            Bind("node_junk", "Junk Repair");
            Bind("node_junk_desc", "Each level lowers the maximum integrity lost per junk repair by {0}.");
            Bind("node_power", "Industrial Power");
            Bind("node_power_desc", "The Recharger and PowerBloc charge {0}% quicker.");
            var electronics = w.Items.Get(StockItem.Item("common_electronic"));
            var def = new ItemDefinition(id, ShapeGrid.Rectangle(5, 3), b =>
            {
                var reactor = new LocalReactor(electronics, texts);
                b.Add<ILocalReactor>(reactor);
                b.Add<IStoredElectricityProvider>(reactor);
                b.Add<IReactorIntegrity>(reactor);
                b.Add<INightPowerGenerator>(reactor);
                b.Add<IEarlyItemProcessor>(reactor);
                b.Add<IItemDropTarget>(reactor);
                b.Add<IItemInfoProvider>(reactor);
            });
            Register(w, def, "Makeshift Reactor", 0, "reactor", "machine", "protected_property");
            w.SetWindowBuilder(def.Id, Unity.ReactorUpgradeWindow.Bind(texts));
            Toolbox.Register(w);
            HopperContent.Register(w);
            StorageCoordinator.Register(w);
            MirageProjector.Register(w);
        });
    }
    internal static void OfferReactor(ShopSession shop, ItemDefinition reactor)
    {
        if (shop.Get<ShopNightServices>().UsesLocalPower && shop.Player.HeldItems.Count(reactor) == 0)
            shop.OfferCounterItem(reactor.Id, item => ((IItemValueOverride)item).CustomUnitValue = 150);
    }
    internal static void OfferPair(ShopSession shop)
    {
        shop.OfferCounterItem(HopperContent.Intake);
        shop.OfferCounterItem(HopperContent.Outlet);
    }

    internal static void ReturnProduct(IGameItem device, ShopSession shop, IGameItem product)
    {
        if (InventoryRegion.Of(device).TryPlace(product)) return;
        shop.RestoreItem(product);
    }
}
