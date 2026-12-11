# 净水器

净水器（`ps::item/water_purifier`，`3×4`，基础价 `250`，基础耗电 `4`）在夜间把容器内的各类污染物直接**转化为等量纯水**（`ps::chemical/water`），只在确实发生杂质转换时才扣除电量。

## 槽位布局

| 区域 | 槽位索引 | 尺寸 | 说明 |
| :--- | :--- | :---: | :--- |
| 电池槽 `BatteryIndex` | `0` | 单槽 | 挂载 `IItemPower` 的供电物品 |
| 容器槽 `ContainerIndex` | `1` | 单槽 | 挂载 `ILiquidContainer` 的待净化容器 |
| 模块仓 `ModuleGrid` | `2..36` | `7×5` | 接受通用 `IMachineModule` 与专属 `IPurifierModule` |
| 便签槽 `NoteIndex` | `37` | 单槽 | `ps::item/postit` |
| 副产物托盘 `PelletGrid` | `38..61` | `6×4` | `101-rev4` 新增，安装副产物附件（如压粒器）后在面板中显示 |

## 处理预算与纯度上限公式

内置 `PurifierRules` 在汇总 `IMachineModule` 与 `IPurifierModule` 的 `PerformanceBonus` 与 `QualityBonus` 后计算单晚限制：

1. **脏度加速曲线 `DirtBonus(purityBasisPoints)`**（线性插值，区间外钳位）：
   - `9800`（`98.0%`）→ `1×`
   - `9400`（`94.0%`）→ `2×`
   - `8850`（`88.5%`）→ `5×`
   - `8000`（`80.0%`）→ `10×`
   - `6250`（`62.5%`）→ `15×`
   - `3750`（`37.5%`）→ `20×`
2. **倍率与单晚最大预算**：
   - `multiplier = 1.25 × max(0, DirtBonus(purity) + performanceBonus / 100)`
   - `budget = (min(volume, 10,000,000) × 3 / 1000 + 25,000) × multiplier` µL
3. **可达纯度上限 `GetMaximumPurity(qualityBonus)`**（万分比，`10000` 为 `100.00%`）：

| `QualityBonus` | 最高纯度（`100-rev13`） | 最高纯度（`101-rev4`） |
| :--- | :---: | :---: |
| `< 15` | `9901`（`99.01%`） | `9901`（`99.01%`） |
| `15..24` | `9915`（`99.15%`） | `9915`（`99.15%`） |
| `25..49` | `9935`（`99.35%`） | `9935`（`99.35%`） |
| `50..74` | `9965`（`99.65%`） | `9965`（`99.65%`） |
| `75..99` | `9980`（`99.80%`） | `9980`（`99.80%`） |
| `100..199` | `9990`（`99.90%`） | `9991`（`99.91%`） |
| `>= 200` | `10000`（`100.00%`） | `10000`（`100.00%`） |

## 污染物扣除顺序

保留不可去除杂质 `reserve`（按 `10000 - maximumPurity` 计算）后，单晚转换上限为 `min(budget, volume - water - reserve)`：

- **`100-rev13`（及 `101-rev4` 的 `PurifierRemovalMode.PriorityGroups`）**：按 `(RemoveLast 升序, ParticleSize 降序, Chemical.Index 升序)` 分组依次扣除，先清除大颗粒普通杂质，最后处理 `RemoveLast = true` 的抗性物质。
- **`101-rev4` 新增 `PurifierRemovalMode`**：内置 `ps::item/water_purifier` 默认使用 `OthersThenPurifierOnly`——先在 `PurifierOnly == false` 的主要污染物间按现存量比例扣除，剩余预算再按比例分配给 `PurifierOnly == true` 的物质（`heavy_metal` 与 `chemical_contaminant`）。也可在 `PurifierDefinition.RemovalMode` 上改为 `Proportional`（全池同比例扣除）或 `PriorityGroups`。

所有被扣除的总微升数会加回到 `ps::chemical/water`。

## 便携净水器与检测工具

除固定式过夜净水器外，`WaterMerchantTools` 还注册了随身工具：

- **`ps::item/portable_water_purifier`**（`2×2`，基础价 `325`，`PortablePurifier`）：容量 `300` 充能，目标纯度 `9800`（`98.00%`）；按容器总液量每 `100 mL` 向上取整消耗 `1` 点充能（`ceil(total / 100,000)`），优先按比例去除普通杂质，不足时再去除 `GetResistantChemicals()` 返回的抗性物质（`heavy_metal`、`chemical_contaminant`、`mineral`）。
- **`ps::item/aquascan`**（`2×3`，基础价 `200`）：读取容器万分比纯度并写入 `IWaterScanRecord`，打开扫描窗口并支持对顾客虚标水瓶发起对质（阵营好感 `+3`、以 `-15%` 折价收购）。
- **`ps::item/water_test_strip`**（`1×2`，基础价 `3`）：一次性试纸，使用后锁定读数并将目标标记为 `StripTested = true`，自身价值归 `0`。

## 副产物附件与 Gutterflow Press（`101-rev4` 新增）

在 `101-rev4` 中，`PurifierMachine` 实现了 `IPurifierByproductHost`（位于 `ProbablyOverhaul.Purifier`）。模组可通过 `IPurifierByproductAttachment` 监听每次周期开始与各化学物质的实际移除量 `RemovedByChemical`，并调用 `TryStoreByproduct(item)` 将产物放入 `6×4` 副产物托盘（满时依次尝试溢出目标或返还店铺）。

内置附件 `ps::item/gutterflow_press`（`2×3`，基础价 `300`）安装到 `ps::item/water_purifier` 后，收集净水器移除的 `ps::chemical/organic_waste`，默认每 `5,000 µL` 换算 `100 kcal`（`20 kcal/mL`），优先补充托盘内已有 `ps::item/gutterflow_pellet` 至上限 `4,000 kcal`，再生成新颗粒。

## 代码示例

### 编写专属净水器模块

<<< @/../examples/ChemistryGuide/ChemistryComponents.cs#custom-purifier-module

### 扩展内置净水器污染物列表

如果已在 `BuiltInFlows.WaterTreatments` 注册了 `includedInPurifier: true` 的规则，净水器会自动纳入该物质；若要对某台特定 `PurifierDefinition` 单独追加、移除污染物或替换 `TreatmentLimitsHandler` / `ProcessCycleHandler`，在 `OnPostRegister(BuiltInFlows.Items, ...)` 中修改即可：

<<< @/../examples/ChemistryGuide/ChemistryGuideContent.cs#extend-purifier

## 预期运行结果

一瓶 `1,000,000 µL`（`1 L`）、纯度 `80.00%`（含 `800,000 µL` 水与 `200,000 µL` 污染物）的脏水放入装有 `1` 块 `PrecisionMembraneModule`（`Performance +20`，`Quality +50`）的净水器：

1. `DirtBonus(8000) = 10`，倍率 `multiplier = 1.25 × (10 + 0.20) = 12.75`。
2. 单晚预算 `budget = (1,000,000 × 3 / 1000 + 25,000) × 12.75 = 28,000 × 12.75 = 357,000 µL`。
3. `QualityBonus = 50` 对应纯度上限 `9965`（`99.65%`），需保留杂质 `reserve = 1,000,000 × 35 / 10,000 = 3,500 µL`。
4. 实际可转换量为 `min(357,000, 200,000 - 3,500) = 196,500 µL`；一晚后水瓶变为 `996,500 µL` 纯水与 `3,500 µL` 杂质，扣除 `4` 点电量。

## 相关索引与定义

- [查看 IPurifierMachine 接口定义](/reference/api/probablyoverhaul-machines#ipurifiermachine)
- [查看 PurifierDefinition 定义](/reference/api/probablyoverhaul-machines#purifierdefinition)
- [查看 PurifierRules 定义](/reference/api/probablyoverhaul-gameplay#purifierrules)
- [查看净水处理注册流](/reference/flows/chemistry/purifier)
- [查看 BuiltInFlows.WaterTreatments 孔径规则](/guide/chemistry/purifier/particle-size)
