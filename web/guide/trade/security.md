# 柜台治安与违禁品

柜台举报、拔枪射击、违禁品分级、赃物热度、例行搜查、警报器与调查取证均位于 `ProbablyOverhaul.Shop`。策略入口为 **`BuiltInFlows.CounterSecurityPolicies`**（`ps::flow/counter_security_policies`，默认条目 `CounterSecurityPolicyDefinition.DefaultId`）。

## 柜台互动与证据结算

- **`CounterSecuritySession`**（挂载于 `ShopSession`）：提供 `TryAct(player, customer, action)`（`CounterAction`：`Report`、`Draw`、`Holster`、`Shoot`）、`TryArrestForStolenGoods` 与事件源 `CounterActions`。
- **访客配置（`CounterSecurityProfile` / `CounterSecuritySubject`）**：控制 `Arrestable`、`ReportDuringDialogue`、`ForceShootable`、`NonShootable`、`IsSecurityOfficer`、`IsAug`、`ShotCountsAsCapture`、`SurvivesShot`、`ReportFactionChange`（默认 `-6`），以及 `InterceptReport` / `Respond` 回调。
- **默认证据评估（`DefaultCounterSecurityRules.EvaluateEvidence`）**：扫描 `shop.CustomerStock`（跳过玩家持有与锁定存储），违禁等级 `2 / 3 / 4` 分别加赏 `25 / 40 / 60` 并判 `illegal = true`；赃物（`IStolenGoods`）额外加 `Round(customerValue * StolenGoodsRewardRate)`（默认基础赏金 `50`，赃物系数 `0.04`）。
- **默认结算（`ApplyDefaultSettle`）**：
  - `WantedCapture`：`+bounty`、`+5` 安保声望，写入 `StoryFlags["arrested/" + noticeId]`。
  - `IllegalGoods`：`+Reward`、`+Severity` 安保声望，顾客派系扣 `-8`（同派系逐次加深 `-2` 至 `-20`）。
  - `FalseAlarm`：`-8` 安保声望，余额 `>= 100` 时罚 `50`。
  - 击毙 `Aug`：`Clamp(100 + day - augIntroDay, 100, 250)` 赏金，`+8` 安保声望、`+2` 其他主要派系；误杀无辜记录 `ps::crime/manslaughter`（`250 / 500 / 750`）。

<<< @/../examples/MachinesTradeGuide/CustomizeSecurityPolicy.cs

## 违禁品、赃物与扣押规则

- **`IContraband` / `TradeRestrictions`**：公开 `LevelFor(player)`、`HeldRestriction()`、`MaxLevelFor(player)` 与 **`ContrabandMarkup(level, multiplier = 1m)`**（`101-rev4` 提升为公开）。基础溢价：`1 → 35%`、`2 → 70%`、`3 → 100%`、`>= 4 → 150%`（持有效 1..3 级许可售出时减半）。
- **赃物热度（`IStolenGoods`）**：标记失窃时按 `DefaultUnitValue` 设初始热度：`<=17 → 0`、`<50 → 25`、`<85 → 50`、`<140 → 75`、`>=140 → 100`；收购折价按档位 `<=25 / <=50 / <=75 / >75`（`band 1..4`）扣除 `5 + 5 * band`%。可用 `101-rev4` 的 [重打包机](/guide/machines/repackager) 夜间降热。
- **扣押分类（`IShopSeizureRules`）**：`Protected`（`inspection_concealed` 或 `ISeizureProtectedStorage.ProtectsContents`）、`Take`（`seizable` 或非受保护/文书/容器/机器且估值 `> 0`），其余返回 `SearchContents` 递归检查。

## 例行搜查、警报器与调查记录

- **例行搜查（`ps::customer/securityInspector`）**：贿赂金额 `Clamp(100 + 2 * day - 2 * secRep, 40, 400)`（`101-rev4` 乘以 `InspectorBribeMultiplier`）。赃物按 `Heat%` 被识破；最高违禁级别 `>= 4` 逮捕（或触发 `ps::network_upgrade/security_grace`）、`3` 罚款、`2` 没收、`1` 警告。
- **警报器（`ps::item/security_alarm`）**：`3×3`，价 `150`（槽 `0` 电池、`1..35` 模块仓、`36` 便签）；`Cost = Clamp(4 - 4 * Eff / 100, 0, max)`，`Chance = max(0, 50 + Perf)`。可插 `IAlarmTransmitter` 发射器模块（如 `ps::item/alarm_module_transmitter`）。
- **调查账本（`ShopInvestigation`）**：记录 `fencing`、`drug`、`weapon`、`card`、`contraband`、`other`、`bribery`、`manslaughter`、`fraud`、`endangerment` 罪行值。每晚 `BribeTracker - 5`（达到 `250` 记 `250` 贿赂罪）；`Evidence < 80` 时每项罪行 `-20`；按 `Outstanding` 每日增长证据 `0 / 2 / 6 / 9 / 12 / 20 / 33`（`101-rev4` 乘以难度 `CrimeGainMultiplier` / `EvidenceGainMultiplier`）。

## 持久化

- `ItemProvenance`：`ps::component/provenance`（v1，`heat`）。
- `alarm_module_transmitter`：`ps::component/alarm_transmitter`（v1，`faction`、`switched`）。
- `ShopInvestigation`：`probablystolen::component/shop_investigation`（宿主状态，`history`、`evidence`、`inspectionCountdown`、`bribe_tracker`、`values`）。

## 相关页面

- [通缉公告与抓捕](/guide/trade/wanted)
- [仓储协调器与打包机](/guide/machines/repackager)
- [枪械订单与许可芯片](/guide/manufacturing/firearms/orders-and-permits)
- [查看店铺与治安注册流](/reference/flows/commerce/shop)
