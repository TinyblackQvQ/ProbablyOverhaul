# 物品转换

化学反应并不限于“液体变液体”。在游戏流程里，固体原料需要先进入液体容器，提纯干燥后的浓缩物又要导出为独立成品物品。框架围绕 **`IBlendableIngredient`** 契约打通了这条双向链路：

```mermaid
flowchart LR
  Solid["固体物品\n挂载 IBlendableIngredient"] -->|直接对容器使用 IItemTargetTool| Liquid["液体容器\nILiquidContainer"]
  Solid -->|放入搅拌机按模块收率打碎| Liquid
  Liquid -->|经成型机 FinishingRecipe 导出| Product["成品干品\nIFinishedChemical"]
  Product -.继承 IBlendableIngredient，可回溶.-> Liquid
```

## 三种固液转换途径

| 途径 | 触发方式 | 损耗规则 | 典型内置案例 |
| :--- | :--- | :--- | :--- |
| 可溶物直接投入 | 将挂载 `IItemTargetTool` 的固体拖到液瓶上使用 | 无收率损耗；容器余量不足时先按比例置换掉多余旧液，再并入新成分并销毁固体物品 | `ps::item/water_tablet`（`15,000 µL` 氯）、`ps::item/nutrient_tablet`（`15,000 µL` 矿物质） |
| 搅拌机粉碎注入 | 放入 [搅拌机](/guide/chemistry/machines/blender) 输入格并启动 | 按安装的化学模块数量换算收率（`65%` 到 `100%`）；混合后超出容量的部分按比例溢出 | 各类采收作物、药片、干粉回溶 |
| 成型机批量导出 | 将干燥后的浓缩液放入 [成型机](/guide/chemistry/machines/finisher) 压制 | 按化学模块数量以 `physical_contaminant` 替代损耗占比（`12%` 到 `0%`） | `ps::item/dream_dust`、`ps::item/caffeine_pill` 等 |

## 核心接口

- `IBlendableIngredient`：只有一个只读属性 `IComposableMatter Composition`，声明该物品对应的等效化学组成与体积。
- `BlendableIngredient`：实现了 `IBlendableIngredient` 与 `ISharableComponent` 的内置包装类，适合挂在成分固定的物品定义上跨实例复用。
- `IFinishedChemical`：继承自 `IBlendableIngredient`，用于成分随批次纯度变化的成品药丸或粉末，因此所有成型成品都能直接重新投进搅拌机再次溶解。

## 代码示例

### 第一步：编写可溶目标工具组件

实现 `IItemTargetTool` 读取物品自身的 `IBlendableIngredient.Composition`，在目标容器空间不足时用 `LiquidPortion.Withdraw` 腾出体积，再经 `LiquidThermodynamics.Mix` 混入并原子销毁原固体：

<<< @/../examples/ChemistryGuide/ChemistryComponents.cs#custom-dissolver

### 第二步：注册可搅拌与可溶解的固体原料

在 `BuiltInFlows.Items` 中为 `chemguide::item/dried_herb` 挂载 `BlendableIngredient` 共享组件（含 `12,000 µL` 的 `herbal_sap`），同时挂载上面的 `SimpleDissolver`：

<<< @/../examples/ChemistryGuide/ChemistryGuideContent.cs#register-blendable-item

如果你希望原料必须经过搅拌机处理而不能直接溶于瓶中，省略 `builder.Add<IItemTargetTool>(new SimpleDissolver())`，只保留 `SetSharedComponent<IBlendableIngredient>` 即可。

## 预期运行结果

假设目标容器容量为 `500,000 µL`，当前装有 `495,000 µL` 纯水（`20 °C`），对它使用 `1` 份 `chemguide::item/dried_herb`（`12,000 µL` 的 `herbal_sap`，`20 °C`）：

1. 溢出量为 `495,000 + 12,000 - 500,000 = 7,000 µL`。
2. 系统先从目标容器按比例抽出 `7,000 µL` 水，剩下 `488,000 µL`。
3. 混入 `12,000 µL` 的 `herbal_sap`，容器最终满载 `500,000 µL`（水 `488,000 µL` + 草本汁液 `12,000 µL`）。
4. 目标容器提交成功后，`dried_herb` 物品被销毁；若把同一份 `dried_herb` 放进 0 模块的搅拌机，则按 `65%` 收率只注入 `7,800 µL` 的 `herbal_sap`。

## 相关索引与定义

- [查看 IBlendableIngredient 接口定义](/reference/api/probablyoverhaul-chemistry#iblendableingredient)
- [查看 IFinishedChemical 接口定义](/reference/api/probablyoverhaul-chemistry#ifinishedchemical)
- [查看搅拌机用法与收率表](/guide/chemistry/machines/blender)
- [查看成型机与 FinishingRecipe](/guide/chemistry/machines/finisher)

下一节：[化学反应：热交换反应](/guide/chemistry/reactions/thermal)
