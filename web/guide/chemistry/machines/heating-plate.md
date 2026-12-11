# 加热板

加热板（`ps::item/heating_plate`，`3×3`，基础价 `250`）实现 `IEnvironmentTemperature`，为插槽内的液瓶持续提供高温热源。它不消耗电力，只负责升温（当瓶内液体温度高于目标温度时返回空环境，不执行主动制冷）。

## 槽位布局

总计 `17` 格（索引 `0..16`）：

| 区域 | 槽位索引 | 尺寸 | 接受条件 |
| :--- | :--- | :---: | :--- |
| 液瓶槽 `Bottle` | `0` | 单槽 | 挂载 `ILiquidContainer` 的物品 |
| 模块仓 `Modules` | `1..16` | `4×4` | 挂载 `IChemistryModule` 的化学模块 |

## 化学模块解锁阶梯

| 已安装模块数 | 最高目标温度 `MaximumTarget` | 手动控温 `CanAdjustTarget` | 升温倍率 `multiplier` |
| :---: | :---: | :---: | :---: |
| `0` | `99 °C` | 否（锁定 `99 °C`） | `1×` |
| `1` | `160 °C` | 否（锁定 `160 °C`） | `1×` |
| `2` | `160 °C` | 是（`0..160 °C`，面板步进 `±5 °C`） | `1×` |
| `3` | `160 °C` | 是 | `4×` |
| `>= 4` | `160 °C` | 是 | `16×` |

## 档位与升温速率公式

`HeatingMode` 提供三个档位：`Off`、`Low`（系数 `10`）与 `High`（系数 `30`）。当 `Mode != Off` 且 `difference = Target - bottleTemp >= 0` 时，加热板输出 `TemperatureConditions`：

- **升温速率**：`speed = 1 + difference × modeFactor × multiplier / 350.0`（`°C/s`）
- **每秒供热上限**：`heatMillijoulesPerSecond = 100,000.0 × speed`（`mJ/s`）
- **热区标识**：`ThermalZones.HeatingPlate`（`ps::thermal_zone/heating_plate`）

容器每个模拟秒先执行 [热交换反应](/guide/chemistry/reactions/thermal)（升温并处理沸腾潜热），再按新温度推进 [配方反应](/guide/chemistry/reactions/recipes)。

## `IHeatingPlate` 接口成员

| 成员 | 类型 | 说明 |
| :--- | :--- | :--- |
| `Mode` | `HeatingMode` | 当前档位，默认 `HeatingMode.Off` |
| `Target` | `int` | 当前生效目标温度；未解锁手动控温时等于 `MaximumTarget` |
| `MaximumTarget` | `int` | `0` 模块为 `99`，`>= 1` 模块为 `160` |
| `CanAdjustTarget` | `bool` | 安装 `>= 2` 个模块时为 `true` |
| `BottleTemperature` | `double?` | 当前液瓶温度，无瓶时为 `null` |
| `SetMode(mode)` | `void` | 切换 `Off` / `Low` / `High` |
| `SetTarget(celsius)` | `bool` | 在 `CanAdjustTarget == true` 且 `0 <= celsius <= MaximumTarget` 时生效 |

## 代码示例

<<< @/../examples/ChemistryGuide/ChemistryComponents.cs#heating-plate-usage

## 预期运行结果

一瓶 `20 °C` 的溶液放上安装了 **2 个**化学模块的加热板，调用 `HeatTo85Celsius(plate)`：

1. `CanAdjustTarget` 为 `true`，目标温度锁定到 `85 °C`，档位切至 `High`（`modeFactor = 30`，`multiplier = 1`）。
2. 首秒温差 `difference = 85 - 20 = 65 °C`，速率 `speed = 1 + 65 × 30 × 1 / 350 ≈ 6.57 °C/s`，供热预算约 `657,143 mJ/s`。
3. 若瓶内是水与酒精混合物，升温至 `78.37 °C` 时酒精先开始沸腾，未烧干前温度停在 `78.37 °C`；酒精耗尽后温度升至 `85 °C` 停止，纯水（沸点 `100 °C`）完整保留。
4. 若未安装任何模块（`0` 个），目标温度锁定在 `99 °C`，刚好低于纯水沸点，可用于巴氏杀菌（`microbe_heat >= 70 °C`）与挥发酒精；需要 `100 °C` 瞬间杀菌或高于 `100 °C` 的高温配方时至少装 `1` 个模块。

## 持久化

槽位与温控状态保存在 `probablystolen::component/workstation_slots`（版本 `1`），额外写入 `"mode"`（`0..2`）与 `"target"`（`0..160`）。

## 相关索引与定义

- [查看 IHeatingPlate 接口定义](/reference/api/probablyoverhaul-chemistry#iheatingplate)
- [查看 HeatingMode 枚举定义](/reference/api/probablyoverhaul-chemistry#heatingmode)
- [查看热交换与沸腾计算规则](/guide/chemistry/reactions/thermal)

下一节：[化学机器：蒸发器](/guide/chemistry/machines/evaporator)
