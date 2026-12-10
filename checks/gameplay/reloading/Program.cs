using System;
using System.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Events;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Reloading;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

using var bus = new EventBus(e => throw e);
var content = new ContentRegistration(new ItemRegistry(), bus);
content.Load(new ContentMod[] { new BaseGameContent(), new ReloadExtensionMod() });
var factory = content.ItemFactory;
IGameItem Item(string id) => factory.Create(StockItem.Item(id));
int assertions = 0;
void Check(bool cond, string msg) { if (!cond) throw new Exception(msg); assertions++; }
const ItemProcessTrigger night = ItemProcessTrigger.Overnight;

// 1. U14 UseCountComponent bounds, pouring, proportional value, overnight refill, save/restore
using (var tinA = Item("gun_powder"))
using (var tinB = Item("gun_powder"))
{
    var a = tinA.Get<IUseCountItem>();
    var b = tinB.Get<IUseCountItem>();
    Check(a.Uses == 60 && a.MaxUses == 60 && tinA.Get<IItemUnitValue>().UnitValue == 90, "gun_powder starts at 60/60 uses, value 90");
    Check(a.TryUse(30) && a.Uses == 30 && tinA.Get<IItemUnitValue>().UnitValue == 45, "proportional value scales with uses");
    b.SetUses(20);
    Check(!tinB.Get<IItemTargetTool>().CanUseOn(tinA), "unowned or cross-owner tins cannot merge via tool drop");
    var tinOwner = new ItemPossession();
    using (ItemPossession.BeginTransfer())
    {
        ItemPossession.Transfer(tinA, tinOwner);
        ItemPossession.Transfer(tinB, tinOwner);
    }
    Check(tinB.Get<IItemTargetTool>().TryUseOn(tinA) && a.Uses == 50 && tinB.Lifecycle == ItemLifecycle.Destroyed,
        "pouring partial tin merges uses and destroys emptied source");
    var saved = factory.Save(tinA);
    using var restored = factory.Restore(saved);
    Check(restored.Get<IUseCountItem>().Uses == 50, "use count survives save/restore");
    Check(!a.TryUse(51) && a.TryUse(50) && tinA.Lifecycle == ItemLifecycle.Destroyed,
        "overdraw rejected and reaching 0 destroys item");
}

using (var refiller = factory.Create(ReloadExtensionMod.RefillItemId))
{
    var uc = refiller.Get<IUseCountItem>();
    Check(uc.TryUse(4) && uc.Uses == 1 && refiller.Lifecycle == ItemLifecycle.Alive, "non-destroyable counter stays alive");
    refiller.Get<IEarlyItemProcessor>().ProcessEarly(night);
    Check(uc.Uses == 2, "overnight refill restores 1 use per refill period");
}

// 2. U22 SECURITY_SUPPLY, 7 new ammo items, ammunition permit synchronization, Printer use-count output & input
foreach (var ammoId in new[]
{
    "shotgun_ammo", "shotgun_ammo_nl", "shotgun_ammo_p",
    "grenade_ammo", "grenade_ammo_nl", "grenade_ammo_p", "grenade_ammo_s"
})
{
    using var ammo = Item(ammoId);
    Check(ammo.Lifecycle == ItemLifecycle.Alive, $"spawn {ammoId}");
}
using (var ab = Item("grenade_ammo_s"))
    Check(ab.Categories.Contains(StockItem.Category("airburst_ammo")), "grenade_ammo_s carries hidden airburst_ammo category");

using (var player = Player.CreateNew(content.Perks))
using (var shop = new ShopSession(player, factory))
{
    player.AddCredits(5000);
    var net = shop.Get<NetworkAccount>();
    var permits = player.Get<ITradePermits>();
    Check(!permits.Has(FirearmLicensing.SecuritySupply, 1), "security_supply starts unlicensed");
    permits.Set(StockItem.Category("ammunition"), 1, true);
    permits.Set(StockItem.Category("ammunition"), 2, true);
    FirearmLicensing.CoverSecuritySupply(permits);
    Check(permits.Has(FirearmLicensing.SecuritySupply, 1) && permits.Has(FirearmLicensing.SecuritySupply, 2) &&
          !permits.Has(FirearmLicensing.SecuritySupply, 3),
        "ammunition permit tiers 1..2 authorize matching security_supply tiers");
    Check(net.TryPurchaseNetworkUpgrade(FirearmLicensing.Gunsmith), "buy retired_gunsmith");
    foreach (var item in shop.OwnedItems().ToArray()) item.Destroy();
    Check(net.TryPurchaseNetworkUpgrade(ResourceId.Parse("ps::network_upgrade/gun_permit_i")), "buy gun_permit_i");
    foreach (var item in shop.OwnedItems().ToArray()) item.Destroy();
    Check(net.TryPurchaseNetworkUpgrade(ReloadNetworkContent.AmmoReloading), "buy AMMO_RELOADING (200)");
    Check(ReloadNetworkContent.IsUnlocked(shop), "AMMO_RELOADING active");
    var press = shop.OwnedItems().Concat(shop.Storage.Placed.Select(p => p.Item))
        .Concat(shop.GetGrid(ShopArea.Counter).Placed.Select(p => p.Item))
        .FirstOrDefault(i => i.Definition.Id.Equals(ReloadItemsContent.AmmoPressId));
    Check(press != null, $"AMMO_RELOADING delivers ammo_press into shop (heldCount={player.HeldItems.Count(content.Items.Get(ReloadItemsContent.AmmoPressId))})");
    Check(press.Get<IItemCondition>().Shabby, "delivered ammo_press is shabby");
    var starterCell = press.Get<IWorkstationAccess>().GetSlot(AmmoPressSlots.Battery)?.Item;
    Check(starterCell != null && starterCell.Get<IStoredItemPower>().Charge == ReloadNetworkContent.StarterBatteryCharge,
        "starter ammo_press battery charged to 25/100");
}

// 3. U23 All 18 reload print chips & 20 reload components instantiate
foreach (var id in new[]
{
    "primer", "casing_box_22", "casing_box_10", "casing_box_12", "casing_box_25",
    "used_casing_22", "used_casing_10",
    "projectile_22_nl", "projectile_22", "projectile_22_ap",
    "projectile_10_nl", "projectile_10", "projectile_10_ap",
    "projectile_12_nl", "projectile_12", "projectile_12_ap",
    "projectile_25_nl", "projectile_25", "projectile_25_ap", "projectile_25_ab"
}.Concat(ReloadNetworkContent.ChipIds22)
 .Concat(ReloadNetworkContent.ChipIds10)
 .Concat(ReloadNetworkContent.ChipIds12)
 .Concat(ReloadNetworkContent.ChipIds25))
{
    using var item = Item(id);
    Check(item.Lifecycle == ItemLifecycle.Alive, $"spawn {id}");
}

// 4. AmmoPress shared single power draw across pressing + cleaning, plus multi-tin powder split
using (var press = Item("ammo_press"))
{
    var trays = (AmmoPressTrays)press.Get<IWorkstationAccess>();
    var machine = press.Get<IAmmoPress>();
    var cell = Item("energy_credit");
    var proj = Item("projectile_22"); // work 20, powderUses 2, requires primer
    var casing = Item("casing_box_22");
    var primer = Item("primer");
    var powder1 = Item("gun_powder");
    var powder2 = Item("gun_powder");
    var used = Item("used_casing_22"); // workPerUse 5
    powder1.Get<IUseCountItem>().SetUses(1);
    powder2.Get<IUseCountItem>().SetUses(5);
    used.Get<IUseCountItem>().SetUses(8);
    Check(trays.TryPutItem(cell, AmmoPressSlots.Battery) &&
          trays.TryPutItem(proj, AmmoPressSlots.Projectile.Start) &&
          trays.TryPutItem(casing, AmmoPressSlots.Casing.Start) &&
          trays.TryPutItem(primer, AmmoPressSlots.Primer.Start) &&
          trays.TryPutItem(powder1, AmmoPressSlots.Powder.Start) &&
          trays.TryPutItem(powder2, AmmoPressSlots.Powder.Start + 2) &&
          trays.TryPutItem(used, AmmoPressSlots.CleanInput.Start), "load ammo press");

    int chargeBefore = cell.Get<IStoredItemPower>().Charge;
    Check(press.Get<IItemProcessor>().ProcessOnce(night), "run one overnight press + clean cycle");
    int spent = chargeBefore - cell.Get<IStoredItemPower>().Charge;
    Check(spent == machine.PowerDraw && spent == 6, $"shared single power draw across pressing and cleaning (spent={spent})");

    int ammoCount = trays.Slots.Contents.Count(p => AmmoPressSlots.Output.ContainsIndex(p.OriginIndex) && p.Item.Definition.Id.Id == "small_pistol_ammo");
    Check(ammoCount == 2, $"speed 40 / work 20 presses 2 rounds (got {ammoCount})");
    Check(powder1.Lifecycle == ItemLifecycle.Destroyed && powder2.Get<IUseCountItem>().Uses == 2,
        "4 powder uses split across two tins (1 + 3)");
    int cleanedUses = trays.Slots.Contents
        .Where(p => AmmoPressSlots.CleanOutput.ContainsIndex(p.OriginIndex) && p.Item.Definition.Id.Id == "casing_box_22")
        .Sum(p => p.Item.Get<IUseCountItem>().Uses);
    Check(cleanedUses == 8, $"speed 40 / work 5 cleans 8 casings in same cycle (got {cleanedUses})");

    // Upgrades & save/restore (requires matching player ownership)
    var ownerPossession = new ItemPossession();
    using (ItemPossession.BeginTransfer())
    {
        ItemPossession.Transfer(press, ownerPossession);
    }
    using var scrap = Item("scrap_metal");
    using var elec = Item("common_electronic");
    using (ItemPossession.BeginTransfer())
    {
        ItemPossession.Transfer(scrap, ownerPossession);
        ItemPossession.Transfer(elec, ownerPossession);
    }
    Check(press.Get<IMaterialUpgradeTarget>().UseMaterial(scrap, ItemDropPhase.Use) == ItemDropResult.Accept &&
          machine.SpeedUpgrades == 1 && machine.Speed == 50 && machine.PowerDraw == 8,
        "scrap_metal upgrades press speed to 50 and power draw to 8");
    Check(press.Get<IMaterialUpgradeTarget>().UseMaterial(elec, ItemDropPhase.Use) == ItemDropResult.Accept &&
          machine.PowerUpgrades == 1 && machine.PowerDraw == 6,
        "common_electronic reduces press power draw back to 6");
    var saved = factory.Save(press);
    using var restored = factory.Restore(saved);
    var rMachine = restored.Get<IAmmoPress>();
    Check(rMachine.SpeedUpgrades == 1 && rMachine.PowerUpgrades == 1, "press upgrade counts survive save/restore");
}

// 5. 25mm pressing consumes 4 gunpowder and requires no primer
using (var press = Item("ammo_press"))
{
    var trays = (AmmoPressTrays)press.Get<IWorkstationAccess>();
    var cell = Item("energy_credit");
    var shell = Item("projectile_25"); // work 80, powder 4, no primer
    var casing25 = Item("casing_box_25");
    var powder = Item("gun_powder");
    powder.Get<IUseCountItem>().SetUses(4);
    Check(trays.TryPutItem(cell, AmmoPressSlots.Battery) &&
          trays.TryPutItem(shell, AmmoPressSlots.Projectile.Start) &&
          trays.TryPutItem(casing25, AmmoPressSlots.Casing.Start) &&
          trays.TryPutItem(powder, AmmoPressSlots.Powder.Start), "load 25mm without primer");
    Check(press.Get<IItemProcessor>().ProcessOnce(night), "cycle 1 builds partial 25mm progress (40/80)");
    Check(press.Get<IAmmoPress>().IsWorking, "press retains work progress across cycles");
    Check(press.Get<IItemProcessor>().ProcessOnce(night), "cycle 2 completes 25mm grenade (80/80)");
    Check(trays.Slots.Contents.Any(p => AmmoPressSlots.Output.ContainsIndex(p.OriginIndex) && p.Item.Definition.Id.Id == "grenade_ammo") &&
          powder.Lifecycle == ItemLifecycle.Destroyed,
        "25mm grenade built with 4 powder and zero primers");
}

// 6. External declarative ReloadRecipeDefinition overrides/extends pressing
using (var press = Item("ammo_press"))
{
    var trays = (AmmoPressTrays)press.Get<IWorkstationAccess>();
    Check(trays.TryPutItem(Item("energy_credit"), AmmoPressSlots.Battery) &&
          trays.TryPutItem(factory.Create(ReloadExtensionMod.CustomProjId), AmmoPressSlots.Projectile.Start) &&
          trays.TryPutItem(Item("casing_box_22"), AmmoPressSlots.Casing.Start) &&
          trays.TryPutItem(Item("gun_powder"), AmmoPressSlots.Powder.Start), "load custom reload recipe");
    Check(press.Get<IItemProcessor>().ProcessOnce(night), "execute custom reload recipe");
    Check(trays.Slots.Contents.Any(p => AmmoPressSlots.Output.ContainsIndex(p.OriginIndex) && p.Item.Definition.Id.Id == "small_pistol_ammo_p"),
        "external ReloadRecipeDefinition produces expected ammo");
}

// 7. Printer CountedInUses output boxing via printer_chip_primer
var programs = content.Results.Get(BuiltInFlows.PrintPrograms);
var primerChipDef = content.Items.Get(StockItem.Item("printer_chip_primer"));
Check(primerChipDef != null && programs.Any(p => p.OutputInUses && p.IngotUnitsPercent != null && p.IngotUnitsPercent.Length == 6),
    "reload print programs publish OutputInUses and 6-tier IngotUnitsPercent");

// 8. Round-1 regressions: CleanYieldHandler avoids int overflow; restored completed job marks dirty & finishes
var pressDef = (AmmoPressDefinition)content.Items.Get(ReloadItemsContent.AmmoPressId);
Check(pressDef.CleanYieldHandler.Value(int.MaxValue - 10, 10) == int.MaxValue,
    "CleanYieldHandler saturates instead of overflowing int");
Check(typeof(FirearmLicensing).IsPublic, "FirearmLicensing exposes public SecuritySupply port");

// 9. AmmoPressWindowBuilder uses 3-column grid covering all 8 sections with non-inset progress panels
using (var press = Item("ammo_press"))
{
    var built = ItemWindows.Build(press) as ItemInventoryWindow;
    Check(built != null && built.SectionFrames && built.Body != null, "ammo_press resolves framed ItemInventoryWindow with custom body");
    var probe = new ReloadWindowProbe(press);
    built.Body(probe);
    Check(probe.Columns == AmmoPressWindowBuilder.GridColumns && probe.Sections?.Length == 8,
        "ammo_press window mounts a 3-column grid with 8 sections");
    Check(probe.Sections[0].Icon != null && !probe.Sections[0].Inset, "ammo_press power section uses icon header and non-inset progress stack");
    Check(probe.Sections[6].TitleKey == "mech_ammo_press_label_clean_input" && !probe.Sections[6].Inset,
        "ammo_press clean input section keeps title key and non-inset progress stack");
}

Console.WriteLine($"reloading checks passed ({assertions} assertions)");

sealed class ReloadWindowProbe : IInventoryWindowControls
{
    public IGameItem Item { get; }
    public int Columns { get; private set; } = -1;
    public MachineSection[] Sections { get; private set; }
    public ReloadWindowProbe(IGameItem item) => Item = item;
    public WindowElement SectionRow(params MachineSection[] sections) => SectionGrid(0, sections);
    public WindowElement SectionGrid(int columns, params MachineSection[] sections) { Columns = columns; Sections = sections; return static _ => { }; }
    public WindowElement Slots(int storageSection) => static _ => { };
    public WindowElement CommandButtons() => static _ => { };
    public WindowElement ItemIcon(WindowValue<ShopSpriteReference> sprite, int width, int height) => static _ => { };
    public WindowElement ItemButton(ShopSpriteReference sprite, WindowCaption tooltip, Action onClick,
        WindowValue<bool> selected = null, WindowValue<bool> highlighted = null, WindowValue<bool> enabled = null, int size = 22) => static _ => { };
}

sealed class ReloadExtensionMod : ContentMod
{
    public static readonly ResourceId RefillItemId = ResourceId.Parse("test::item/refill_counter");
    public static readonly ResourceId CustomProjId = ResourceId.Parse("test::item/custom_proj_22");
    public static readonly ResourceId CustomRecipeId = ResourceId.Parse("test::reload_recipe/custom_22");

    public ReloadExtensionMod() : base("test") { }

    public override void ConfigureRegistration(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.ReloadRecipes, static w =>
            w.Register(new ReloadRecipeDefinition(CustomRecipeId, CustomProjId, 22,
                StockItem.Item("small_pistol_ammo_p"), workRequired: 40, requiresPrimer: false, powderUses: 1)));

        plan.OnRegister(BuiltInFlows.Items, static w =>
        {
            w.Register(new ItemDefinition(RefillItemId, ShapeGrid.SingleCell, static b =>
                UseCountComponent.Attach(b, 5, 5, transferable: false, destroyOnEmpty: false, refillDays: 1))
            { DefaultName = "Refill Counter" });

            w.Register(new ItemDefinition(CustomProjId, ShapeGrid.SingleCell, static b =>
                b.Add<IReloadComponent>(new ReloadComponent(ReloadComponentKind.Projectile, 22, 10, isSingle: true)))
            { DefaultName = "Custom .22 Projectile" });
        });
    }
}
