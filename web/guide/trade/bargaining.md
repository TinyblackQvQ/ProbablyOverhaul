# 议价

柜台议价由 **`CustomerBargaining`**（实现 `IBargaining`、`IBargainForecast`、`IVisitPressure`、`IBargainDialogue`，位于 `ProbablyOverhaul.Trading`）与策略流 **`BuiltInFlows.BargainingRules`**（`ps::flow/bargaining_rules`，默认条目 `BargainingRulesDefinition.DefaultId`）驱动；一次性分析加成则保存在 `ShopVisit` 的 `BargainAnalysis` 组件上。

## 可用话术（`BargainOffer`）与合法幅度

| 方向 / 话术 | 合法 `percent` | 互斥与前置条件 |
| :--- | :---: | :--- |
| `Discount` / `Markup`（卖给顾客） | `10, 25, 50, 75` | 每次来访二选一（受胁迫 `Coerced` 时禁 `Discount`） |
| `BuyingDiscount` / `BuyingMarkup`（向顾客收购） | `10, 25, 50, 75` | 每次来访二选一（受胁迫 `Coerced` 时禁 `BuyingMarkup`） |
| `Blackmail`（勒索） | 仅 `20` | 不可对警官使用；非通缉目标必败且 `50%` 离店 |
| `Threaten`（威胁） | 仅 `20` | 需已解锁 `ShopStoryContent.AugIntroduced`；不可对警官使用；义体目标必成 |

## 价格倍率、成功率与声望公式

- **价格倍率 `PriceFactor`**：记 `adj = buying ? (BuyingMarkup - BuyingDiscount) : (Markup - Discount)`、`sign = buying ? -1 : 1`，则 `factor = (1 + adj / 100) * (1 + sign * Blackmail / 100) * (1 + sign * Threaten / 100)`。
- **默认成功率与离店率（`ComputeDefaultOdds`）**：
  - `Discount` / `BuyingMarkup` 恒为 `(100, 0)`；`Threaten` 对义体 `(100, 0)`、非义体 `(0, 50)`；`Blackmail` 对非通缉 `(0, 50)`；常规议价对义体 `(0, 0)`。
  - `bonus = standing / (Blackmail ? 4 : 6)`（负值加倍）；市场事件访客额外 `+15`。
  - `threshold = (Blackmail ? 60 : 100 - 2 * percent) + bonus + (visit.GetBargainBonus() ?? 0)`。
  - `Accept = AlwaysRejectBadBargain ? 0 : Clamp(threshold, 0, 100)`。
  - `Leave = (Blackmail || StaysAfterFailedBargain) ? 0 : Clamp(100 - max(Accept, Round(100 - 1.2 * percent + bonus)), 0, 100)`。
- **预算与声望影响**：成功 `Discount` 让可协商预算 `+percent * 2`，成功 `Markup` 按 `{10: -10, 25: -15, 50: -20, 75: -25}` 缩减预算；诬告失败扣好感 `-10`（离店）或 `-7`（留店），普通被拒离店扣 `-3`、施压失败留店扣 `-5`。`Threaten > 0` 时 `ReputationFactor` 归 `0`。

## 覆写议价规则

<<< @/../examples/MachinesTradeGuide/OverrideBargainingOdds.cs

对单次来访施加探测/分析加成时，调用 `visit.TryApplyBargainAnalysis(bonus, consume)`（每次来访仅限一次，即使 `bonus == 0` 也会执行 `consume`）。

## 持久化

- 议价记录：`visit.Data["bargain"]`（各 `BargainOffer` 名称对应 `0` 或已接受百分比，另存 `lines` 与 `leave`）。
- 议价分析：`ps::component/bargain_analysis`（`ShopVisit` 宿主状态，`{ "bonus": int }`）。

## 相关页面

- [物品交易与定价](/guide/trade/pricing)
- [顾客定义与来访](/guide/player-shop/customers)
- [查看交易与市场注册流](/reference/flows/commerce/trade)
