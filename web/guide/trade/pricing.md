# 物品交易与定价

物品估值、购入成本记录、破旧折价、制造商归属与售后反馈共同构成柜台交易基础（主要位于 `ProbablyOverhaul.Trading`、`ProbablyOverhaul.Gameplay` 与 `ProbablyOverhaul.Shop`）。

## 估值与基础契约

| 类型 | 核心成员 | 说明 |
| :--- | :--- | :--- |
| `TradeValue` | `Estimate(item)`、`ExplainIntrinsic(item, record)`、`Of(item)` | 只读估算入口；`Of(item)` 递归汇总 `item.UnitValue` 与 `ITradeContents` 子物品并钳位至 `0..long.MaxValue` |
| `IItemValueBasis` | `BaseValue`、`ExplainValue(record)` | 向估值明细暴露基础价与调整项（`TradePriceLine(label, amount, percentage)`） |
| `INotForResale` | 标记接口 | 禁止玩家在交易中售出 |
| `IItemAcquisition` / `ItemAcquisition` | `LastPurchasePrice`、`RecordPurchase(price)` | 可选状态组件（自动附给缺少它的所有物品），记录最近一次进货价 |
| `IItemCondition` | `Shabby`、`SetShabby(bool)` | 破旧折价按 `Round(BaseValue * max(0, 100 + conditionModifier - (Shabby ? 75 : 0)) / 100)` 计算 |
| `IEditableItemLabel` / `ItemLabelChoice` | `LabelId`、`Title`、`Choices`、`SelectedId`、`TrySelect(choiceId)` | 可篡改标签与配套价值修正（工具契约：`ILabelWriterTool`、`INameWriterTool`、`IMeasuredLabelTool`） |
| `ITradePriceEffects` | `PenaltyPercent`、`SaleMultiplier`、`ExplainPenalty` | 由 `Player` 属性 `ShopPlayerProperties.TradePenaltyPercent`（加法）与 `SaleMultiplier`（乘法）汇总 |
| `ICustomerSaleInspection` | `Inspect(shop, buyer, offer)`、`Resume(shop, buyer)` | 顾客购买前查验挂钩 |

`101-rev4` 变更：柜台交易拒绝玩家已锁定物品（`InventoryOrganization.IsPinned`）；违禁品溢价乘以 `Difficulty.ContrabandMarkupMultiplier`；装液水瓶的瓶壳估值（`IBottledLiquidValuation.ContainerSaleValue`）不叠加市场事件倍率。

## 制造商标签（`BuiltInFlows.Manufacturers`）

在 `BuiltInFlows.Manufacturers` 注册 `ManufacturerDefinition(id, displayColor, params ResourceId[] items)`（冻结前可用 `MatchesHandler` 追加动态匹配规则），`Items` 的 `OnPostRegister` 按**首个命中**挂载共享 `ItemManufacturer` 组件。内置 `17` 家制造商（`101-rev4` 新增第 `18` 家 `ps::manufacturer/armada`，color `#be514c`，用于 `armor_vest_edc`）。

<<< @/../examples/MachinesTradeGuide/RegisterManufacturer.cs

## 售后化学与标签反馈（`BuiltInFlows.TradeFeedbackPolicies`）

默认策略 `TradeFeedbackPolicyDefinition.DefaultId`（`ps::trade_feedback_policy/default`）控制售出饮品、药物、毒物、假酒与虚标水后的次日结算、投诉退货（`ps::customer/chemical_feedback`）与回头客（`ps::customer/chemical_returning_buyer`）：

- **意图映射（`TradeChemicalIntent`）**：`None`、`Hydration`（`ILiquidContainer + IWaterQualityLabel` 自动回退）、`Nutrition`、`Narcotic`、`Medical`、`Poison`、`BirthControl`、`Synaprest`。通过 `SetItemIntent`、`SetEndangermentItem`、`SetPersonalUse`、`SetAlwaysFeedback` 调整。
- **关键默认阈值**：致死毒性 `1000`、中毒 `750`、欣快度 `750 / 1000 / 1600 / 2200`、避孕 `50`、戒断 `1000`、虚标/脏水犯罪与威胁纸条阈值 `2500 mL`（每 `500 mL` 折 `20` 犯罪值，每日衰减 `5 mL`）、劣质化学与危害犯罪步长 `300`、回访概率 `FeedbackLevel * 8%`。
- **退款与回头客预算**：回头客预算 `max(50 + day / 5, paidPrice * 3)`；索赔退款 `max(paid * 2, 50 + min(day, 55))`（不索赔为 `max(paid, 25 + min(day, 55))`），单次声望损失封顶 `-20`。
- 公开四个 `HandlerSlot`：`ImmediateSaleHandler`、`ReviewItemHandler`、`DispatchReactionHandler` 与 `EndangermentItemCheck`。

## 持久化

- `ItemAcquisition`：`ps::component/acquisition`（v1，可选，`{ "price": long }`）。
- `ShabbyItemCondition`：`ps::component/shabby`（v1，`{ "shabby": bool }`）。
- `TradeFeedbackLedger`：`ps::component/trade_feedback`（宿主状态，保存各类累计违规值、待投纸条与待回访记录）。

## 相关页面

- [议价](/guide/trade/bargaining)
- [以物易物](/guide/trade/barter)
- [市场日历与事件](/guide/player-shop/market-calendar)
- [查看交易与市场注册流](/reference/flows/commerce/trade)
