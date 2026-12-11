# 水分收集器

水分收集器（`ps::item/moisture_farm`，`3×3`，基础价 `350`）在夜间从空气中冷凝取水并注入输出容器。当玩家同时运行多台水分收集器时，它们会共享空气湿度并摊薄单台产量。

## 槽位布局

总计 `38` 格（索引 `0..37`）：

| 区域 | 槽位索引 | 接受条件 |
| :--- | :--- | :--- |
| 电池槽 | `0` | 挂载 `IItemPower` 的供电物品 |
| 模块仓 `Modules` | `1..35` | 通用机器模块（读取 `Performance`、`Efficiency`、`Quality`） |
| 输出容器槽 `Bottle` | `36` | 同时挂载 `ILiquidContainer` 与 `ILiquidCapacity` 的容器 |
| 便签槽 `Note` | `37` | `ps::item/postit` |

同时装入电池与输出容器时，外观自动切换为 `"collecting"` 贴图变体。

## 共享空气与产水公式

在夜间服务阶段 `Shop.Night.Normal` 开始之前（`RegBefore` 钩子），系统先统一扫描玩家持有物品中所有具备运行条件（输出容器有空位且电池满足耗电）的水分收集器，记录总台数 `farms = max(1, running)`，确保同一晚所有机器看到的共享台数一致。

- **能耗**：`cost = Clamp(6 - 6 × Efficiency / 100, 0, int.MaxValue)`（基础每晚耗电 `6`）。
- **单台收集量**：`output = Clamp(round(850,000 × (1 + Performance / 100) / (1 + (farms - 1) × 0.25)), 0, int.MaxValue)` µL。
  - 1 台运行：`850,000 µL`（效率 `100%`）
  - 2 台同时运行：每台 `680,000 µL`（效率 `80%`，合计 `1,360 mL`）
  - 3 台同时运行：每台 `566,667 µL`（效率 `67%`，合计 `1,700 mL`）
  - 5 台同时运行：每台 `425,000 µL`（效率 `50%`，合计 `2,125 mL`）
- **产出水质等级**：以 `score = 50 + Quality` 映射到内置 `WaterStock` 等级（默认 `Quality = 0` 时得 `50`，对应等级 `3` `ghostwater`）：

| `50 + Quality` 区间 | 等级编号 | 水质档位 |
| :--- | :---: | :--- |
| `< 0` | `5` | `gutterflow` |
| `0..49` | `4` | `rustwater` |
| `50..99` | `3` | `ghostwater` |
| `100..149` | `2` | `basewater` |
| `150..199` | `1` | `high_quality_water` |
| `>= 200` | `0` | `pure_water` |

## 夜间写入流程

1. 实际取水量 `amount = min(freeSpace, output)`，确认 `amount > 0` 且电池可支付 `cost`。
2. 按计算出的水质等级构造样本 `portion`，读取实际纯度。
3. 若输出容器已有 `IWaterQualityLabel` 且原有体积 `start > 0`，按体积加权平均得出新的标签纯度：`(start × displayPurity + amount × samplePurity) / (start + amount)`。
4. **联动进水过滤**：调用 `LiquidTransfer.FilterIncoming(bottle, portion)`。如果输出槽放的是装有进水滤芯的 `ps::item/water_pitcher`（`3,000 mL`）或自定义带 `WaterFilterSocket` 的容器，冷凝水会在入瓶前直接完成过滤。
5. 调用 `LiquidThermodynamics.Mix` 混入原液并原子扣电；成功后提交滤芯磨损、写入未暴露标签（`exposed = false`），并触发 `ModuleAffixes.AfterRun`。

## 预期运行结果

单独运行 `1` 台无模块的水分收集器，输出槽放着空的 `ps::item/water_pitcher`（容量 `3,000 mL`，内置 `ps::item/water_filter` 耐久 `400`），电池电量充足：

1. 共享空气计数 `farms = 1`，单晚收集 `850 mL` 等级 `3`（`ghostwater`，纯度约 `96%..98%`）水样，扣除 `6` 点电量。
2. 这 `850 mL` 水样入壶前先经过 `water_filter` 过滤掉孔径 `>= 22` 的杂质，再扣减对应耐久。
3. 水壶标签更新为混入前的未暴露纯度读数。

## 相关索引与定义

- [查看夜间服务注册流](/reference/flows/commerce/shop)
- [查看内置物品目录中的 moisture_farm](/reference/catalog/items)
- [查看过滤器与进水插座机制](/guide/chemistry/purifier/filters)

下一节：[净水：净水器](/guide/chemistry/purifier/purifier-machine)
