# 以物易物

易物包含两条互补体系（均位于 `ProbablyOverhaul.Shop`）：柜台访客的一对一物物交换（`CounterBarter` / **`BuiltInFlows.BarterStock`**），以及黑市垃圾桶式的地下兑换通道（**`UndergroundExchangeOffer.Definitions`**）。

## 柜台易物（`CounterBarter` 与 `BuiltInFlows.BarterStock`）

- **`CounterBarter`**：实现 `ICounterBarterOffer`、`ICounterItemObserver` 与 `ITradeConversation`，调用 `.Attach()` 挂载到 `ShopVisit`。支持多套可选方案切换（`TryCycleOffer(offset)`）、免费赠礼（`isFreeReward = true`）以及由 `CounterBarterGoods` 托管的柜台展示物。
- **宿主结算入口**：`shop.TryAcceptCounterBarter(payments, moveToCounter)`、`shop.TrySettleCounterBarter(selectPayments, moveToCounter)`、`shop.PlaceCustomerProperty`、`shop.TryWithdrawCustomerProperty`，以及 `writer.Shop.CollectBarterReward`（`HandlerSlot`）。
- **`BuiltInFlows.BarterStock`**（`ps::flow/barter_stock` → `BarterStockCatalog`）：登记可按 `Order` 排序、按 `ChancePercent`（`0..100`）抽取的 `BarterStockOption`（支持 `ChooseItems`、`DrawState`、`ConfigureItem` 三个 `HandlerSlot`）。内置 `36` 条配置，覆盖 `normalFoodBarter`（3）、`storyFoodBarter`（3）、`addictBarter`（6）与 `addictGeneralBarter`（24）。

## 地下兑换（`UndergroundExchangeOffer.Definitions`）

流 ID 为 `ps::flow/underground_exchange`，按 `Priority` **降序**匹配：

- 内置 `14` 条兑换单：`7` 条常驻（`smuggler`、`dream_dust`、`filters`、`modules`、`command_card`、`poison`、`ammunition`）与 `7` 条每周促销（每 `night.Day % 7 == 0` 随机轮换至多 `3` 条：`medical`、`medical_supplies`、`security`、`engineering`、`seeds`、`market_favor`、`immunivax`）。
- 每完成一次兑换固定授予黑市声望 `0.1875 + offer.MarketReputation`（`75 / 400`）；跳过带有 `ps::category/retained_in_trash` 分类的物品；`ShopReputationProperties.MarketContrabandRefused` 开启时暂停。
- `101-rev4` 新增可选属性与构造尾参 `RequiredItemIds`，支持直接扣除破解空白密钥卡（`IMultiLockKeycard` / `IReservableKeycard`）中的对应门禁充能（第二轮允许 `Command` 通配）。

<<< @/../examples/MachinesTradeGuide/RegisterBarterAndExchange.cs

## 持久化

- `CounterBarter`：`visit.Data["probablystolen::component/counter_barter"]`（`introduced`、`index`、`completed`、`reply.index`）。
- `CounterBarterGoods`：`ps::component/counter_barter_goods`（`completed` 或 `items`）。
- 地下兑换宿主状态：`ps::component/underground_exchange`（`unlocked`、`settled`、`featured`）。

## 相关页面

- [物品交易与定价](/guide/trade/pricing)
- [破解空白密钥卡](/guide/manufacturing/printing/hacked-keycard)
- [查看交易与市场注册流](/reference/flows/commerce/trade)
