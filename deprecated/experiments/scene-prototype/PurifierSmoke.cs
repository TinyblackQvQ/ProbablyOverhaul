using System;
using System.Linq;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using UnityEngine;
using NativeItem = global::GameItem;

namespace ProbablyOverhaul.Integration;

internal static class PurifierSmoke
{
    internal static readonly bool Requested = Array.IndexOf(Environment.GetCommandLineArgs(), "-po-purifier-check") >= 0;

    internal static void Check(UnitySceneApplication app, ShopSession shop)
    {
        var items = app.Content.Items;
        Require(VanillaItemCatalog.TryResolve(items, PurifierRules.PurifierId, out var ported) &&
            ported.FrameworkDefinition is PurifierDefinition && ported.NativeId == null, "published definition wins the shared ID");
        Require(!DirectoryMaster.Has<NativeItem>(PurifierUpdateDirectory.ProbeId), "fixture ID must be unused");
        var directory = app.gameObject.AddComponent<PurifierUpdateDirectory>();
        var updateId = new ResourceId("ps", "item", PurifierUpdateDirectory.ProbeId);
        try
        {
            var nativeIds = VanillaItemCatalog.GetNativeIdentifiers();
            bool found = VanillaItemCatalog.TryResolve(items, updateId, out var fallback);
            Require(nativeIds.Contains(updateId.Id) && nativeIds.Contains(PurifierRules.PurifierId.Id) &&
                !items.TryGet(updateId, out _) && found &&
                fallback.FrameworkDefinition == null && fallback.NativeId == updateId.Id, "discover the new native-only ID");
            Require(!VanillaItemCatalog.TryResolve(items, new ResourceId("other", "item", updateId.Id), out _) &&
                !VanillaItemCatalog.TryResolve(items, ResourceId.Parse("ps::item/po_absent_purifier"), out _), "absent IDs stay absent");
            // Resolve first, then replace: the native directory remains authoritative for this ID.
            Require(directory.ReplaceFactory() && directory.Creations == 0, "discovery and Set must not instantiate machines");
            var original = DirectoryMaster.Item("water_purifier");
            try
            {
                var baseline = RunNative(original);
                var current = RunFramework(app, shop, ported.FrameworkDefinition, original.shape);
                Require(baseline == current, $"framework cycle {current} differs from native {baseline}");
                var native = fallback.CreateNative();
                try
                {
                    Require(native.identifier == updateId.Id && native.uniqueId != 0 && native.contentWindow != null &&
                        directory.Creations == 1 && directory.UsedReplacement && GeneralHelper.IsItemOwned(native), "new factory produces a fully initialized machine");
                    Require(RunNative(native) == baseline, "new native ID retains the original window, slots, and cycle");
                }
                finally { native.Destroy(); }
                Debug.Log($"[PO.Purifier] A/B original, framework and unported Add/Set: removed={current.removed}, charge={current.charge}, water={current.water}, organic={current.organic}, mineral={current.mineral}. Native catalog={nativeIds.Count}, probe factory calls={directory.Creations}.");
            }
            finally { original.Destroy(); }
        }
        finally { directory.Remove(PurifierUpdateDirectory.ProbeId); }
    }

    private static (int removed, int charge, int water, int organic, int mineral) RunNative(NativeItem machine)
    {
        var charge = DirectoryMaster.Item("energy_credit");
        NativeItem bottle = null;
        try
        {
            bottle = DirectoryMaster.Item("ras_water_tank");
            void Set(string id, int amount) => bottle.ModifyTag(Liquid.GetCurrentPartFromId(id), state => state.Enable().SetInt(amount));
            int Amount(string id) => bottle.GetTagReadonly(Liquid.GetCurrentPartFromId(id)).GetInt();
            Set("water", 985000);
            Set("organic_waste", 7000);
            Set("mineral", 8000);
            var batterySlot = MachineHelper.GetBatterySlot(machine);
            var bottleSlot = (GameSlotInventory)MachineHelper.GetSlot(machine, 2);
            GraphUtils.TryAcceptAll(batterySlot, charge);
            GraphUtils.TryAcceptAll(bottleSlot, bottle);
            Require(batterySlot.childItem == charge && bottleSlot.childItem == bottle && machine.spritePath == "purifier_w", "insert into native slots and switch sprite");
            machine.onCycleEndSlotItemFunc(machine, machine.parentInventory, machine.GetIncompleteSlotInInventory());
            var result = (machine.GetTagReadonly(MachinePurifier.TOTAL_CONTAMINANT_REMOVED_TAG).GetInt(),
                charge.GetTagReadonly(PowerHelper.POWER_SOURCE_ITEM_ENERGY).GetInt(), Amount("water"), Amount("organic_waste"), Amount("mineral"));
            Require(bottleSlot.Expel(bottle) && machine.spritePath == "purifier", "eject native bottle and restore sprite");
            return result;
        }
        finally { bottle?.Destroy(); charge.Destroy(); }
    }

    private static (int removed, int charge, int water, int organic, int mineral) RunFramework(
        UnitySceneApplication app, ShopSession shop, ItemDefinition definition, GridShape nativeShape)
    {
        var content = app.Content;
        using var item = content.ItemFactory.Create(definition);
        var shape = item.Components.Get<IItemShape>().Grid;
        Require(shape.Width == nativeShape.globalWidth && shape.Height == nativeShape.globalHeight, "match native footprint dimensions");
        for (int y = 0; y < shape.Height; y++)
            for (int x = 0; x < shape.Width; x++)
                Require(shape.Contains(x, y) == (nativeShape.Get(nativeShape.minX + x, nativeShape.minY + y) != 0), "match occupied cell");
        using var charge = content.ItemFactory.Create("ps::item/energy_credit");
        using var bottle = content.ItemFactory.Create("ps::item/ras_water_tank");
        var machine = item.Components.Get<IPurifierMachine>();
        var liquid = bottle.Components.Get<ILiquidContainer>();
        Chemical Substance(string id) => content.Chemicals.Get(new ResourceId("ps", "chemical", id));
        var water = Substance("water");
        var organic = Substance("organic_waste");
        var mineral = Substance("mineral");
        liquid.SetAmount(water, 985000);
        liquid.SetAmount(organic, 7000);
        liquid.SetAmount(mineral, 8000);
        Require(shop.Storage.Place(item, 0, 4) && machine.TryPutItem(charge, PurifierDefinition.BatteryIndex) &&
            machine.TryPutItem(bottle, PurifierDefinition.ContainerIndex), "place framework machine and inputs");
        shop.ProcessNightItems();
        return (machine.LastRemovedMicroliters, ((ItemPower)charge.Components.Get<IItemPower>()).Charge,
            liquid.Contents.GetAmount(water), liquid.Contents.GetAmount(organic), liquid.Contents.GetAmount(mineral));
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}

// A game-update fixture registered only through the real native Add/Set entry points.
public sealed class PurifierUpdateDirectory : ItemDirectory
{
    internal const string ProbeId = "po_update_probe_purifier";
    internal int Creations { get; private set; }
    internal bool UsedReplacement { get; private set; }
    protected override void InitDirectory() => Add(ProbeId, () => Build(false));
    internal bool ReplaceFactory() => Set(ProbeId, () => Build(true));
    private NativeItem Build(bool replacement)
    {
        Creations++;
        UsedReplacement = replacement;
        return MachinePurifier.WaterPurifier();
    }
}
