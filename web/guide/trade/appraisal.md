# 物品鉴定

鉴定包含两条相互配合的管线：面向放大镜查验与当面揭假的 **鉴定档案（`AppraisalProfiles` / `IItemAppraisal`）**，以及面向公会委托估价的 **估价等级体系（`AppraisalTypes` / `AppraisalPolicies` / `ShopAppraisal`）**。

## 四条相关注册流

| 注册流（`BuiltInFlows`） | 定义类型 | 用途 |
| :--- | :--- | :--- |
| `AppraisalProfiles` | `AppraisalProfile` / `ItemAppraisalOption` | 按物品 ID 装配可检查选项、缺陷判定（`CheckProblem`）、叠加图层与文字证据；支持 `ConfigurableItemAppraisal` |
| `InspectionGraphics` | `InspectionGraphic`（`Kind == "inspection_layer"`） | 注册自定义程序化绘制的放大镜图层（窗口优先按 RID 查询此流） |
| `AppraisalTypes` | `AppraisalTypeDefinition`（`Kind == "appraisal_type"`） | 注册公会估价委托品类及解锁段位 `UnlockRank` |
| `AppraisalPolicies` | `AppraisalPolicyDefinition`（默认 `ps::appraisal_policy/default`） | 配置各段位费率表、进度增减表、基础费、晋级阈值与 `PreviewHandler` / `SubmittedHandler` |

## 扩展或新建放大镜鉴定档案

<<< @/../examples/MachinesTradeGuide/EditAppraisalProfile.cs

当面质询（`ItemAppraisal.Challenge`）确认造假后会将 `Confronted` 置为 `true`、调用 `Reveal()` 并按 `-15%`（`ps::trade_modifier/inspection`）重新寄售；正确肯认或误判诬告分别使顾客派系好感 `+2` 或 `-2`。

内置档案目标：`ps::item/large_purple_injector`、`ps::item/food_stamp`、`ps::item/packet_red_cigarette`。

## 公会估价评分与费用公式

内置 `3` 个委托品类：`prosthetic_hand`（段位 `0`，保底 `50`）、`ribwich`（段位 `1`，假/损固定 `40`）、`plasma_fuel`（段位 `2`，保底 `90`）。

- **误差定级（`P(pct) = trueValue * pct / 100`）**：
  - `0`（`perfect`）：`P(95)..P(105)`
  - `1`（`excellent`）：`P(90)..P(110)` 内其余值
  - `2`（`good`）：`P(85)..P(115)` 内其余值
  - `3`（`mediocre`）：`P(75)..P(125)` 内其余值
  - `4`（`awful`）：`<= P(75)` 或 `>= P(125)`
- **段位默认参数**：
  - 基础费 `BaseFees`：`{ 20, 40, 60, 100 }`；晋级阈值 `RankThresholds`：`{ 100, 150, 250 }`。
  - 提成费率 `FeeRates`：0 段 `{15,12,10,8,5}%`、1 段 `{18,15,12,10,0}%`、2 段 `{21,18,15,0,0}%`、3 段 `{25,21,0,0,0}%`。
  - 进度增减 `ProgressDeltas`：0 段 `{10,7,5,4,3}`、1 段 `{10,7,5,4,-3}`、2 段 `{10,7,5,-3,-4}`、3 段全 `0`（再乘以难度的 `AppraisalProgressGain` / `Loss`）。
- **验收与打款**：`est` 落在 `P(50)..P(150)`、`rate > 0` 且不耐烦值 `< 100` 时接受，支付 `BaseFees[rank] + est * rate / 100`。每次拒收 `impatience += 49`，第 3 次（`>= 100`）离店（`101-rev4` 额外调用 `shop.WithdrawStock()`）且 1 段以上额外扣 `5` 进度。
- **证书招客**：`ps::item/cert1..cert4` 吸引 `ps::customer/scavAppraisalRandom`，概率 `min(100, {33,42,48,55}[rank] * (2 + min(MissedDisplayVisits, 10)) / 2)`%（`101-rev4` 在 `IDisplayVisitor` 新增默认方法 `ChanceSuffix`，有漏访时返回 `"*"`）。只读预览入口：`ShopAppraisal.TryPreviewEstimate`。

## 持久化

- `ConfigurableItemAppraisal`：`ps::component/configurable_appraisal`（v1，`claimed`、`confronted`）。
- 内置品证组件（均 v1）：`ps::component/prosthetic_hand`、`ribwich_evidence`、`plasma_evidence`、`immunivax`。
- 进度旗标（`StoryFlags`）：`appraisal.{member, invitation, rank, progress, promotionDay, declined}`、`appraisal.blocked/<typeFullId>`。

## 相关页面

- [悬浮提示](/guide/foundation/tooltips)
- [物品交易与定价](/guide/trade/pricing)
- [查看鉴定注册流](/reference/flows/commerce/appraisal)
