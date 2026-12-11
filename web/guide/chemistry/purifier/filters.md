# 过滤器

过滤器都实现 `IWaterFilter` 契约，核心方法为 `Action Prepare(IItemLiquid sample, Func<Chemical, int, int> convert)`：先在待写入的液体副本上按规则提出移除量，并返回一个**延迟磨损回调**——只有当目标容器真正提交写入后，才会扣减滤芯耐久。

## 进水过滤与工具 / 槽位过滤的区别

- **进水滤芯（`IInletWaterFilter`）**：继承自 `IWaterFilter`，可装入容器的单格插座 `WaterFilterSocket`（例如启用了 `FilterSocket = true` 的 `ps::item/water_pitcher`，容量 `3,000 mL`）。倾倒、[水分收集器](/guide/chemistry/purifier/moisture-farm)注水或补水包灌装时，`LiquidTransfer.FilterIncoming` 会先过滤传入的 `portion` 副本（被截留的污染物直接从液体中扣除），提交成功后再扣耐久。
- **紫外线除菌工具（`ps::item/uv_filter`）**：`5×1`，基础价 `150`，无耐久限制。作为 `IItemTargetTool` 直接对容器使用时，把全部 `microbe` 转为等量 `water`（在 `101-rev4` 中同时清零 `catalytic_culture`）。
- **养殖箱滤芯槽**：`RasMachine` 直接调用槽位内的 `IWaterFilter`，并将移除的污染物转换为水。

## `WaterFilterContent.Cartridge` 可配置项

注册标准孔径滤芯最便捷的入口是 `WaterFilterContent.Cartridge(...)`，它会从 `BuiltInFlows.WaterTreatments` 生成 `ParticleSize >= minimumParticleSize` 的 `WaterFilterRule[]`，并自动挂载 `IWaterFilter`、`IInletWaterFilter`、`IWaterFilterRules`、`IWaterFilterWear`：

| 参数 | 类型 | 默认值 | 说明 |
| :--- | :--- | :--- | :--- |
| `id` | `string` / `ResourceId` | 必填 | 物品 ID |
| `height` | `int` | 必填 | 占格高度（宽度由 `width` 控制，默认 `1`） |
| `durability` | `int` | 必填 | 初始与最大耐久点数 |
| `rechargeable` | `bool` | 必填 | 开启后挂载 `IItemProcessor`，每晚自动恢复耐久 |
| `minimumParticleSize` | `int` | `22` | 最小拦截孔径，匹配 `WaterTreatmentRule.ParticleSize >= minimumParticleSize` |
| `recoveryPerNight` | `int` | `50` | `rechargeable == true` 时每晚恢复的耐久点数 |
| `priceByWear` | `bool` | `false` | 按剩余耐久比例动态调整售价 |
| `wearPricing` | `FilterWearPricing?` | `null` | 覆盖磨损估值曲线：`None`、`HalfAtZero`（0 耐久打 5 折）、`LinearToOne`（0 耐久趋近 `1`） |
| `cropCapacity` | `bool` | `false` | 挂载 `IHarvestFilterCapacity`，允许水培收获时根据作物耐久基因重设容量与当前耐久（如 `ps::item/hydroreed_filter`） |
| `filter` | `Predicate<WaterTreatmentRule>` | `null` | 额外的规则筛选谓词 |

`WaterFilterDefinition` 同时公开三个 `HandlerSlot` 供 `OnPostRegister` 扩展：`PrepareHandler`、`OvernightRecoveryHandler` 与 `UnitValueHandler`。

## 内置滤芯对比

| 物品 RID | 占格 | 基础价 | 最大耐久 | 最小孔径 | 夜间再生 | 磨损定价 |
| :--- | :---: | ---: | ---: | :---: | :---: | :--- |
| `ps::item/water_filter` | `1×2` | `25` | `400` | `22` | 无 | `LinearToOne` |
| `ps::item/water_filter_adv` | `1×3` | `350` | `400` | `22` | 每晚 `+50` | `HalfAtZero` |
| `ps::item/uv_filter` | `5×1` | `150` | 无限 | 专项除菌 | — | `None` |

## 过滤与磨损计算

1. 按 `Rules` 顺序遍历，剩余耐久归 `0` 即提前结束。
2. 对每条规则求值得到 `step`（`RequestedMicroliters`、`StepMicroliters`、`CostPerStep`）。
3. 执行 `removed = convert(rule.Matter, step.RequestedMicroliters)`。
4. 实际消耗步数向上取整：`used = (removed + StepMicroliters - 1) / StepMicroliters`，耐久扣除 `used × CostPerStep`（最低钳位到 `0`）。

## 代码示例

注册一根 `1×2`、最小孔径 `15`、耐久 `300`、每晚回复 `40` 点、磨损后最低半价的细孔滤芯（可同时拦截上一节孔径为 `18` 的 `herbal_sap`）：

<<< @/../examples/ChemistryGuide/ChemistryGuideContent.cs#register-filter-cartridge

## 预期运行结果

将新 `chemguide::item/fine_carbon_filter`（耐久 `300`）插入 `chemguide::item/sample_flask` 的进水滤芯槽，倒入含有 `2,400 µL` `herbal_sap`（规则步长 `1000 µL`、每步消耗 `2` 耐久）的水样：

1. 滤芯移除 `2,400 µL` `herbal_sap`。
2. 消耗步数向上取整为 `ceil(2400 / 1000) = 3` 步，扣除耐久 `3 × 2 = 6`，剩余耐久 **`294 / 300`**。
3. 经过一夜结算，耐久回复至 `min(300, 294 + 40) = 300`。

## 持久化

- 滤芯自身：`probablystolen::component/filter`（版本 `1`），字段 `capacity`、`durability`。
- 容器进水插座：`probablystolen::component/water_filter_socket`（版本 `1`），字段 `filter`。

## 相关索引与定义

- [查看 IWaterFilter 接口定义](/reference/api/probablyoverhaul-gameplay#iwaterfilter)
- [查看 IInletWaterFilter 接口定义](/reference/api/probablyoverhaul-gameplay#iinletwaterfilter)
- [查看 WaterFilterContent 辅助类](/reference/api/probablyoverhaul-gameplay#waterfiltercontent)
- [查看 WaterFilterDefinition 定义](/reference/api/probablyoverhaul-gameplay#waterfilterdefinition)

下一节：[净水：水分收集器](/guide/chemistry/purifier/moisture-farm)
