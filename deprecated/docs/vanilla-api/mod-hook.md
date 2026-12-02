# ModHook 事件

[REV13 适配索引](index.md)

REV13 共公开 44 个事件。触发点指向该版本中的调用位置，便于区分先后阶段。旧模组订阅后收到哪种对象、PO 的哪次操作会触发回调，都是本表的适配范围。

## 目录、加载器与资源

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `Action<ModItemDirectory> OnModItemDirectoryInit` | 部分适配 | 依原生目录时序发现 | 原版目录可被订阅，已登记的键可由 PO 查询。PO 发布物品定义时没有自动重放全部工厂。 原版触发点 `ModItemDirectory.cs:5`。 |
| `Action<LoadedMod> OnModAssetsLoaded` | 完全适配 | 消费原版资源通知 | 加载器按模组发出事件，PO 订阅该通知以判断异步声音资源是否已就绪。 原版触发点 `ModLoader.cs:1876`。 |
| `Action<string> OnModConfigApplied` | 完全适配 | 沿用原版配置事件 | 原版配置窗口通知指定模组已应用设置。 原版触发点 `ModConfigWindow.cs:233`。 |

## 顾客、供货与掉落

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `Action<StoreClientManager> OnGenerateCustomerVeryEarly` | 不适配 | 衔接对象与事件阶段 | 订阅者取得原生 StoreClientManager，可修改该阶段的顾客队列。 原版触发点 `StoreClientManager.cs:155`。 |
| `Action<StoreClientManager> OnGenerateCustomerEarly` | 不适配 | 衔接对象与事件阶段 | 订阅者取得原生 StoreClientManager，可修改该阶段的顾客队列。 原版触发点 `StoreClientManager.cs:168`。 |
| `Action<StoreClientManager> OnGenerateCustomerNormal` | 不适配 | 衔接对象与事件阶段 | 订阅者取得原生 StoreClientManager，可修改该阶段的顾客队列。 原版触发点 `StoreClientManager.cs:176`。 |
| `Action<StoreClientManager> OnGenerateCustomerLate` | 不适配 | 衔接对象与事件阶段 | 订阅者取得原生 StoreClientManager，可修改该阶段的顾客队列。 原版触发点 `StoreClientManager.cs:181`。 |
| `Action<StoreClientManager> OnGenerateCustomerVeryLate` | 不适配 | 衔接对象与事件阶段 | 订阅者取得原生 StoreClientManager，可修改该阶段的顾客队列。 原版触发点 `StoreClientManager.cs:192`。 |
| `Action<List<GameItem>> OnPlaceInventorInventoryItemEarly` | 不适配 | 衔接对象与事件阶段 | Jackson 配货时传入 allOwnedItems。订阅者还可能直接操作原版交易柜台。 原版触发点 `StoreClientList.cs:493, 587`。 |
| `Action<List<GameItem>> OnPlaceInventorInventoryItemLate` | 不适配 | 衔接对象与事件阶段 | Jackson 配货时传入 allOwnedItems。订阅者还可能直接操作原版交易柜台。 原版触发点 `StoreClientList.cs:553, 1128`。 |
| `Action OnLootTablesLoaded` | 不适配 | 对齐状态与事件阶段 | 原版掉落表就绪，订阅者可在此追加编辑。 原版触发点 `LootRegistry.cs:117`。 |
| `Action<LootRollContext> OnLootRolled` | 不适配 | 按次传回可修改结果 | 可修改 LootRollContext.itemId，后续需交付修改后的结果。 原版触发点 `LootRegistry.cs:364`。 |

## 店铺与日程

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `Action OnGameLoadedInit` | 不适配 | 对齐状态与事件阶段 | 原版读档流程派发此阶段；PO 有独立的存档恢复入口。 原版触发点 `PlayerStore.cs:994`。 |
| `Action OnGameLoadedEarly` | 不适配 | 对齐状态与事件阶段 | 原版读档流程派发此阶段；PO 有独立的存档恢复入口。 原版触发点 `PlayerStore.cs:1012`。 |
| `Action OnGameLoadedNormal` | 不适配 | 对齐状态与事件阶段 | 原版读档流程派发此阶段；PO 有独立的存档恢复入口。 原版触发点 `PlayerStore.cs:1027`。 |
| `Action OnGameLoadedLate` | 不适配 | 对齐状态与事件阶段 | 原版读档流程派发此阶段；PO 有独立的存档恢复入口。 原版触发点 `PlayerStore.cs:1097`。 |
| `Action OnShutterOpenedEarly` | 不适配 | 对齐状态与事件阶段 | 原版卷帘门开关事件；PO 店铺的开关店操作未向旧订阅者转发。 原版触发点 `StoreShutterButton.cs:110`。 |
| `Action OnShutterOpenedLate` | 不适配 | 对齐状态与事件阶段 | 原版卷帘门开关事件；PO 店铺的开关店操作未向旧订阅者转发。 原版触发点 `StoreShutterButton.cs:191`。 |
| `Action OnShutterClosedEarly` | 不适配 | 对齐状态与事件阶段 | 原版卷帘门开关事件；PO 店铺的开关店操作未向旧订阅者转发。 原版触发点 `StoreShutterButton.cs:216`。 |
| `Action OnShutterClosedLate` | 不适配 | 对齐状态与事件阶段 | 原版卷帘门开关事件；PO 店铺的开关店操作未向旧订阅者转发。 原版触发点 `StoreShutterButton.cs:252`。 |
| `Action OnGoingSleepEarly` | 不适配 | 对齐状态与事件阶段 | 原版入睡或醒来流程的对应阶段；PO 的日结与开店独立推进。 原版触发点 `PlayerStore.cs:1700`。 |
| `Action OnGoingSleepLate` | 不适配 | 对齐状态与事件阶段 | 原版入睡或醒来流程的对应阶段；PO 的日结与开店独立推进。 原版触发点 `PlayerStore.cs:1780`。 |
| `Action OnWakingUpEarly` | 不适配 | 对齐状态与事件阶段 | 原版入睡或醒来流程的对应阶段；PO 的日结与开店独立推进。 原版触发点 `StartOfDayUIManager.cs:49`。 |
| `Action OnWakingUpLate` | 不适配 | 对齐状态与事件阶段 | 原版入睡或醒来流程的对应阶段；PO 的日结与开店独立推进。 原版触发点 `StartOfDayUIManager.cs:55`。 |
| `Action OnLeavingStoreEarly` | 不适配 | 对齐状态与事件阶段 | 原版外出或返店交割的对应阶段；回调可能读取库存。 原版触发点 `EmporiumEntry.cs:727`。 |
| `Action OnLeavingStoreLate` | 不适配 | 对齐状态与事件阶段 | 原版外出或返店交割的对应阶段；回调可能读取库存。 原版触发点 `EmporiumEntry.cs:860`。 |
| `Action OnReturningStoreEarly` | 不适配 | 对齐状态与事件阶段 | 原版外出或返店交割的对应阶段；回调可能读取库存。 原版触发点 `EmporiumEntry.cs:910`。 |
| `Action OnReturningStoreLate` | 不适配 | 对齐状态与事件阶段 | 原版外出或返店交割的对应阶段；回调可能读取库存。 原版触发点 `EmporiumEntry.cs:930`。 |
| `Action OnHandlingNightlyServicesEarly` | 不适配 | 对齐状态与事件阶段 | 原版过夜服务结算的对应阶段；须对应当夜同一批账单。 原版触发点 `PlayerStore.cs:1723`。 |
| `Action OnHandlingNightlyServicesLate` | 不适配 | 对齐状态与事件阶段 | 原版过夜服务结算的对应阶段；须对应当夜同一批账单。 原版触发点 `PlayerStore.cs:1744`。 |

## 物品显示与纸本

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `Action<RichTextBuilder, GameItem> OnCreateTooltipEarly` | 不适配 | 衔接对象与事件阶段 | 订阅者得到当次原生 GameItem 与 RichTextBuilder；PO 的悬浮信息使用组件生成。 原版触发点 `ModInternal.cs:5`。 |
| `Action<RichTextBuilder, GameItem> OnCreateTooltipLate` | 部分适配 | 物品 Tag | 商店为普通物品与液体派发原版事件。订阅者可读取已映射的分类、货权和液体状态。追加的前景文字显示在 PO 提示末尾，传入的 builder 只包含本次追加内容。见[映射范围](tags.md)。 |
| `Action<RichTextBuilder, GameItem> OnCreateDevTooltipEarly` | 不适配 | 衔接对象与事件阶段 | 订阅者得到当次原生 GameItem 与 RichTextBuilder；PO 的悬浮信息使用组件生成。 原版触发点 `ModInternal.cs:10`。 |
| `Action<RichTextBuilder, GameItem> OnCreateDevTooltipLate` | 不适配 | 衔接对象与事件阶段 | 订阅者得到当次原生 GameItem 与 RichTextBuilder；PO 的悬浮信息使用组件生成。 原版触发点 `ModInternal.cs:20`。 |
| `Action<string, PaperUI> OnPaperOpened` | 不适配 | 衔接对象与事件阶段 | 传入书籍键和当次打开的原生 PaperUI。 原版触发点 `PaperBookRegistry.cs:325`。 |

## 开局与升级

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `Action<string> OnNetworkUpgradeUnlocked` | 不适配 | 对齐状态与事件阶段 | 原版解锁时传入升级 ID；PO 升级结算未转发。 原版触发点 `NetworkUpgrade.cs:897`。 |
| `Action<string> OnNewGameStarted` | 不适配 | 对齐状态与事件阶段 | 传入原版新局采用的开局方案 ID。 原版触发点 `NewGameData.cs:401`。 |
| `Action<string> OnDifficultyApplied` | 不适配 | 对齐状态与事件阶段 | 传入原版应用的难度 ID。 原版触发点 `PlayerStore.cs:816, 1010`。 |

## 夜游

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `Action<string> OnAfterhourArriveEarly` | 不适配 | 对齐状态与事件阶段 | 对应阶段传入原生地点 ID；PO 目的地有独立进出流程。 原版触发点 `MapUIManager.cs:181`。 |
| `Action<string> OnAfterhourArriveLate` | 不适配 | 对齐状态与事件阶段 | 对应阶段传入原生地点 ID；PO 目的地有独立进出流程。 原版触发点 `MapUIManager.cs:203`。 |
| `Action<string> OnAfterhourLeaveEarly` | 不适配 | 对齐状态与事件阶段 | 对应阶段传入原生地点 ID；PO 目的地有独立进出流程。 原版触发点 `MapUIManager.cs:248`。 |
| `Action<string> OnAfterhourLeaveLate` | 不适配 | 对齐状态与事件阶段 | 对应阶段传入原生地点 ID；PO 目的地有独立进出流程。 原版触发点 `MapUIManager.cs:260`。 |
| `Action<string, string> OnAfterhourEventStarted` | 不适配 | 对齐状态与事件阶段 | 传入实际地点和事件 ID；PO 的世界排期尚未向旧订阅者发出该通知。 原版触发点 `AfterhourEvents.cs:176`。 |
| `Action<string, string> OnAfterhourEventEnded` | 不适配 | 对齐状态与事件阶段 | 传入实际地点和事件 ID；PO 的世界排期尚未向旧订阅者发出该通知。 原版触发点 `AfterhourEvents.cs:226`。 |
