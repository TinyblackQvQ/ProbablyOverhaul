# 重打包机

> 本设备为 **`101-rev4`** 新增（命名空间 `ProbablyOverhaul.Machines`）。

重打包机（`ps::item/repackager`，`3×2`，基础价 `300`，分类 `tool`、`container`，附带破旧状态，单电池槽 `BatterySlot = 0`）在过夜结算时降低上下左右相邻赃物的热度。配置流为 **`BuiltInFlows.RepackagerDefinitions`**（`ps::flow/repackager_definitions`，默认条目 `RepackagerDefinition.DefaultId`）。

## 升级项与公式

- **去热升级（`h`，上限 `4`）**：投入 `ps::item/scrap_metal`，每级每边去热 `+2`、耗电 `+2`。
- **节能升级（`p`，上限 `4`）**：投入 `ps::item/common_electronic`，每级耗电 `-2`。
- 每次升级将 `TradeValue.Of(material)` 累加到 `AddedUnitValue`。
- **核心公式**：
  - `HeatPerSide = 8 + 2 * h`（可修正属性 `IRepackager.HeatPerSide`）
  - `PowerDraw = max(1, 4 + 2 * h - 2 * p)`（可修正属性 `IRepackager.PowerDrawProperty`）
  - 单晚降热量：`Clamp(touchingSides, 0, MaxSidesCounted) * max(0, HeatPerSide)`（默认 `MaxSidesCounted = 4`，可通过 `RepackagerDefinition.ComputeHeatReduction` 槽位覆写）
- 仅在至少存在 `1` 件上下左右相邻、同持有者（或在外出隐藏储物箱中无主）的赃物时扣除电量并触发 `HeatReduced`。

## 持久化

`Repackager`：`ps::component/repackager`（版本 `1`），扩展 `Workstation` JSON 并附 `heatUpgrades`、`powerUpgrades`、`addedValue`。

## 相关页面

- [柜台治安与违禁品](/guide/trade/security)
- [漏斗与物流路由](/guide/machines/hopper)
- [查看机器注册流](/reference/flows/industry/machines)
