# 金属材料与纯度

冶炼产出的金属锭通过 `MetalMaterial`（位于 `ProbablyOverhaul.Manufacturing`）记录纯度档位 `MetalPurity`（`0..5`）。纯度同时影响金属锭基础估值、3D 打印近战武器/枪械机匣的质量加成、零件打印产出数量，以及弹药复装芯片的铸造倍率。

## 纯度档位与全系统倍率对照

| 枚举值 | 数值 | 金属锭价格修正 `IngotValue.PurityModifiers` | `ps::item/metal_ingot` 估值（基础价 `50`） | 3D 打印质量加成 `MetalQualityBonuses` | 零件打印产量 `MetalYieldCounts` | 复装芯片用量倍率 `IngotUnitsPercent`（`101-rev4`） |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| `VeryLow` | `0` | `-25%` | `38` | `-30` | `2` | `70%` |
| `Low` | `1` | `-15%` | `42` | `-20` | `3` | `80%` |
| `Fair`（默认） | `2` | `0%` | `50` | `0` | `3` | `100%` |
| `High` | `3` | `+25%` | `62` | `+20` | `4` | `120%` |
| `VeryHigh` | `4` | `+50%` | `75` | `+30` | `4` | `140%` |
| `Perfect` | `5` | `+200%` | `150` | `+100` | `5` | `225%` |

金属锭估值公式为 `clamp(decimal.Round(DefaultUnitValue * (100m + PurityModifiers[(int)Purity]) / 100m), 0, long.MaxValue)`（银行家舍入 `ToEven`）。

## 关键接口与组件

| 类型 | 关键成员 | 说明 |
| :--- | :--- | :--- |
| `IMetalMaterial` / `MetalMaterial` | `Purity`（`get; set;`，主线程校验 `0..5`） | 挂载在金属锭等可冶炼原料上的纯度组件 |
| `IngotValue` | `PurityModifiers`、`UnitValue` | 实现 `IItemUnitValue` 与 `IItemInfoProvider`，按纯度档位计算售价并显示分级 |
| `IPrintMaterialRecord` / `PrintMaterialRecord`（`101-rev4`） | `HasRecord`、`Materials`、`GetCount(itemId)`、`SetMaterials`、`CopyFrom`、`Clear`、`StampShare(item, batchTotals, index, total)` | 记录 3D 打印实际消耗的批次原料份额，供枪械无损拆解返还差额 |
| `ReactorRepairMaterial` | 构造 `(int restore, int maximumLoss)` | 反应堆修补工具基类；内置 `ps::item/junk` 为 `(30, 5)`，`ps::item/scrap_metal` 为 `(60, 0)` |

`PrintMaterialRecord.StampShare` 对第 `outputIndex`（从 `0` 起）件产物按 `total / totalOutputs + (outputIndex < total % totalOutputs ? 1 : 0)` 均摊记录批次原料。

## 代码示例

<<< @/../examples/ManufacturingGuide/AlloyIngot.cs

## 持久化

- `MetalMaterial`：`ps::component/metal_material`（版本 `1`），字段 `purity`（`0..5`）。
- `PrintMaterialRecord`（`101-rev4`）：`ps::component/print_material_record`（版本 `1`），字段 `materials`（物品完整 RID 到正整数数量的映射；空时输出 `{}`）。

## 相关页面

- [熔炉](/guide/manufacturing/furnace)
- [打印程序](/guide/manufacturing/printing/programs)
- [枪械拆解](/guide/manufacturing/firearms/disassembly)
- [本地反应堆与升级](/guide/machines/reactor)
- [查看 MetalMaterial 定义](/reference/api/probablyoverhaul-manufacturing#metalmaterial)
