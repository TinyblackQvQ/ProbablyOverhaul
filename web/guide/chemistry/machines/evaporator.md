# 蒸发器

蒸发器（`ps::item/evaporator`，`3×3`，基础价 `300`）在**过夜结算**或**涡轮加速（`ITurboBoostTarget`）**时运行，从源液瓶中按比例抽离带有沸点的挥发物（`ChemicalCatalog.VolatileChemicals`），并可搭配冷凝收集瓶回收蒸馏液。

与搅拌机、加热板不同，蒸发器**需要电池供电**，模块仓接受的是通用机器模块（`IMachineModule`）与溶剂回收过滤模块（`ISolventRecovery`）。

## 槽位布局

总计 `20` 格（索引 `0..19`）：

| 区域 | 槽位索引 | 尺寸 | 接受条件 |
| :--- | :--- | :---: | :--- |
| 源液瓶槽 `Bottle` | `0` | 单槽 | 挂载 `ILiquidContainer` 的待浓缩容器 |
| 模块仓 `Modules` | `1..16` | `4×4` | 挂载 `IMachineModule` 或 `ISolventRecovery` 的模块 |
| 电池槽 `Battery` | `17` | 单槽 | 挂载 `IItemPower` 的供电物品 |
| 收集瓶槽 `Collector` | `18` | 单槽 | 挂载 `ILiquidContainer` 且同目录的蒸馏液接收瓶 |
| 便签槽 `Note` | `19` | 单槽 | `ps::item/postit` |

## 耗电、蒸发量与回收率公式

系统汇总模块仓内所有 `IMachineModule.Contribution` 与 `ISolventRecovery.Contribution` 的三维属性（`Performance`、`Efficiency`、`Quality`）：

- **单周期耗电**：`cost = Clamp(6 - 6 × Efficiency / 100, 0, int.MaxValue)`（基础耗电 `6`，`Efficiency >= 100` 时降为 `0`）。
- **单周期蒸发预算**：`budget = min(totalVolatile, max(0, 300,000 × (100 + Performance) / 100))` µL（基础每晚处理 `300 mL`）。
- **回收比例**：`quality = Clamp(Quality, 0, 100)`%。

内置溶剂回收模块 **`ps::item/evaporator_module_solvent_recovery`**（`1×4`，基础价 `275`）提供属性 `Efficiency -25`、`Quality +50`，且只允许回收 `ps::chemical/alcohol`。

## 蒸馏回收过滤规则

遍历 `VolatileChemicals` 按累计比例舍入扣除 `loss` 后，当**收集瓶有剩余空间**、**`quality > 0`** 且**所有已安装的 `ISolventRecovery` 模块均返回 `Recovers(chemical) == true`** 时，收集量 `collect = min(room, round(loss × quality / 100))` 会以源液当前温度写入收集瓶并经 `LiquidThermodynamics.Mix` 混合。

::: tip 不装 `ISolventRecovery` 时的行为
如果没有安装任何 `ISolventRecovery` 模块，但通过通用机器模块堆出了正数 `Quality`，所有挥发物都会按 `quality%` 一并回收进收集瓶。安装 `ISolventRecovery` 后则转为白名单交集过滤——只有全部已装回收模块都认可的物质才进入收集瓶，其余挥发物直接散失。
:::

## 代码示例：编写自定义溶剂回收模块

实现 `ISolventRecovery` 声明可回收的目标物质及模块属性修正：

<<< @/../examples/ChemistryGuide/ChemistryComponents.cs#solvent-recovery-module

再将它作为共享组件挂载到模块物品上：

<<< @/../examples/ChemistryGuide/ChemistryGuideContent.cs#register-recovery-module-item

## 预期运行结果

源液瓶装有 `200,000 µL` 酒精、`100,000 µL` 水与 `20,000 µL` 非挥发 `herbal_resin`（总挥发物 `300,000 µL`），装入 `1` 块 `ps::item/evaporator_module_solvent_recovery`（`Efficiency -25`，`Quality +50`）与一只空的 `500 mL` 收集瓶：

1. 耗电：`6 - 6 × (-25) / 100 = 7`（整数除法截断 `6 - (-1) = 7`）。
2. 蒸发预算：基础 `300,000 µL`，刚好抽干 `200,000 µL` 酒精与 `100,000 µL` 水。
3. 源液瓶仅剩 `20,000 µL` 干燥的 `herbal_resin`，可直接送入 [成型机](/guide/chemistry/machines/finisher)。
4. 收集瓶收到 `200,000 × 50% = 100,000 µL` 酒精；水未通过 `Recovers(chemical)` 过滤，直接散失。

## 持久化

槽位状态保存在 `probablystolen::component/workstation_slots`（版本 `1`）。机器实现 `IItemProcessor`、`IMachinePowerDraw`、`IRechargeableMachine`、`ITurboBoostTarget` 与 `IModuleBreakdownReceiver`。

## 相关索引与定义

- [查看 ISolventRecovery 接口定义](/reference/api/probablyoverhaul-chemistry#isolventrecovery)
- [查看已有的全部化学物质（核对哪些带沸点）](/reference/catalog/chemicals)
- [查看模块读数器注册流](/reference/flows/industry/machines)

下一节：[化学机器：成型机](/guide/chemistry/machines/finisher)
