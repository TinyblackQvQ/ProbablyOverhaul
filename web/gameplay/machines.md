# 玩法：机器通用能力与模组

这一章汇总所有机器共用的通用基类、升级机制、电池供电接口以及通用模块/词条系统；具体某一种机器的专属配方或槽位则放在后面各自的玩法章节。

---

## 一、基本用法

### 1. 注册一台自定义机器（继承 `MachineDefinition`）

```csharp
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

public sealed class GrinderDefinition : MachineDefinition
{
    public GrinderDefinition(ResourceId id, ShapeGrid bodyShape) : base(id, bodyShape) { }

    protected override void AssembleComponents(ItemBuilder builder)
    {
        // 装配机器组件、格位排版与外观等
        builder.Add<IGrinder>(new GrinderComponent(this, builder.Factory));
    }
}
```

### 2. 给机器添加升级规则（`UpgradeDefinition` & `Upgradable`）

在注册或扩展机器时挂载 `Upgradable` 共享组件，或者对已有的 `IUpgradable` 追加规则、替换升级回调或更改升级材料：

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Upgrades;

// 在 OnPostRegister(BuiltInFlows.Items, context => ...) 中给原版机器加一条新升级
if (context.Items.TryGetShared<IUpgradable>(targetMachineId, out var upgradable))
{
    var rule = new UpgradeDefinition(
        new ResourceId("myfirstmod", "machine_upgrade", "fast_motor"),
        onUpgrade: (u, target, materials) =>
        {
            // 执行升级逻辑（target 是被升级的机器实例，materials 是传入的材料数组）
            return true;
        });
    rule.UseItems.Add(new ResourceId("ps", "item", "electronic_part"));
    upgradable.Register(context, rule);
}
```

### 3. 注册机器模块词条与通用模块（`ModuleAffixes` & `UniversalModule`）

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

var affixId = new ResourceId("myfirstmod", "module_affix", "overdrive");

// 1. 注册词条定义
plan.OnRegister(ModuleAffixes.Definitions, writer =>
{
    var affix = new ModuleAffixDefinition(affixId)
    {
        Initialize = state =>
        {
            state.Stats += new ModuleStats(performance: 20, efficiency: -10, quality: 0);
            state.PriceAdjustment += 60;
        }
    };
    writer.Register(affix);
});

// 2. 生成一台使用通用模块体系的新模块物品（需要拿到 ModuleAffixes 的注册字典）
plan.OnRegister(BuiltInFlows.Items, (items, results) =>
{
    var catalog = results.Get(ModuleAffixes.Definitions);
    var def = new ItemDefinition(new ResourceId("myfirstmod", "item", "custom_module"), builder =>
    {
        UniversalModule.Attach(
            b: builder,
            art: new[] { myModuleSprite },
            stats: new ModuleStats(performance: 15, efficiency: 5, quality: 10),
            tier: 2,
            ruinedProduct: new ResourceId("ps", "item", "electronic_part"),
            catalog: catalog);
    });
    items.Register(def);
});
```

---

## 二、机器基类与供电 API 参考

### 1. `MachineDefinition` 与 `ItemMachine`（`src/gameplay/machines/ItemMachine.cs`）

```csharp
// 命名空间：ProbablyOverhaul.Machines
public abstract class MachineDefinition : ItemDefinition
{
    public ShapeGrid BodyShape { get; }
    protected MachineDefinition(ResourceId id, ShapeGrid bodyShape);
}

public interface IItemMachine : IItemSlotTransfer
{
    int SlotCount { get; }
    new ISlotBase GetSlot(int index);
    bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null);
    new bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null);
    new bool TryExportItem(int index, out IGameItem item, string side = null);
}

public abstract class ItemMachine : ItemComponent, IItemMachine,
    IItemSlotAdmission, IItemExportPolicy, IItemShapePolicy,
    IItemContents, ISlotStorageOwner, IItemStateComponent,
    IFixedUpdatable, IItemRuntimeLifecycle
{
    protected SlotStorage Storage { get; }
    protected Func<int, bool> SlotUsable { get; }
    public MachineDefinition Definition { get; }
    public int SlotCount { get; }
    public abstract string StateKey { get; }
    public abstract int SchemaVersion { get; }

    protected ItemMachine(MachineDefinition definition, IEnumerable<ISlotBase> slots, bool observeContents = false);
    public abstract bool CanPutItem(IGameItem item, int index, int? rotation = null, string side = null);
    public abstract bool TryPutItem(IGameItem item, int index, int? rotation = null, string side = null);
    public virtual bool TryExportItem(int index, out IGameItem item, string side = null);
    protected virtual bool CanExport(int index, string side);
    protected bool CanRemoveInstalledModule(int index);
    protected virtual bool IsSlotUsable(int index);
    public abstract JObject SaveData();
    public abstract void ReadData(JObject data, int schemaVersion);
}
```

### 2. 电源与可充电接口（`src/gameplay/machines/ItemPower.cs`）

```csharp
// 命名空间：ProbablyOverhaul.Machines
public interface IItemPower : IItemComponent
{
    int Available { get; }
    bool CanSupply(int amount);
    bool TrySupply(int amount);
    int TrySupplyUpTo(int maxAmount);
}

public interface IReservableItemPower : IItemPower
{
    PowerReservation ReserveUpTo(int maximum);
}

public interface IRechargeablePower : IItemPower
{
    bool IsFull { get; }
    int Recharge(int amount);
}

public interface IRechargeableMachine : IItemComponent
{
    void Recharge(int amount);
}

public class StoredItemPower : ItemComponent, IStoredItemPower, IReservableItemPower, IItemStateComponent
{
    public int Capacity { get; }
    public int Charge { get; }
    public StoredItemPower(int capacity, int initialCharge);
    public bool CanSupply(int amount);
    public bool TrySupply(int amount);
    protected int AddCharge(int amount);
}

public sealed class ItemPower : StoredItemPower, IRechargeablePower
{
    public ItemPower(int capacity, int initialCharge);
    public bool IsFull { get; }
    public int Recharge(int amount);
}
```

`PowerSupply.TrySupplyAcross` 按实例去重。电源通过 `IReservableItemPower.ReserveUpTo` 参与分摊，在实际账户中锁定本次可用的电量，无法预留时返回 `null`。多个转换器共用账单时，账户可实现 `IReservableElectricityAccount.ReserveUpTo(maximum, rate)`，同时锁定用量与费用。

`PowerReservation` 的结算委托只更新已锁定的状态，必须能无异常地完成提交或释放。变更通知通过单独的 `changed` 委托传入，池中所有扣款提交后统一发送。电源按传入顺序尝试。遇到只提供既有接口的电源时，池先释放已有预留，再尝试由该电源通过 `TrySupply` 独立提供本次所需电量。如果该电源拒绝供电，池重新预留并继续检查后续电源。

包装底层电源或账户时，在结算阶段调用底层预留的 `Resolve(commit)`，保留其返回的通知委托。再由外层预留的变更通知调用该委托。消费者直接使用单笔预留时可调用 `Commit()`。

瓶子打印机的尺寸重载按原版配方 ID 选择品种；索引重载对应界面排列。可通过 `BottlePrinterDefinition.PrintHandler` 修改配方准入。内置按钮和实际打印均查询这一函数，预检不创建商品或扣电。外部打印组件可实现 `IBottlePrintAvailability.CanPrint`，向同一面板提供自己的准入结果。依赖外部状态的准入规则发生变化时，应通知打印机物品的信息版本更新。

---

## 三、升级系统与通用模块 API 参考

### 1. 升级系统（`ProbablyOverhaul.Upgrades`，`src/gameplay/upgrades/`）

```csharp
public delegate bool UpgradeHandler(Upgrade rule, IGameItem target, IGameItem[] materials);

public sealed class UpgradeDefinition
{
    public ResourceId Id { get; }
    public HashSet<ResourceId> UseItems { get; }
    public HashSet<ResourceId> UseCategories { get; }
    public bool IsDisabled { get; set; }
    public UpgradeHandler OnUpgrade { get; }
    public Func<IGameItem, bool> Available { get; }

    public UpgradeDefinition(ResourceId id, UpgradeHandler onUpgrade, Func<IGameItem, bool> available = null);
}

public interface IUpgradable : IItemComponent
{
    int Count { get; }
    Upgrade GetUpgrade(ResourceId id);
    void Register(ContentContext context, UpgradeDefinition definition);
    bool Remove(ContentContext context, ResourceId id);
    void ReplaceHandler(ContentContext context, ResourceId id, UpgradeHandler handler);
    void SetMaterials(ContentContext context, ResourceId id, IEnumerable<ResourceId> items, IEnumerable<ResourceId> categories);
    void SetDisabled(ContentContext context, ResourceId id, bool disabled);
    void CollectUpgrades(IGameItem material, List<Upgrade> destination);
    bool CanUpgrade(IGameItem target, ResourceId id, IGameItem material);
    bool TryUpgrade(IGameItem target, ResourceId id, IGameItem[] materials);
}
```

### 2. 通用模块与词条（`ProbablyOverhaul.Machines`，`ModuleAffixes.cs` / `UniversalModule.cs` / `MachineModuleBay.cs`）

```csharp
public readonly struct ModuleStats
{
    public int Performance { get; }
    public int Efficiency { get; }
    public int Quality { get; }
    public ModuleStats(int performance, int efficiency, int quality);
    public ModuleStats Scale(float scale);
    public static ModuleStats operator +(ModuleStats a, ModuleStats b);
}

public interface IMachineModule : IItemComponent
{
    ModuleStats BaseStats { get; }
    ModuleStats Contribution { get; }
}

public interface IConfigurableModuleStats : IItemComponent { void SetBaseStats(ModuleStats stats); }
public interface IModuleAffixes : IItemComponent { int Count { get; } ModuleAffixDefinition GetAffix(int index); bool TryAddAffix(ResourceId id); }
public interface IModuleFastening : IItemComponent { bool Stuck { get; set; } }
public interface IModuleBreakdownReceiver : ISlotStorageOwner { bool TryReplaceModule(IGameItem installed, IGameItem product); }
public interface IModuleOnUse : IItemComponent { void AfterMachineRun(ModuleRunContext run); }
public interface IExpandableModuleBay : IItemComponent { int ExpansionLevel { get; } bool TryExpand(); }

public sealed class ModuleAffixDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public Func<ItemInfo> BuildInfo { get; set; }
    public Action<ModuleAffixState> Initialize { get; set; }
    public Func<ModuleStats, ModuleLayout, ModuleStats> LayoutBonus { get; set; }
    public Action<ModuleAffixState, Random> OnUse { get; set; }
    public IReadOnlyList<ResourceId> Excludes { get; }
    public ModuleAffixDefinition(ResourceId id, params ResourceId[] excludes);
}
```

- `UniversalModule.Attach(b, art, stats, tier, ruinedProduct, catalog, ruined: false, fixedShape: null)` 会一并装配 `IMachineModule`、`IConfigurableModuleStats`、`IModuleAffixes`、`IModuleFastening`、`IModuleOnUse`、`IItemUnitValue`、`IItemSpriteVariant`、`IDynamicItemShape`、`IItemFlip` 和 `IItemInfoProvider`。
- 如需阻止模块被直接拖走，设置 `IModuleFastening.Stuck = true`。
