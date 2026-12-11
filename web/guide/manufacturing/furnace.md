# 熔炉

熔炉（`ps::item/furnace`，`3×3`，基础价 `200`）在夜间或涡轮加速周期运行，将废铁（`Scrap`）与矿石（`Ore`）熔炼为不同纯度的 `ps::item/metal_ingot`，安装垃圾回收模块后也可把垃圾（`Junk`）还原为 `ps::item/scrap_metal`。

## 槽位布局

总计 `145` 格（索引 `0..144`）：

| 区域 | 槽位索引 | 尺寸 | 接受条件 |
| :--- | :--- | :---: | :--- |
| 电池槽 `Battery` | `0` | 单槽 | `IItemPower` |
| 模块仓 `Modules` | `1..35` | `7×5` | `IMachineModule` 或 `IFurnaceModule` |
| 投料仓 `Input` | `36..89` | `9×6` | `IFurnaceFeed`、`IGridAccessory`；`101-rev4` 同时接受压缩包 `IMaterialUnitSource`（废铁 / 垃圾）；`Junk` 仅在安装 `RecyclesJunk == true` 模块时准入 |
| 出料仓 `Output` | `90..143` | `9×6` | `IGridAccessory`（运行时产出写入此处，满时走溢出与待投递队列） |
| 便签槽 `ManualSlot` | `144` | 单槽 | `ps::item/postit` |

同时实现 `IMachineModule` 与 `IFurnaceModule` 的物品仅计入通用 `Contribution` 效率，避免重复叠加。

## 耗电、纯度与产出公式

- **单周期耗电**：`PowerDraw = Clamp(8 - 8 * stats.Efficiency / 100, 0, int.MaxValue)`（最低可降至 `0`）。
- **熔炼需求量**：`need = Blast ? 3 : 2`；优先熔炼金属（`ScrapCount + OreCount >= need`），消耗时优先取矿石再取废铁；否则在 `Recycle && JunkCount >= 6` 时执行垃圾还原。
- **助熔剂与纯度**：
  - `boost = stats.Quality / 100 - (Blast ? 1 : 0)`
  - 熔炼且 `boost < 1` 时：有 `ReusableFlux` 直接抬升 `boost = 1`；否则若有 `Flux` 则消耗 `1` 份并抬升 `boost = 1`。
  - `purity = Clamp(1 + 2 * min(need, OreCount) / need + boost, 0, 5)`（整数除法，`1` 对应 `MetalPurity.Low`）。
- **产出数量**：熔炼产出 `Blast ? 2 : 1` 根 `ps::item/metal_ingot`；垃圾还原消耗 `6` 件垃圾，产出 `4` 份 `ps::item/scrap_metal`。
- **投递顺序**：先确认 `Space(product) >= 0` 再消耗原料；依次尝试写入 `Output` 网格、漏斗溢出（`HopperRoutes.TryOverflow`）、外部溢出目标，最后暂存待投递队列并在库存版本变化时重试。

## 内置原料与模块

| 类型 | 物品 RID | 参数 |
| :--- | :--- | :--- |
| 原料（`IFurnaceFeed`） | `ps::item/scrap_metal` / `ps::item/common_ore` / `ps::item/junk` | `Scrap` / `Ore` / `Junk` |
| 助熔剂（`IFurnaceFeed`） | `ps::item/flux_agent` / `ps::item/advanced_flux_agent` | `Flux` / `ReusableFlux` |
| 鼓风模块（`IFurnaceModule`） | `ps::item/furnace_module_blast` | `Blast = true`，`EfficiencyPercent = -100` |
| 垃圾模块（`IFurnaceModule`） | `ps::item/furnace_module_junk` | `1×4`，基础价 `120`，`RecyclesJunk = true` |

## 代码示例

为自定义矿石标记 `FurnaceFeed`，并挂载自定义熔炉模块：

<<< @/../examples/ManufacturingGuide/CustomFurnaceFeed.cs

`FurnaceDefinition` 同时暴露三个 `HandlerSlot` 供 `OnPostRegister` 替换或拦截：`PowerCostHandler`、`SmeltOutcomeHandler` 与 `ProcessHandler`。

## 持久化

继承 `probablystolen::component/workstation_slots`（版本 `1`），存在未放置产出时额外保存 `"waiting"` 物品数组。

## 相关页面

- [金属材料与纯度](/guide/manufacturing/metals)
- [材料压块工具](/guide/manufacturing/recycling/compactors)
- [机器模块与词缀](/guide/machines/modules)
- [查看 FurnaceDefinition 定义](/reference/api/probablyoverhaul-manufacturing#furnacedefinition)
