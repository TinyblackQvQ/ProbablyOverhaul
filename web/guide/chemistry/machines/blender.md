# 搅拌机

搅拌机（`ps::item/blender`，`3×3`，基础价 `200`）用于把挂载了 `IBlendableIngredient` 的固体物品打碎并混入液体容器。它不消耗电力，也不主动加热，混合后的温度直接由 `LiquidThermodynamics.Mix` 决定。

## 槽位布局

总计 `33` 格（索引 `0..32`）：

| 区域 | 槽位索引 | 尺寸 | 接受条件 |
| :--- | :--- | :---: | :--- |
| 液瓶槽 `Bottle` | `0` | 单槽 | 挂载 `ILiquidContainer` 的物品 |
| 原料仓 `Input` | `1..16` | `4×4` | 非容器物品（`Components.Contents == null`）；执行搅拌时筛选挂载 `IBlendableIngredient` 的项 |
| 模块仓 `Modules` | `17..32` | `4×4` | 挂载 `IChemistryModule` 的化学模块（如 `ps::item/chem_module`，`2×2`） |

插入模块仓的 `IChemistryModule` 会把自身的 `IModuleFastening.Stuck` 置为 `true`，锁定后需解除紧固才能取出。

## 化学模块与收率对照

| 已安装模块数 | 成分收率 | 损耗比例 |
| :---: | :---: | :---: |
| `0` | `65%` | `35%` |
| `1` | `80%` | `20%` |
| `2` | `90%` | `10%` |
| `3` | `95%` | `5%` |
| `>= 4` | `100%` | `0%` |

## 执行步骤

点击面板启动按钮或调用 `IBlender.Blend()` 时，机器在主线程依次执行：

1. 校验液瓶槽已放入容器且当前体积低于容量上限（读取 `ILiquidCapacity`，缺失时取 `int.MaxValue`）。
2. 收集原料仓中存活且挂载 `IBlendableIngredient` 的物品。
3. 逐件按当前收率缩放每种化学物质：`amount = (solidAmount × yieldPercent + 50) / 100`（四舍五入至最近整数微升）。
4. 调用 `LiquidThermodynamics.Mix` 与瓶内原液混合；若总体积超过容量上限，按比例抽出超出部分。
5. 写入容器并原子销毁已消耗的原料物品；至少处理 `1` 件后播放 `GameAudio.Blender`。

## 自动搅拌（`101-rev4` 新增）

在 `101-rev4` 中，`IBlender` 新增 `bool AutoBlend` 与 `void SetAutoBlend(bool enabled)`（默认关闭），同时提供右键切换动作并持久化到 `ps::component/blender`。开启后，向液瓶槽或原料仓放入物品时会触发自动搅拌，并在下一帧或固定步长中刷完待处理队列。

## 代码示例

通过 `IBlender` 在代码中触发搅拌（让自定义原料可被搅拌的方式见 [物品转换](/guide/chemistry/reactions/item-conversion)）：

<<< @/../examples/ChemistryGuide/ChemistryComponents.cs#blender-usage

## 预期运行结果

往装有 `100,000 µL` 酒精（`20 °C`）的 `500 mL` 烧瓶所在搅拌机中放入 `2` 份 `chemguide::item/dried_herb`（每份含 `12,000 µL` `herbal_sap`）：

- 安装 **0 个** `ps::item/chem_module` 时：每份按 `65%` 注入 `7,800 µL`，`2` 份共注入 `15,600 µL` `herbal_sap`，`Blend()` 返回 `2`，烧瓶变为 `115,600 µL`。
- 安装 **2 个** `ps::item/chem_module` 时：每份按 `90%` 注入 `10,800 µL`，`2` 份共注入 `21,600 µL`。
- 安装 **4 个** 时：无损耗，完整注入 `24,000 µL`。

## 持久化与扩展点

- 槽位内容持久化键：`probablystolen::component/workstation_slots`（版本 `1`）。
- 化学模块锁定状态键：`ps::component/chem_module_fastening`（版本 `1`）。
- `101-rev4` 自动搅拌开关键：`ps::component/blender`（版本 `1`）。
- 物品定义类型为 `WorkstationDefinition`，可通过 `AcceptsInputHandler` 与 `CanExportHandler` 定制槽位准入与导出规则。

## 相关索引与定义

- [查看 IBlender 接口定义](/reference/api/probablyoverhaul-chemistry#iblender)
- [查看 IChemistryModule 接口定义](/reference/api/probablyoverhaul-chemistry#ichemistrymodule)
- [查看 IBlendableIngredient 接口定义](/reference/api/probablyoverhaul-chemistry#iblendableingredient)
- [查看内置物品目录中的 blender](/reference/catalog/items)

下一节：[化学机器：加热板](/guide/chemistry/machines/heating-plate)
