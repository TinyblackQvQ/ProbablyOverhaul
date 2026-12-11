# 瓶子打印机

瓶子打印机（`ps::item/bottle_printer`，`2×3`，基础价 `100`，位于 `ProbablyOverhaul.Manufacturing`）与 3D 打印机不同，是**即时手动出料**设备：点击按钮先在输出盘找到首个空槽放入新瓶，再扣除电量（扣电失败则自动回滚）。所有配方统一注册在 **`BuiltInFlows.BottlePrinterRecipes`**（`ps::flow/bottle_printer_recipes`），按 `(RequiredUpgrades, SortOrder, Id.FullId)` 排序。

## 槽位与扩容规则（共 `25` 格）

- `0`：电池槽（`IItemPower`）。
- `1..24`：`BottleTrays.Output`（`6×4`，接受 `ILiquidContainer`）。底层步幅固定为 `6` 列；可用与可见宽度按 `OutputWidth = min(6, 3 + UnlockedCount)` 随升级扩展：`0..2` 次升级为 `4` 列、`3..8` 次为 `5` 列、`9+` 次为 `6` 列。
- 向设备投入 `ps::item/common_electronic` 触发 `TryExpand(material)`：消耗 `1` 份电子零件、`Upgrades + 1`，并将零件售价累计到 `AddedValue`（上限 `MaxUpgrades = max(9, max(RequiredUpgrades))`）。

## 内置配方对照

| 配方 RID（`ps::bottle_recipe/<id>`） | 产出物品 | 所需升级数 | 耗电（`100-rev13`） | 耗电（`101-rev4`） |
| :--- | :--- | :---: | :---: | :---: |
| `small` | `ps::item/small_bottled_water` | `0` | `4` | `4` |
| `normal` | `ps::item/bottled_water` | `3` | `6` | `5` |
| `large` | `ps::item/large_bottled_water` | `9` | `11` | `9` |

`101-rev4` 中默认 `CreateBottleHandler` 还会对新瓶调用 `IItemCondition.SetShabby(true)`。

## 注册新配方

<<< @/../examples/ManufacturingGuide/RegisterBottleRecipe.cs

`BottlePrinterRecipeDefinition` 公开 `CreateBottleHandler` 槽位；`BottlePrinterDefinition` 公开 `PrintHandler`、`TryExpandHandler` 与 `AcceptsInputHandler` 三个 `HandlerSlot`。

## 持久化

- `BottleTrays`：`probablystolen::component/workstation_slots`（版本 `1`）。
- `BottlePrinter`：`ps::component/bottle_printer`（版本 `1`），字段 `upgrades`、`addedValue`。

## 相关页面

- [容器](/guide/chemistry/containers)
- [3D 打印机](/guide/manufacturing/printing/printer)
- [查看制造注册流](/reference/flows/industry/manufacturing)
- [查看 BottlePrinterDefinition 定义](/reference/api/probablyoverhaul-manufacturing#bottleprinterdefinition)
