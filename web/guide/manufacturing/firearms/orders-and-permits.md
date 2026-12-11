# 枪械订单与许可芯片

枪械委托、供应商扩充与持枪许可系统位于 `ProbablyOverhaul.Shop`。基础版本开放 `BuiltInFlows.EquipmentOrders`、`ICartridgeFamily` 与 `ITradePermits`；`101-rev4` 将 `EquipmentCommission`、`EquipmentSuppliers`、`FirearmLicensing` 等提升为公开类型，并新增 `7` 条策略与内容注册流以支持派系折价订单、以物代酬订单、保底芯片池与供货概率定制。

## 注册枪械订单（`BuiltInFlows.EquipmentOrders`）

`EquipmentOrderDefinition` 描述一条顾客购枪委托，内含 `Reward`、可选口径族 `Cartridge`（`ps::cartridge_family/{light_pistol, heavy_pistol, revolver, shotgun}`，`101-rev4` 新增 `launcher`）及若干 `Requirement(metric, threshold, bonus)`（`bonus == 0` 为必选、`> 0` 为额外奖励，判定采用**严格大于 `>`**）：

<<< @/../examples/ManufacturingGuide/RegisterGunOrder.cs

- **报酬公式**：`Reward(b) = Clamp(Round(b * max(0, 100 + weaponPct + firearmPct + RetailMarkupPercent) / 100), 0, long.MaxValue)`，附带 `0..10` 随机小费。服务维修单基础价为 `30 / 60 / 100`；`best` 订单按 `MarketPrice + Round(MarketPrice / 2)` 计。
- 内置 `19` 条订单模板，分属 `ll_gun_buyer`（`basic_*`，7 条）、`merc_gun_buyer`（`mid_*`，6 条）与 `ul_gun_buyer`（`high_*`，6 条）。

## `101-rev4` 订单变体与扩展注册流

在 `101-rev4` 中（除非 `visit.Data["noOrderVariant"] == true`），生成委托时按 `15%` 抽取**派系折价订单**（接受后各奖励行按 `× 0.75` `ToEven` 折算，零件费不打折，返还声望 `max(1, Round(fullRewardLines / 100.0))`）；否则按 `15%` 抽取**以物代酬订单**（`Payment = 0`，选购额度为 `Round(credits * 1.15)`，并可随几率摆出精密工具或玩家未拥有且未录入可编程芯片的打印芯片）。

| `BuiltInFlows` 流名（`101-rev4`） | 定义类型 | 用途 |
| :--- | :--- | :--- |
| `GunOrderFactions` | `GunOrderFactionDefinition` | 参与派系订单的势力与身份装配（内置 `black_market`、`revolution`、`security`） |
| `GunModCalibers` | `GunModCaliberDefinition` | 为自带额外口径的配件绑定后续弹药需求（内置 `gl` → `launcher`） |
| `GunOrderRewardChips` | `GunOrderRewardChipDefinition` | 以物代酬订单的芯片奖励池（内置 `24` 枚常规枪匠芯片 + `18` 枚复装芯片） |
| `GunOrderBulkGoods` | `GunOrderBulkGoodDefinition` | 以物代酬订单的加权大宗货池（废铁、枪件、旧弹壳、塑料、底火、火药） |
| `GunOrderRegisteredGuns` | `GunOrderRegisteredGunDefinition` | 按 `Tier`（`1..3`）登记服务单与持有检查枪械列表 |
| `EquipmentSupplyPolicies` | `EquipmentSupplyPolicyDefinition` | 覆写额外枪械概率、供应商送货延迟、材料档位天数（`{15, 40, 75}`）与引入回调 |
| `PermitGuaranteedChips` | `PermitGuaranteedChipDefinition` | 各级持枪许可在枪匠处保底提供的打印芯片（`T1` 6 枚、`T2` 5 枚、`T3` 2 枚） |

## 持枪许可与 `ITradePermits`

- 网络升级：`ps::network_upgrade/retired_gunsmith`（`650`）、`gun_permit_i`（`300`，赠 `sign_firearm`）、`gun_permit_ii`（`600`）、`gun_permit_iii`（`900`，赠 `sign_firearm_heavy`）。
- 开门（`ShutterOpened`）时安保声望达到 **`20 / 50 / 80`** 发放对应 `permit_gun_1..3`（覆盖 `firearm`、`ammunition`、`firearm_frame`，`101-rev4` 经 `FirearmLicensing.CoverSecuritySupply` 同步覆盖 `security_supply`）；跌破 **`0 / 30 / 60`** 时由 `ps::customer/permit_officer` 吊销。
- 外部模组通过宿主组件 `ITradePermits`（`Has`、`Covers`、`Set`、`Changed`）查询或修改许可。

## 持久化

- 委托状态：`ShopVisit.Data["probablystolen::component/equipment_order"]`（`JObject`，`101-rev4` 增派系与以物代酬字段）。
- 以物代酬货架库存（`101-rev4`）：`probablystolen::component/equipment_reward_stock`。
- 玩家贸易许可：`probablystolen::component/trade_permits`（`{ "permits": [{ "category", "level" }] }`）。

## 相关页面

- [枪械插槽与外观定位](/guide/manufacturing/firearms/sockets)
- [弹药复装](/guide/manufacturing/firearms/reloading)
- [查看枪械与战术装备注册流（`101-rev4` 含枪械委托子板块）](/reference/flows/firearms/)
