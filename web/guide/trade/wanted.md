# 通缉公告与抓捕

通缉犯数据与通缉令纸张由 **`BuiltInFlows.WantedNotices`**（`ps::flow/wanted_notices`）与来访组件 **`WantedCustomer`** / **`WantedNoticeReference`**（位于 `ProbablyOverhaul.Shop`）管理，与 [柜台治安与违禁品](/guide/trade/security) 的 `Report` 举报链路衔接。

## 核心类型

| 类型 | 关键成员 | 说明 |
| :--- | :--- | :--- |
| `WantedNotice` | `Id`（`Kind == "wanted_notice"`）、`Name`、`PrintedReward`、`Portrait` | 通缉令公告条目定义 |
| `IWantedCustomer` / `WantedCustomer` | `IsWanted`（默认 `true`，读 `visit.Data["wanted.active"]`）、`Bounty`（读 `visit.Data["wanted.reward"]`） | 挂载在 `ShopVisit` 上，标记当次来访者处于通缉状态及实际赏金 |
| `WantedNoticeReference` | `NoticeId` | 关联该访客对应的 `WantedNotice` ID，抓捕后写入 `StoryFlags["arrested/" + noticeId.FullId]` |
| `IWantedBulletin` / `WantedBulletin` | `Read(shop)`、`WantedBulletin.Open(item)` | 共享物品组件，过滤掉已抓捕条目后展示在通缉令窗口（纸张精灵 `ShopArtwork.WantedBulletinPaper`） |

## 注册通缉令并标记访客

<<< @/../examples/MachinesTradeGuide/RegisterWantedNotice.cs

## 内置条目与特殊遭遇

- 内置 `9` 条 `ps::wanted_notice/wanted1..wanted9`，票面赏金依次为 `300`、`450`、`100`、`300`、`1500`、`400`、`125`、`125`、`300`。
- 特殊剧情通缉犯（如 `wanted3` Arthur 放走可得 `+15` `ps::faction/revolution`，`wanted4` Odin 抓捕或误杀后永久下线）通过 `visit.Data` 与 `StoryFlags` 联动。

## 相关页面

- [柜台治安与违禁品](/guide/trade/security)
- [议价](/guide/trade/bargaining)
- [顾客定义与来访](/guide/player-shop/customers)
- [查看店铺与治安注册流](/reference/flows/commerce/shop)
