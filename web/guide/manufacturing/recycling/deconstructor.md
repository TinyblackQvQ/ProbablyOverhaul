# 自动拆解机

> 本设备为 **`101-rev4`** 新增（命名空间 `ProbablyOverhaul.Recycling`）。

自动拆解机（`ps::item/deconstructor`，`3×4`，基础价 `1000`，公开契约 `IDeconstructorMachine`）每晚安全拆解放入的 [废旧机器](/guide/manufacturing/recycling/salvage)（`IRuinedMachine`）：通过安全上下文绕过防拆陷阱、清除 `IModuleFastening.Stuck`，并优先将散料自动压成压缩包输出。

## 槽位布局（共 `165` 格）

| 区域 | 索引 | 尺寸 | 接受条件 |
| :--- | :--- | :---: | :--- |
| 电池槽 `BatterySlot` | `0` | 单槽 | `IItemPower` |
| 模块仓 `Modules` | `1..35` | `7×5` | `IMachineModule` |
| 输入仓 `Input` | `36..59` | `6×4` | 玩家拥有的 `IRuinedMachine` |
| 输出仓 `Output` | `60..163` | `13×8` | 排除 `machine`、`backpack`、`supply_crate` |
| 便签槽 `ManualSlot` | `164` | 单槽 | `ps::machine_manual/deconstructor` |

## 耗电、速率与产出公式

- **耗电**：`PowerDraw = Clamp(8 - 8 * stats.Efficiency / 100, 1, int.MaxValue)`（每晚处理时扣除一次）。
- **每晚拆件数**：`PartsPerNight = max(1, Round_AwayFromZero(16 * (100.0 + stats.Performance) / 100.0))`。
- **空壳拆除**：内部清空后立即拆壳且不计入拆件上限，返还 `(1 + Clamp(Size, 0, 2)) × (2 junk + 1 scrap_metal + 1 wire)`。
- **产出率**：`YieldPercent = max(0, 100 + stats.Quality / 2)`%。期望值 `expected = (chancePct / 100) * (yieldPct / 100)` 先取整，小数部分 `> 0.0001` 时追加一次伯努利掷骰。

## 持久化

`DeconstructorMachine`：`probablystolen::component/workstation_slots`（版本 `1`），附加 `outputWidth: 13` 及可选 `lastNightParts`、`waiting`（自动迁移旧版 `11` 列快照）。

## 相关页面

- [材料压块工具](/guide/manufacturing/recycling/compactors)
- [废旧机器打捞](/guide/manufacturing/recycling/salvage)
- [回收机](/guide/manufacturing/recycling/recycler)
- [查看注册流总览（`101-rev4` 含回收与压缩子板块）](/reference/flows/)
