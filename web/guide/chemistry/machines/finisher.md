# 成型机

成型机（`ps::item/chem_finisher`，`3×3`，基础价 `300`）是化学产线的最后一环：依据注册在 `FinishingRecipe.Definitions`（`ps::flow/chemical_finishing`）中的配方，将液瓶里的浓缩物按批次导出为独立干品或药丸物品。它不消耗电力，通过面板手动执行单次或批量成型。

## 槽位布局

总计 `41` 格（索引 `0..40`）：

| 区域 | 槽位索引 | 尺寸 | 接受条件 |
| :--- | :--- | :---: | :--- |
| 源液瓶槽 `Bottle` | `0` | 单槽 | 挂载 `ILiquidContainer` 的容器 |
| 模块仓 `Modules` | `1..16` | `4×4` | 挂载 `IChemistryModule` 的化学模块 |
| 成品输出盘 `Output` | `17..40` | `6×4` | 自动按左上优先、零旋转摆放生成的成品 |

## 干燥判定与模块损耗

- **干燥判定**：当配方的 `requiresDry` 为 `true` 时，成型机会汇总瓶内所有挥发物（带 `BoilingPoint` 的物质）含量。总挥发物 **`<= 100 µL`** 视为干燥可以通过，**`> 100 µL`** 会拒绝执行并返回状态 `"wet"`。
- **模块损耗**：默认损耗会从抽出的单批剂量中按比例移除 `lost = dose.Volume × Loss / 100` µL，并补入等量的 `ps::chemical/physical_contaminant`（保持成品总剂量不变，拉低有效纯度）：

| 已安装化学模块数 | 损耗占比 `Loss` |
| :---: | :---: |
| `0` | `12%` |
| `1` | `6%` |
| `2` | `3%` |
| `3` | `1%` |
| `>= 4` | `0%` |

## `FinishingRecipe` 可配置项

在 `FinishingRecipe.Definitions` 阶段（早于 `BuiltInFlows.Items`）注册 `FinishingRecipe`：

| 参数 / 属性 | 类型 | 说明 |
| :--- | :--- | :--- |
| `id` | `ResourceId` | 配方 ID，`Kind` 固定为 `"finishing_recipe"` |
| `product` | `ResourceId` | 产出的物品 ID，`Kind` 固定为 `"item"` |
| `name` | `TextRef` | 成型机配方列表中的显示名 |
| `microlitres` | `int` | 单批次抽取的总微升数（必须 `> 0`） |
| `requiresDry` | `bool` | 是否要求瓶内挥发物总量不超过 `100 µL` |
| `activeIngredient` | `Chemical` | 用于自动匹配、纯度展示与估价的有效成分 |
| `sprite` | `ShopSpriteReference` | 配方列表预览精灵 |
| `footprint` | `ShapeGrid` | 预留输出盘格子的占格形状 |
| `quote` | `Func<IItemLiquid, long, FinishingQuote>` | 根据损耗后的实际剂量与物品基础价计算档位名与单价 |
| `ApplyExportMachineLoss` | `Action<LiquidReaction, IGameItem>` | 可选（冻结前可写）：覆盖默认的杂质替换损耗逻辑 |
| `PrepareBatch` | `Func<FinishingContext, FinishingBatch>` | 可选（冻结前可写）：完全接管前置检查、抽液、多产物与提交后回调 |

`101-rev4` 在 `FinishingOutput` / `FinishingContext` 中新增 `OutputMergedUses(...)`，支持将产出次数优先合并回输出盘里已有的 `IUseCountItem` 物品，溢出部分再生成新物品。

## 内置干品纯度档位（`ShopChemicalProduct`）

内置的 7 种干品（`dream_dust`、`nightmare_dust`、`caffeine_pill`、`zyanide_pill`、`birth_control_pill`、`fanta_pill`、`pink_alt_injector`）统一按有效成分占比分为 7 档：

| 档位 ID | 有效成分占比 | 价值修正 |
| :--- | :---: | :---: |
| `lab_pure` | `>= 99%` | `+135%` |
| `pharma_grade` | `>= 90%` | `+85%` |
| `near_pharma` | `>= 80%` | `+40%` |
| `street_standard` | `>= 60%` | `0%` |
| `cut_product` | `>= 45%` | `-45%` |
| `junk_grade` | `>= 30%` | `-75%` |
| `starch_grade` | `>= 0%` | `-95%` |

## 代码示例

### 注册自定义成型配方

<<< @/../examples/ChemistryGuide/ChemistryGuideContent.cs#register-finishing-recipe

### 在代码中选定配方并执行一次成型

<<< @/../examples/ChemistryGuide/ChemistryComponents.cs#finisher-usage

## 预期运行结果

源液瓶内有 `4,000 µL` 纯 `herbal_resin`（无挥发物），物品基础价为 `50`，在安装了 **1 个**化学模块（`Loss = 6%`）的成型机上执行 `RunFinisher`：

1. 干燥检查通过（挥发物 `0 µL <= 100 µL`），抽取 `1` 批共 `2,000 µL` `herbal_resin`。
2. 机器损耗：`2,000 × 6 / 100 = 120 µL` `herbal_resin` 被替换为 `120 µL` `physical_contaminant`。
3. 实际有效成分占比为 `1,880 / 2,000 = 94%`（`quote` 判定为 `"高纯胶囊"`，单价 `round(50 × 1.34) = 67`）。
4. 输出盘生成 `1` 个 `chemguide::item/herbal_capsule`（若该物品挂载了 `IFinishedChemical`，会收到 `SetBatch` 写入这批 `2,000 µL` 成分），源液瓶剩余 `2,000 µL`。

## 持久化

槽位与当前选中的配方 ID 保存在 `probablystolen::component/workstation_slots`（版本 `1`，额外字段 `"recipe"`）。内置干品批次数据保存在 `ps::component/dry_chemical_product`（版本 `1`）。

## 相关索引与定义

- [查看 IChemicalFinisher 接口定义](/reference/api/probablyoverhaul-chemistry#ichemicalfinisher)
- [查看 FinishingRecipe 定义](/reference/api/probablyoverhaul-chemistry#finishingrecipe)
- [查看 FinishingContext 定义](/reference/api/probablyoverhaul-chemistry#finishingcontext)
- [查看 FinishingRecipe.Definitions 注册流](/reference/flows/chemistry/#chemical_finishing)

下一节：[净水：物质孔径](/guide/chemistry/purifier/particle-size)
