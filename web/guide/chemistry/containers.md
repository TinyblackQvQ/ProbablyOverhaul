# 容器

容器是整个化学系统的起点。所有液体成分、温度、热量与相变状态都存放在物品的 `LiquidContainer` 组件中，计量单位统一使用**微升（`µL`）**、`1 mL = 1,000 µL`、`1 L = 1,000,000 µL`。

```mermaid
flowchart LR
  Bottle["液瓶物品 IGameItem"] --> Container["LiquidContainer\n成分 · 温度 · 热量 · 定时推进反应"]
  Bottle --> Cap["ILiquidCapacity\n容量上限 µL"]
  Bottle --> Pour["LiquidPourTarget\n拖拽倾倒与滴管抽取"]
  Bottle --> Socket["WaterFilterSocket\n可选进水滤芯槽"]
  Bottle --> Label["WaterQualityLabel\n标称纯度与档位估值"]
  Bottle --> Art["BottleAppearance\n按液位与混合色更新贴图"]
```

## 两种创建方式

| 方式 | 适用场景 | 自动附带内容 |
| :--- | :--- | :--- |
| `LiquidContainerContent.DefineBottle` | 标准水瓶、烧瓶、试剂瓶、滴管 | `LiquidContainer`、`ILiquidCapacity`、倾倒目标、液位分层渲染、按纯度计价、可选进水滤芯槽 |
| 手动挂载 `LiquidContainer` | 需要完全自定义外观、计价或交互的特殊器皿 | 由你在 `ItemBuilder` 中按需组合 `ILiquidContainer`、`ILiquidCapacity` 与 `LiquidPourTarget` |

## `WaterBottleOptions` 可配置项

调用 `LiquidContainerContent.DefineBottle(writer, options, ...)` 时，通过 `WaterBottleOptions` 控制瓶体与交互细节：

| 属性 | 类型 | 默认值 | 说明 |
| :--- | :--- | :--- | :--- |
| `Id` | `ResourceId` | 必填 | 物品 ID，`Kind` 为 `"item"` |
| `BodyShape` | `ShapeGrid` | 必填 | 背包占格形状 |
| `Millilitres` | `int` | 必填 | 基础容量（毫升），必须大于 `0`，换算为 `Millilitres * 1000` µL |
| `Atlas` / `Sprite` | `string` | 必填 | 图集路径与精灵前缀 |
| `SpriteSource` | `string` | `"probablystolen"` | 精灵所属资源来源 |
| `Name` | `string` | `""` | 默认显示名 |
| `UnitValue` | `int` | `0` | 空瓶基础价值 |
| `UseLiquidLayers` | `bool` | `true` | 开启按液位档位和溶液混合色分层渲染 |
| `PlasticHandlingSound` | `bool` | `false` | 使用塑料瓶拾取与放下音效（液位超过 `10%` 切换满瓶音效） |
| `Dropper` | `bool` | `false` | 标记为滴管；空滴管拖到其他容器上时改为从对方抽液 |
| `FilterSocket` | `bool` | `false` | 挂载进水口滤芯槽 `WaterFilterSocket`（参考原版 `ps::item/water_pitcher`） |
| `PourSoundClip` | `ResourceId` | `ps::sound/use_water_filter` | 倾倒音效资源 ID |
| `QualityGrades` | `IReadOnlyList<WaterQualityGrade>` | 内置 6 档 | 水质纯度分档与价格倍率表 |
| `DefaultDeclaredPurity` | `int` | `9850` | 初始标称纯度（万分比，`9850` 表示 `98.50%`） |
| `LiquidMicrolitresPerUnitValue` | `int` | `25_000` | 每 `1` 点液体基础价值对应的微升数（每 `25 mL` 计 `1`） |
| `ExtraAssemble` | `Action<ItemBuilder>` | `null` | 每个实例装配时追加的自定义回调 |
| `CapacityMicrolitres` | `int?` | `null` | `101-rev4` 新增：直接以微升覆盖 `Millilitres * 1000` |
| `CreateCapacity` | `Func<ILiquidCapacity>` | `null` | `101-rev4` 新增：逐实例创建容量组件，可配合 `ToggleableLiquidCapacity` 切换档位 |

`LiquidBottleDefinition` 额外暴露三个可替换或追加的 `HandlerSlot`：

- `TransferAmountHandler`：计算单次允许转移的最大微升数。
- `FilterIncomingHandler`：液体写入目标容器前执行过滤，并返回写入成功后才触发的磨损回调。
- `AfterPourHandler`：倾倒提交完成后触发后续逻辑。

## `LiquidContainer` 构造参数与关键成员

手动装配容器时，直接构造 `LiquidContainer` 并调用 `liquid.Register(builder)`，它会一次性绑定 `ILiquidContainer`、`ILiquidPhaseEvents` 与 `IItemTemperature`：

| 参数 / 成员 | 类型 | 默认值 | 说明 |
| :--- | :--- | :--- | :--- |
| `scheduler` | `ChemicalScheduler` | 必填 | 注册上下文中的 `items.Chemistry`，负责推进定时反应 |
| `initialContents` | `IItemLiquid` | `null` | 初始溶液；体积须在 `maximumVolume` 以内 |
| `maximumVolume` | `long` | `long.MaxValue` | 硬容量上限；实际写入上限取它与 `ILiquidCapacity.Microlitres` 的较小值 |
| `acceptsIncrease` | `Func<bool>` | `null` | 允许液量增加的前置判定回调 |
| `SetAmount(chemical, amount)` | `bool` | — | 直接设定某物质含量，保持当前温度不变并重算热能 |
| `SetTemperature(celsius)` | `bool` | — | 直接修改溶液温度（`°C`） |
| `SetContents(contents, commitCost)` | `bool` | — | 原子替换溶液；`commitCost` 返回 `true` 后才正式提交 |
| `ReactToEnd(maximumRounds)` | `ChemicalRunResult` | `120` | 同步连续结算反应，直到溶液稳定或达到轮次上限 |

容器持久化键为 `probablystolen::component/item_liquid`，版本号为 `2`，保存温度、各物质数量索引对以及未耗尽的相变缓冲热量 `pendingPhaseHeat`。

## 代码示例

### 注册一个带滤芯槽的标准烧瓶

<<< @/../examples/ChemistryGuide/QuickBottle.cs

### 手动装配原始容器

<CodeMode>
<template #manual>

<<< @/../examples/ChemistryGuide/RawBeaker.cs

</template>
<template #entry>

因为 `LiquidContainer` 需要从 `ItemWriter.Chemistry` 取得调度器，这里通过自定义的 `ItemSetupEntries` 适配器转发 `ItemWriter`（适配器写法见 [特性生成注册](/guide/recipes/content-entries)）：

<<< @/../examples/SupplyPackEntryStyle/RawBeakerEntry.cs

</template>
</CodeMode>

### 在两个容器间按比例倾倒液体

<<< @/../examples/ChemistryGuide/PourLiquid.cs

## 倾倒与外观的实际结果

假设源瓶中装有 `200,000 µL` 溶液（`150,000 µL` 水 + `50,000 µL` 酒精，共 `20 °C`），对空烧瓶 `chemguide::item/sample_flask` 调用 `PourUpTo100Ml(source, target)`：

1. `LiquidPortion.Withdraw` 按比例精确抽出 `75,000 µL` 水与 `25,000 µL` 酒精，整数除法余数依次按余数降序、原含量降序、目录索引升序补齐 `1 µL`。
2. 若目标烧瓶的 `WaterFilterSocket` 装有进水滤芯，系统先在抽出的 `100,000 µL` 副本上执行过滤，并把扣减耐久的回调延后到目标容器提交成功时再执行。
3. 源瓶剩余 `100,000 µL`，目标烧瓶获得混合后的溶液（液位占 `500 mL` 的 `20%`）。
4. `BottleAppearance` 将液位映射到第 `2` 档（默认分档：`0%` 为 `0`、`<=15%` 为 `1`、`<=35%` 为 `2`、`<=65%` 为 `3`、`<=90%` 为 `4`、其余为 `5`），并按 `含量 × ColorWeight` 加权平均渲染液色。

## 可扩容水箱与可切换容量滴管

- **可扩容水箱**（`ps::item/water_tank`、`WaterTankDefinition`）：`4×4` 占格，初始容量 `20 L`（`20,000,000 µL`），上限 `50 L`。向其拖入废铁或金属锭可提升容量，扩容步长由 `MaterialAdditionHandler` 控制（默认废铁 `+2 L`，金属锭按纯度 `+4` 到 `+14 L`）。
- **可切换容量滴管**（`101-rev4` 新增，`ps::item/pipette`、`ToggleableLiquidCapacity`）：实现 `IToggleableLiquidCapacity`，在容器**为空**且处于持有状态时通过右键切换预设容量档位（默认 `100 µL` 与 `50 µL`）。

## 相关索引与定义

- [查看 LiquidContainer 接口定义](/reference/api/probablyoverhaul-chemistry#liquidcontainer)
- [查看 WaterBottleOptions 定义](/reference/api/probablyoverhaul-chemistry#waterbottleoptions)
- [查看 LiquidTransfer 工具类](/reference/api/probablyoverhaul-chemistry#liquidtransfer)
- [查看已有的全部内置物品](/reference/catalog/items)（可在下拉框按 `ILiquidContainer` 筛选）

下一节：[化学物质](/guide/chemistry/chemicals)
