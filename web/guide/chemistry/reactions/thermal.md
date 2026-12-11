# 热交换反应

液体的升温、降温、混合、沸腾与凝固统一由 `LiquidThermodynamics` 按能量守恒计算，热量单位为整数**毫焦（`mJ`）**，以 `0 °C` 作为能量零点。

## 能量与混合温度公式

每种物质的体积热容为 `c_vol = Density × SpecificHeatCapacity`（单位 `mJ/(µL·K)`）。容器内总热容使用 Neumaier 补偿求和汇总：

- **总热容**：`C = Sum(amount × c_vol)`
- **总热能**：`E = Round_ToEven(C × T)`
- **双液混合**（`LiquidThermodynamics.Mix`）：各物质体积相加，热能相加，混合温度为 `T_mix = (E1 + E2) / (C1 + C2)`。
- **直接改写成分**（`SetAmount` / `TryConvert`）：保持当前温度 `T` 不变，按新热容重算 `E`。

## 环境自然回温

容器暴露在环境温度下时，每秒保留比例取决于当前总体积 `V`（体积越大降温越慢）：

- 空容器（`V = 0`）：`AmbientRetentionPerSecond = 1`
- 非空容器：`AmbientRetentionPerSecond = exp(-6.25 / (sqrt(V) + 11))`

## 加热沸腾与降温凝固流程

调用 `LiquidThermodynamics.ExchangeHeat` 时，系统按固定顺序推进显热与相变：

1. **排序选择物质**：
   - 加热时遍历 `Catalog.VolatileChemicals`，按**沸点从低到高**处理（内置顺序：`lipobond_agent` `55 °C` → `alcohol` `78.37 °C` → `water` `100 °C`）。
   - 降温时遍历 `Catalog.FreezingChemicals`，按**冰点从高到低**处理（如 `water` `0 °C`）。
2. **显热推进到相变点**：若当前温度低于沸点，先消耗 `(boilTemp - current) × C` 的热量把整瓶液体升温到沸点；若已过热，先把多余显热释放进热量预算并把温度钳位回沸点。
3. **跨帧累计潜热 `pendingPhaseHeat`**：本次剩余热量与上一次未用完的 `pendingPhaseHeat` 相加，除以该物质的体积潜热得到可相变的微升数。热量不足以烧干整批物质时，**温度锁定在沸点**，把不足 `1 µL` 的余热留在 `pendingPhaseHeat` 中并随容器存档。
4. **质量守恒体积换算**：设置了 `BoilingProduct` 或 `FreezingProduct` 时，按 `源密度 / 目标密度` 四舍五入换算生成体积，并受目标容器 `volumeLimit` 约束；每发生一次转换都会追加一条 `LiquidPhaseChangeEvent` 并触发 `ILiquidPhaseEvents.PhaseChanged`。
5. **继续升温或降温**：当前沸点的所有物质全部转换完毕后，剩余热量继续把液体推向 `sourceTemperature`。

### 两种沸腾模式对比

| 模式（`ChemicalScheduler.UseVanillaBoiling`） | 无显式产物的挥发物处理方式 | 潜热与温度钳位 |
| :--- | :--- | :--- |
| `false`（默认物理模式） | 热交换阶段直接按汽化潜热沸腾散失 | 消耗汽化潜热，未烧干前温度锁定在沸点 |
| `true`（原版简化模式） | 热交换阶段跳过，交由 `Order = 210` 的内置 `"boiling"` 配方在 `T > BoilingPoint` 时每轮移除 `max(100, floor(avail × 0.02))` µL | 跳过潜热消耗，温度可继续高于沸点 |

设置了 `BoilingProduct` 的物质在两种模式下都会按物理潜热完成产物转换。

## 代码示例

<<< @/../examples/ChemistryGuide/ChemistryComponents.cs#thermal-exchange

## 数值推演示例

取 `1,000 µL` 纯水（`BoilingPoint = 100 °C`，`Density = 1`，`SpecificHeatCapacity = 1`，默认推导汽化潜热 `540 mJ/µL`），初始温度 `80 °C`，向其投入 `290,000 mJ` 热量、热源温度 `120 °C`：

1. 升至沸点 `100 °C` 消耗显热：`1,000 × 1 × (100 - 80) = 20,000 mJ`，剩余 `270,000 mJ`。
2. 沸腾消耗水量：`floor(270,000 / 540) = 500 µL`。
3. 最终容器剩余 `500 µL` 纯水，温度钳位在 **`100 °C`**，并产生一条 `LiquidPhaseChangeEvent(Boil, water, consumed: 500, product: null, produced: 0, temperature: 100)`。

若是等量的 `1,000 µL` `chemguide::chemical/herbal_sap` 在 `85 °C` 沸腾 `500 µL`，还会按密度比 `0.92 / 0.5` 生成 `920 µL` 的 `herbal_vapor`。

## 相关索引与定义

- [查看 LiquidThermodynamics 定义](/reference/api/probablyoverhaul-chemistry#liquidthermodynamics)
- [查看 ILiquidPhaseEvents 事件契约](/reference/api/probablyoverhaul-chemistry#iliquidphaseevents)
- [查看 LiquidPhaseChangeEvent 结构](/reference/api/probablyoverhaul-chemistry#liquidphasechangeevent)
- [查看加热板用法](/guide/chemistry/machines/heating-plate)

下一节：[化学反应：配方反应](/guide/chemistry/reactions/recipes)
