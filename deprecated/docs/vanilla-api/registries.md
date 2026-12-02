# 直接注册表与宿主入口

[REV13 适配索引](index.md)

部分模组绕过 ModHelper，直接操作原版注册表、目录或加载器。本页收录本轮核查领域的公共注册、更改及关联查询入口。每个小节以原生声明类型命名，可与原版对应的同名源码核对。

## IMod

正式包实现见 [ProbablyOverhaulMod](../../../src/adapters/vanilla/loader/ProbablyOverhaulMod.cs)。

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `void Init(ModManifest manifest)` | 完全适配 | 沿用原版宿主 | 加载器向旧模组传入其原生 manifest。 |
| `void OnEnable()` | 完全适配 | 沿用原版宿主 | 加载器按原版顺序启用已获准的旧模组，并调用其 OnEnable。 |
| `void OnDisable()` | 完全适配 | 沿用原版宿主 | 加载器按原版停用流程调用旧模组的 OnDisable。 |

## LootRegistry

框架对应入口为 [ShopLoot.Tables](../../../src/gameplay/shop/ItemLootTable.cs)。

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `IEnumerable<string> TableIds` | 不适配 | 映射表、组与条目 ID | 读取原版注册表。 |
| `IEnumerable<string> GroupIds` | 不适配 | 映射表、组与条目 ID | 读取原版注册表。 |
| `void RegisterTable(string modId, string tableId, IEnumerable<LootEntry> entries)` | 不适配 | 映射表、组与条目 ID | 修改原版表或组；PO 的表独立发布，编辑顺序与目标 ID 需要对应。 |
| `void RegisterTable(string modId, string tableId, params (string itemId, float weight)[] entries)` | 不适配 | 映射表、组与条目 ID | 修改原版表或组；PO 的表独立发布，编辑顺序与目标 ID 需要对应。 |
| `void ClearTable(string modId, string tableId)` | 不适配 | 映射表、组与条目 ID | 修改原版表或组；PO 的表独立发布，编辑顺序与目标 ID 需要对应。 |
| `void AddEntry(string modId, string tableId, string itemId, float weight)` | 不适配 | 映射表、组与条目 ID | 修改原版表或组；PO 的表独立发布，编辑顺序与目标 ID 需要对应。 |
| `void RemoveEntry(string modId, string tableId, string itemId)` | 不适配 | 映射表、组与条目 ID | 修改原版表或组；PO 的表独立发布，编辑顺序与目标 ID 需要对应。 |
| `void SetWeight(string modId, string tableId, string itemId, float weight)` | 不适配 | 映射表、组与条目 ID | 修改原版表或组；PO 的表独立发布，编辑顺序与目标 ID 需要对应。 |
| `void RegisterGroup(string modId, string groupId, IEnumerable<LootEntry> entries)` | 不适配 | 映射表、组与条目 ID | 修改原版表或组；PO 的表独立发布，编辑顺序与目标 ID 需要对应。 |
| `void RegisterGroup(string modId, string groupId, params (string tableId, float weight)[] entries)` | 不适配 | 映射表、组与条目 ID | 修改原版表或组；PO 的表独立发布，编辑顺序与目标 ID 需要对应。 |
| `void ClearGroup(string modId, string groupId)` | 不适配 | 映射表、组与条目 ID | 修改原版表或组；PO 的表独立发布，编辑顺序与目标 ID 需要对应。 |
| `void AddGroupEntry(string modId, string groupId, string tableId, float weight)` | 不适配 | 映射表、组与条目 ID | 修改原版表或组；PO 的表独立发布，编辑顺序与目标 ID 需要对应。 |
| `void RemoveGroupEntry(string modId, string groupId, string tableId)` | 不适配 | 映射表、组与条目 ID | 修改原版表或组；PO 的表独立发布，编辑顺序与目标 ID 需要对应。 |
| `void SetGroupWeight(string modId, string groupId, string tableId, float weight)` | 不适配 | 映射表、组与条目 ID | 修改原版表或组；PO 的表独立发布，编辑顺序与目标 ID 需要对应。 |
| `bool HasTable(string tableId)` | 不适配 | 映射表、组与条目 ID | 读取原版注册表。 |
| `bool HasGroup(string groupId)` | 不适配 | 映射表、组与条目 ID | 读取原版注册表。 |
| `List<LootEntry> GetTableEntries(string tableId)` | 不适配 | 映射表、组与条目 ID | 读取原版注册表。 |
| `List<LootEntry> GetGroupEntries(string groupId)` | 不适配 | 映射表、组与条目 ID | 读取原版注册表。 |
| `string Roll(string tableId)` | 不适配 | 接抽取流程与结果回调 | 在原版宿主抽取并允许旧事件修正物品键。 |
| `string RollGroup(string groupId)` | 不适配 | 接抽取流程与结果回调 | 在原版宿主抽取并允许旧事件修正物品键。 |
| `string RollGroup(string groupId, Func<string, float> weightScale)` | 不适配 | 接抽取流程与结果回调 | 旧宿主在抽取时接受动态权重回调并产生最终原生键。 |

## ModLootFile

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `void Load(LoadedMod mod)` | 不适配 | 映射表、组与条目 ID | 原版加载该模组 LootTables/*.json 的表、组与补丁。PO 尚未消费这些编辑。 |

## PaperBookRegistry

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `IEnumerable<Entry> All` | 不适配 | 映射书籍目录与文件 | 读取原版书籍或观察其注册表变动。 |
| `IEnumerable<Entry> Loaded` | 不适配 | 映射书籍目录与文件 | 读取原版书籍或观察其注册表变动。 |
| `Action Changed` | 不适配 | 映射书籍目录与文件 | 读取原版书籍或观察其注册表变动。 |
| `string FullId(string modId, string bookId)` | 完全适配 | 沿用原版宿主 | 解析原版书籍键或目录。 |
| `IEnumerable<Entry> OfMod(string modId)` | 不适配 | 映射书籍目录与文件 | 读取原版书籍或观察其注册表变动。 |
| `Entry Get(string fullId)` | 不适配 | 映射书籍目录与文件 | 读取原版书籍或观察其注册表变动。 |
| `Entry Find(string modId, string bookId)` | 不适配 | 映射书籍目录与文件 | 读取原版书籍或观察其注册表变动。 |
| `Entry Resolve(string id)` | 不适配 | 映射书籍目录与文件 | 读取原版书籍或观察其注册表变动。 |
| `string BooksFolder(LoadedMod mod)` | 完全适配 | 沿用原版宿主 | 解析原版书籍键或目录。 |
| `void LoadMod(LoadedMod mod)` | 不适配 | 映射书籍目录与文件 | 原版书籍注册表及其文件执行此操作。 |
| `int LoadFolder(string modId, string folder)` | 不适配 | 映射书籍目录与文件 | 原版书籍注册表及其文件执行此操作。 |
| `Entry LoadFile(string modId, string file)` | 不适配 | 映射书籍目录与文件 | 原版书籍注册表及其文件执行此操作。 |
| `Entry Register(string modId, PaperBookData data, string path = null)` | 不适配 | 映射书籍目录与文件 | 修改原版书籍定义及其可选的关联物品工厂。 |
| `bool Unregister(string fullId)` | 不适配 | 映射书籍目录与文件 | 修改原版书籍定义及其可选的关联物品工厂。 |
| `int RemoveMod(string modId)` | 不适配 | 映射书籍目录与文件 | 修改原版书籍定义及其可选的关联物品工厂。 |
| `PaperUI Open(string id)` | 不适配 | 对接原生窗口 | 操作或接收原版 PaperUI 实例。 |
| `PaperUI Open(Entry entry)` | 不适配 | 对接原生窗口 | 操作或接收原版 PaperUI 实例。 |
| `PaperUI GetOpen(string id)` | 不适配 | 对接原生窗口 | 操作或接收原版 PaperUI 实例。 |
| `bool IsOpen(string id)` | 不适配 | 对接原生窗口 | 操作或接收原版 PaperUI 实例。 |
| `void Close(string id)` | 不适配 | 对接原生窗口 | 操作或接收原版 PaperUI 实例。 |
| `void CloseAll()` | 不适配 | 对接原生窗口 | 操作或接收原版 PaperUI 实例。 |
| `void OnOpened(string fullId, Action<PaperUI> callback)` | 不适配 | 对接原生窗口 | 操作或接收原版 PaperUI 实例。 |
| `bool Save(Entry entry)` | 完全适配 | 沿用原版宿主 | 原版书籍注册表及其文件执行此操作。 |
| `bool HasChangedOnDisk(Entry entry)` | 完全适配 | 沿用原版宿主 | 原版书籍注册表及其文件执行此操作。 |
| `bool ReloadFromDisk(Entry entry, bool force = false)` | 不适配 | 映射书籍目录与文件 | 原版书籍注册表及其文件执行此操作。 |
| `void RefreshItem(Entry entry)` | 不适配 | 书本定义接物品工厂 | 创建或更新该书的原版 GameItem，激活行为使用原生窗口。 |
| `int ReloadAll()` | 不适配 | 映射书籍目录与文件 | 原版书籍注册表及其文件执行此操作。 |
| `GameItem CreateItem(Entry entry)` | 不适配 | 书本定义接物品工厂 | 创建或更新该书的原版 GameItem，激活行为使用原生窗口。 |
| `GameItem SpawnItem(string id)` | 不适配 | 书本定义接物品工厂 | 创建或更新该书的原版 GameItem，激活行为使用原生窗口。 |

## PlantRegistry

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `IEnumerable<PlantDefinition> All` | 不适配 | 映射定义 ID | 读取原版注册表的定义。 |
| `PlantDefinition Add(PlantDefinition plant)` | 不适配 | 转换定义并接生长回调 | 登记物种参数及可选的生长、收获委托。 |
| `bool Remove(string id)` | 不适配 | 映射定义 ID | 从原版注册表删除该键。 |
| `bool Contains(string id)` | 不适配 | 映射定义 ID | 读取原版注册表的定义。 |
| `PlantDefinition Get(string id)` | 不适配 | 映射定义 ID | 读取原版注册表的定义。 |

## PlantTraitRegistry

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `IReadOnlyList<PlantTrait> All` | 不适配 | 映射定义 ID | 读取原版注册表的定义。 |
| `PlantTrait Add(PlantTrait trait)` | 不适配 | 转换定义并接生长回调 | 登记性状规则和可选的种子、收获回调。 |
| `bool Remove(string id)` | 不适配 | 映射定义 ID | 从原版注册表删除该键。 |
| `bool Contains(string id)` | 不适配 | 映射定义 ID | 读取原版注册表的定义。 |
| `PlantTrait Get(string id)` | 不适配 | 映射定义 ID | 读取原版注册表的定义。 |

## Liquid

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `List<Liquid> Liquids` | 不适配 | 转换定义并接集合变动 | 这是公开可变集合。对集合的更改没有自动进入 PO 的化学注册阶段。 |
| `Dictionary<string, Liquid> LiquidDict` | 不适配 | 转换定义并接集合变动 | 这是公开可变集合。对集合的更改没有自动进入 PO 的化学注册阶段。 |
| `List<Liquid> IngestableLiquids` | 不适配 | 转换定义并接集合变动 | 这是公开可变集合。对集合的更改没有自动进入 PO 的化学注册阶段。 |

## StartingScenario

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `List<StartingScenario> GetAll()` | 不适配 | 衔接定义与运行状态 | 原版开局目录独立于 PO 的开局向导，onStart 可能直接操作原版店铺。 |
| `List<StartingScenario> GetVisible()` | 不适配 | 衔接定义与运行状态 | 原版开局目录独立于 PO 的开局向导，onStart 可能直接操作原版店铺。 |
| `StartingScenario Get(string id)` | 不适配 | 衔接定义与运行状态 | 原版开局目录独立于 PO 的开局向导，onStart 可能直接操作原版店铺。 |
| `StartingScenario GetCurrent()` | 不适配 | 衔接定义与运行状态 | 原版开局目录独立于 PO 的开局向导，onStart 可能直接操作原版店铺。 |
| `void Register(StartingScenario scenario)` | 不适配 | 转换定义并接行为回调 | 原版开局目录独立于 PO 的开局向导，onStart 可能直接操作原版店铺。 |
| `int RemoveMod(string modId)` | 不适配 | 衔接定义与运行状态 | 原版开局目录独立于 PO 的开局向导，onStart 可能直接操作原版店铺。 |

## StartingPerkList

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `void RegisterModPerk(StartingPerk perk)` | 不适配 | 衔接定义与运行状态 | 读写原版特性目录，不能据此在 PO 新局激活旧模组的效果。 |
| `int RemoveModPerks(string modId)` | 不适配 | 衔接定义与运行状态 | 读写原版特性目录，不能据此在 PO 新局激活旧模组的效果。 |
| `StartingPerk GetModPerk(string id)` | 不适配 | 衔接定义与运行状态 | 读写原版特性目录，不能据此在 PO 新局激活旧模组的效果。 |
| `List<StartingPerk> AllPerkDefinitions()` | 不适配 | 衔接定义与运行状态 | 读写原版特性目录，不能据此在 PO 新局激活旧模组的效果。 |
| `List<StartingPerk> AllPerkDefinitionsWithMods()` | 不适配 | 衔接定义与运行状态 | 读写原版特性目录，不能据此在 PO 新局激活旧模组的效果。 |

## Difficulty

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `Difficulty Normal` | 不适配 | 衔接定义与运行状态 | 读写原版难度定义及其规则对象。 |
| `Difficulty Hard` | 不适配 | 衔接定义与运行状态 | 读写原版难度定义及其规则对象。 |
| `List<Difficulty> GetAll()` | 不适配 | 衔接定义与运行状态 | 读写原版难度定义及其规则对象。 |
| `Difficulty Get(string id)` | 不适配 | 衔接定义与运行状态 | 读写原版难度定义及其规则对象。 |
| `void Register(Difficulty difficulty)` | 不适配 | 衔接定义与运行状态 | 读写原版难度定义及其规则对象。 |
| `int RemoveMod(string modId)` | 不适配 | 衔接定义与运行状态 | 读写原版难度定义及其规则对象。 |

## NetworkUpgrade

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `void RegisterModUpgrade(NetworkUpgrade definition, Action onUnlock)` | 不适配 | 转换定义并接行为回调 | 操作原版升级目录、标签和解锁回调。 |
| `int RemoveModUpgrades(string source)` | 不适配 | 衔接定义与运行状态 | 操作原版升级目录、标签和解锁回调。 |
| `void RegisterTabLabel(string tab, Func<string> label)` | 不适配 | 转换定义并接行为回调 | 操作原版升级目录、标签和解锁回调。 |
| `void InvalidateDefinitions()` | 不适配 | 衔接定义与运行状态 | 操作原版升级目录、标签和解锁回调。 |
| `NetworkUpgrade GetDefinition(string id)` | 不适配 | 衔接定义与运行状态 | 操作原版升级目录、标签和解锁回调。 |
| `List<NetworkUpgrade> GetDefinitionsInOrder()` | 不适配 | 衔接定义与运行状态 | 操作原版升级目录、标签和解锁回调。 |
| `string GetTabLabel(string tab)` | 不适配 | 衔接定义与运行状态 | 操作原版升级目录、标签和解锁回调。 |

## AfterhourLocation

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `List<AfterhourLocation> GetAll()` | 不适配 | 衔接定义与运行状态 | 操作原版地点和可见列表。 |
| `List<AfterhourLocation> GetDiscovered()` | 不适配 | 衔接定义与运行状态 | 操作原版地点和可见列表。 |
| `AfterhourLocation Get(string id)` | 不适配 | 衔接定义与运行状态 | 操作原版地点和可见列表。 |
| `void Register(AfterhourLocation location)` | 不适配 | 转换定义并接行为回调 | 操作原版地点和可见列表。 |
| `int RemoveSource(string source)` | 不适配 | 衔接定义与运行状态 | 操作原版地点和可见列表。 |

## AfterhourEvents

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `List<AfterhourEventDefinition> GetAll()` | 不适配 | 衔接定义与运行状态 | 操作原版事件及其运行状态。 |
| `AfterhourEventDefinition GetDefinition(string id)` | 不适配 | 衔接定义与运行状态 | 操作原版事件及其运行状态。 |
| `void Register(AfterhourEventDefinition definition)` | 不适配 | 转换定义并接行为回调 | 操作原版事件及其运行状态。 |
| `int RemoveSource(string source)` | 不适配 | 衔接定义与运行状态 | 操作原版事件及其运行状态。 |
| `List<AfterhourEventDefinition> GetActive(string locationId)` | 不适配 | 衔接定义与运行状态 | 操作原版事件及其运行状态。 |
| `bool IsActive(string eventId)` | 不适配 | 衔接定义与运行状态 | 操作原版事件及其运行状态。 |
| `int GetDaysLeft(string eventId)` | 不适配 | 衔接定义与运行状态 | 操作原版事件及其运行状态。 |
| `int GetEndsOnDay(string eventId)` | 不适配 | 衔接定义与运行状态 | 操作原版事件及其运行状态。 |
| `bool Start(string eventId, int durationDays = 0)` | 不适配 | 衔接定义与运行状态 | 操作原版事件及其运行状态。 |
| `bool End(string eventId)` | 不适配 | 衔接定义与运行状态 | 操作原版事件及其运行状态。 |
| `void EndAll(string locationId)` | 不适配 | 衔接定义与运行状态 | 操作原版事件及其运行状态。 |

## AppraisalItemRegistry

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `IReadOnlyList<AppraisalItemType> GetAll()` | 不适配 | 映射类型与当前玩家状态 | 按原版鉴定类型、等级或原生物品读写。 |
| `AppraisalItemType Get(string id)` | 不适配 | 映射类型与当前玩家状态 | 按原版鉴定类型、等级或原生物品读写。 |
| `AppraisalItemType Find(GameItem item)` | 不适配 | 保持鉴定样品身份 | 按原版鉴定类型、等级或原生物品读写。 |
| `void Register(AppraisalItemType type)` | 不适配 | 保持鉴定样品身份 | 按原版鉴定类型、等级或原生物品读写。 |
| `int RemoveAll(string source)` | 不适配 | 映射类型与当前玩家状态 | 按原版鉴定类型、等级或原生物品读写。 |
| `AppraisalItemType GetLowestRankType()` | 不适配 | 映射类型与当前玩家状态 | 按原版鉴定类型、等级或原生物品读写。 |
| `List<AppraisalItemType> GetUnlocked(int rank)` | 不适配 | 映射类型与当前玩家状态 | 按原版鉴定类型、等级或原生物品读写。 |
| `List<AppraisalItemType> GetUnlockedAt(int rank)` | 不适配 | 映射类型与当前玩家状态 | 按原版鉴定类型、等级或原生物品读写。 |
| `int GetNewestUnlockRank(int rank)` | 不适配 | 映射类型与当前玩家状态 | 按原版鉴定类型、等级或原生物品读写。 |
| `bool CanBlock(AppraisalItemType type, int rank)` | 不适配 | 映射类型与当前玩家状态 | 按原版鉴定类型、等级或原生物品读写。 |
| `bool IsBlocked(AppraisalItemType type, int rank)` | 不适配 | 映射类型与当前玩家状态 | 按原版鉴定类型、等级或原生物品读写。 |
| `bool IsLastAllowed(AppraisalItemType type, int rank)` | 不适配 | 映射类型与当前玩家状态 | 按原版鉴定类型、等级或原生物品读写。 |
| `List<AppraisalItemType> GetPool(int rank)` | 不适配 | 映射类型与当前玩家状态 | 按原版鉴定类型、等级或原生物品读写。 |

## StoreClientManager

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `void RemoveClientById(int clientId)` | 不适配 | 衔接来访对象与队列 | 操作当前原版来访管理器持有的顾客队列。 |
| `void RemoveDuplicateClientsByIdentifier(string id)` | 不适配 | 衔接来访对象与队列 | 操作当前原版来访管理器持有的顾客队列。 |
| `void AddClient(StoreClient storeClient)` | 不适配 | 衔接来访对象与队列 | 操作当前原版来访管理器持有的顾客队列。 |
| `void TryAddClient(StoreClient storeClient, bool noDuplicate = true)` | 不适配 | 衔接来访对象与队列 | 操作当前原版来访管理器持有的顾客队列。 |
| `void AddNextClient(StoreClient storeClient)` | 不适配 | 衔接来访对象与队列 | 操作当前原版来访管理器持有的顾客队列。 |

## GameOptionRegistry

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `List<Section> Sections` | 完全适配 | 沿用原版宿主 | 主菜单和暂停页共用此原版设置注册表。 |
| `bool IsVanillaSection(string sectionId)` | 完全适配 | 沿用原版宿主 | 主菜单和暂停页共用此原版设置注册表。 |
| `Section FindSection(string sectionId)` | 完全适配 | 沿用原版宿主 | 主菜单和暂停页共用此原版设置注册表。 |
| `Section GetOrAddSection(string sectionId, Func<string> label = null, string source = null)` | 完全适配 | 沿用原版宿主 | 主菜单和暂停页共用此原版设置注册表。 |
| `Entry Find(string optionId)` | 完全适配 | 沿用原版宿主 | 主菜单和暂停页共用此原版设置注册表。 |
| `Entry Add(string sectionId, Entry entry)` | 完全适配 | 沿用原版宿主 | 主菜单和暂停页共用此原版设置注册表。 |
| `bool Remove(string optionId)` | 完全适配 | 沿用原版宿主 | 主菜单和暂停页共用此原版设置注册表。 |
| `int RemoveBySource(string source)` | 完全适配 | 沿用原版宿主 | 主菜单和暂停页共用此原版设置注册表。 |
| `Entry Toggle(string id, Func<string> label, Func<bool> get, Action<bool> set, Func<string> tooltip = null)` | 完全适配 | 沿用原版宿主 | 构造原生设置条目，需再加入分组。 |
| `Entry Slider(string id, Func<string> label, Func<float> get, Action<float> set, float min = 0f, float max = 1f, bool wholeNumbers = false, Func<string> tooltip = null, Func<float, string> valueText = null)` | 完全适配 | 沿用原版宿主 | 构造原生设置条目，需再加入分组。 |
| `Entry Slider(string id, Func<string> label, Func<float> get, Action<float> set, float min, float max, bool wholeNumbers, Func<string> tooltip)` | 完全适配 | 沿用原版宿主 | 构造原生设置条目，需再加入分组。 |
| `Entry Dropdown(string id, Func<string> label, Func<IList<string>> options, Func<int> get, Action<int> set, Func<string> tooltip = null)` | 完全适配 | 沿用原版宿主 | 构造原生设置条目，需再加入分组。 |
| `Entry KeyBind(string id, Func<string> label, Func<KeyCode> get, Action<KeyCode> set, Func<string> tooltip = null)` | 完全适配 | 沿用原版宿主 | 构造原生设置条目，需再加入分组。 |
| `string KeyBindOptionId(string bindingId)` | 完全适配 | 沿用原版宿主 | 主菜单和暂停页共用此原版设置注册表。 |

## ModConfig

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `ModConfig For(string modId)` | 完全适配 | 沿用原版宿主 | 操作原生模组的配置对象或配置文件。 |
| `ModConfig Find(string modId)` | 完全适配 | 沿用原版宿主 | 操作原生模组的配置对象或配置文件。 |
| `bool HasSettings(string modId)` | 完全适配 | 沿用原版宿主 | 操作原生模组的配置对象或配置文件。 |
| `ConfigEntry Get(string key)` | 完全适配 | 沿用原版宿主 | 操作原生模组的配置对象或配置文件。 |
| `ConfigEntry<bool> Define(string key, bool defaultValue, string section, Func<string> label, Func<string> tooltip = null, bool requiresRestart = false)` | 完全适配 | 沿用原版宿主 | 原版 ModConfig 负责声明、持久化和动态标签；设置以该模组自己的配置为准。 |
| `ConfigEntry<int> Define(string key, int defaultValue, string section, Func<string> label, int? min = null, int? max = null, Func<string> tooltip = null, bool requiresRestart = false)` | 完全适配 | 沿用原版宿主 | 原版 ModConfig 负责声明、持久化和动态标签；设置以该模组自己的配置为准。 |
| `ConfigEntry<float> Define(string key, float defaultValue, string section, Func<string> label, float? min = null, float? max = null, Func<string> tooltip = null, bool requiresRestart = false)` | 完全适配 | 沿用原版宿主 | 原版 ModConfig 负责声明、持久化和动态标签；设置以该模组自己的配置为准。 |
| `ConfigEntry<string> Define(string key, string defaultValue, string section, Func<string> label, string[] choices = null, Func<string> tooltip = null, bool requiresRestart = false)` | 完全适配 | 沿用原版宿主 | 原版 ModConfig 负责声明、持久化和动态标签；设置以该模组自己的配置为准。 |
| `ConfigEntry<TEnum> DefineEnum<TEnum>(string key, TEnum defaultValue, string section, Func<string> label, Func<string> tooltip = null, bool requiresRestart = false) where TEnum : struct, Enum` | 完全适配 | 沿用原版宿主 | 原版 ModConfig 负责声明、持久化和动态标签；设置以该模组自己的配置为准。 |
| `void Save()` | 完全适配 | 沿用原版宿主 | 操作原生模组的配置对象或配置文件。 |
| `void ResetToDefaults()` | 完全适配 | 沿用原版宿主 | 操作原生模组的配置对象或配置文件。 |

## CustomUIManager

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `CustomUIBuilder Window(string id, string title = null, string layerId = "overlay")` | 完全适配 | 沿用原版宿主 | 构建原生窗口；控件操作读写的业务对象取决于模组回调。 |
| `void RegisterAnchor(CustomUICanvasAnchor anchor)` | 完全适配 | 沿用原版宿主 | 登记或撤销原版 UI 画布锚点。 |
| `void UnregisterAnchor(CustomUICanvasAnchor anchor)` | 完全适配 | 沿用原版宿主 | 登记或撤销原版 UI 画布锚点。 |

## MachineHelper

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `PixelWindow CreateMachineryWindow(bool canMove, params MachineryPanel[] panels)` | 不适配 | 衔接窗口及库存节点 | 按原版面板参数构造 PixelWindow；PO 机器窗口及其库存路由独立。 |
| `PixelWindow CreateMachineryWindow(bool canMove, int[] displayOrder, params MachineryPanel[] panels)` | 不适配 | 衔接窗口及库存节点 | 按原版面板参数构造 PixelWindow；PO 机器窗口及其库存路由独立。 |

## AudioDirectory

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `void RegisterModClip(string identifier, AudioClip clip)` | 完全适配 | 沿用原版宿主 | 旧加载器向原版音频目录登记 AudioClip。PO 另从启用模组的 Sounds 获取资源。 |
