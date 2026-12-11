# 店铺会话与区域

店铺会话（`ShopSession`，位于 `ProbablyOverhaul.Shop`）管理单家店铺的网格区域、开闭店节奏、在场顾客队列、摆放约束与按接口挂载的店铺级组件。

## 营业日流转

```mermaid
flowchart LR
    Open["开店: SetShutterOpen(true)\n触发 ShutterOpened"] --> Queue["TryCallNextCustomer / QueueCustomer"]
    Queue --> Visit["当前来访 ShopVisit\n交易、鉴定、委托或盘查"]
    Visit -->|"TryDismissCustomer"| Next{"当日仍有待接待来访?"}
    Next -->|"是"| Queue
    Next -->|"否"| Close["打烊: SetShutterOpen(false)\n触发 ClosedForDay"]
    Close --> Night["EndDay()\n机器夜间结算与扣费，触发 NightCompleted"]
```

## 店铺区域枚举（`ShopArea`）

| 区域 | 用途 |
| :--- | :--- |
| `Storage` | 店主储藏仓库 |
| `Counter` / `FrontCounter` | 柜台交易区与前柜台 |
| `DisplayCase` | 展示柜 |
| `HiddenStash` | 隐藏储物箱 |
| `Trash` | 垃圾丢弃区 |
| `Dossier` | 档案与文书区 |
| `CassetteStorage` / `CassetteDeck` | 磁带架与播放器 |
| `Facilities` | 店铺固定设施区 |

## `ShopSession` 常用成员

| 分类 | 成员 |
| :--- | :--- |
| 状态与日历 | `Player`、`Catalog`、`Day`、`Attractiveness`、`GarbageLevel`、`IsShutterOpen`、`ClosedForDay`、`CanCloseShutter`、`WorldCalendar` |
| 网格与摆放 | `GetGrid(ShopArea)`、`AddPlacementRule(Func<ShopPlacementRequest, bool>)`、`RemovePlacementRule(...)`、`TryMove`、`TryDropOn`、`TryStow`、`TryEject` |
| 投放与归还 | `AddStartingItem`、`RestoreItem`、`RestoreItems`、`GiveCounterItem` |
| 营业开关 | `SetShutterOpen(bool)`、`SetPosterRaised(bool)`、`EndDay()`、`FinishRun(ResourceId)`、`ShutterOpened`、`NightCompleted` |
| 来访调度 | `CurrentCustomer`、`CurrentVisit`、`QueueCustomer(visit, next)`、`TryWelcomeCustomer(id)`、`TryCallNextCustomer()`、`TryDismissCustomer()` |
| 放置策略 | `InventoryPlacement`、`FollowStorageLayout`、`InvalidatePlacementPolicy()` |
| 交互确认 | `RequestConfirmation(text, onConfirm)`、`PickItems(source, select, ended)` |

## 按契约查询店铺能力与网络升级

- **内置组件**：房价与租约通过 `shop.Get<ShopTenancy>().PropertyPrice` 与 `shop.GetLease()` 访问；调查、订单板、网络账户与发放文书分别对应 `ShopInvestigation`、`ShopOrderBoard`、`NetworkAccount` 与 `ShopDocuments`。可选能力统一使用 `TryGet<T>`。
- **挂载自定义服务**：在注册回调中调用 `writer.OnShopCreated(shop => shop.Set<IMyService>(new MyService()))`；需要存档时让组件实现 `IHostStateComponent`。
- **网络升级持续权益**：在 `BuiltInFlows.NetworkUpgrades` 配置 `NetworkUpgradeDefinition.WhileHeld`，通过 `NetworkBenefitBinding.Contribute(property, modifier)` 与 `OnRelease` 管理持有期权益（读档自动重建、失效自动撤回）；一次性物品放在 `Rewards`，一次性改动放在 `ApplyToShop`。

## 相关页面

- [市场日历与事件](/guide/player-shop/market-calendar)
- [掉落表与货箱](/guide/player-shop/loot-tables)
- [随身背包与手持槽](/guide/player-shop/inventory)
- [夜间服务](/player-shop/night-services)
- [查看 ShopSession 宿主契约](/reference/hosts/shop-session)
