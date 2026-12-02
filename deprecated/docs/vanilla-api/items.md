# 原版物品注册、状态与行为

[REV13 适配索引](index.md)

原版目录由原生工厂持有。PO 可以查询已登记的键，原生工厂创建的对象仍属于原生目录。PO 库存使用自己的物品定义。下表分别给出目录操作和玩家实际操作物品时的结果。

安装版的主菜单场景 `level0` 挂载 `ModLoader`。店铺场景 `level1` 的 `DirectoriesInit` 挂载 `ModItemDirectory`。旧模组接收 `OnModItemDirectoryInit` 时可以用 `Add/Set` 登记构造委托。PO 内容服务的 `TryGetNativeFactory(key, out factory)` 在游戏线程返回当前目录中的原始委托，无需为查询创建物品。返回值对应查询时刻，目录发生替换或删除后应重新查询。

例如，构造委托返回一件工具，并让其目标操作回调捕获该工具自己的状态。登记构造委托时还没有这件工具；执行构造委托后才能取得该实例的操作回调。显式的 `VanillaItemRegistration.Import` 还会创建一个样品以投影占格、价格和部分能力。这个导入入口与单纯获取构造委托有不同的执行成本。PO 的主菜单内容发布及现有存档恢复都早于首次店铺目录通知，目前尚未自动把后注册的工厂发布为 PO 物品定义。

## Directory<T>

源码依据为 [VanillaItemCatalog](../../src/adapters/vanilla/items/VanillaItemCatalog.cs)、[VanillaItemRegistration](../../src/adapters/vanilla/items/VanillaItemRegistration.cs) 和 [InstalledGameContent](../../src/adapters/vanilla/loader/InstalledGameContent.cs)。 以下泛型目录在物品入口中取 `T = GameItem`。

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `Dictionary<string, Func<T>> factoryDictionary` | 部分适配 | 原版目录操作 | 更改原生目录，后续原生查询可见。PO 的内容目录独立发布。 |
| `T Create(string identifier)` | 部分适配 | 原版目录操作 | 原生目录创建的对象可以交给原生代码。PO 的库存或玩法系统无法使用该实例。 |
| `T Create<K>(K identifierValue) where K : Enum` | 部分适配 | 原版目录操作 | 原生目录创建的对象可以交给原生代码。PO 的库存或玩法系统无法使用该实例。 |
| `T Empty()` | 部分适配 | 原版目录操作 | 可以构造原生空白实例。该对象无法作为 PO 物品交割。 |
| `bool Add(string identifier, Func<T> factoryFunc)` | 部分适配 | 原版目录登记 | 成功注册后可以按键发现和创建原生实例。PO 库存不会因此获得物品定义或执行它的行为。 |
| `bool Set(string identifier, Func<T> factoryFunc)` | 部分适配 | 原版目录登记 | 成功注册后可以按键发现和创建原生实例。PO 库存不会因此获得物品定义或执行它的行为。 |
| `bool Has(string identifier)` | 完全适配 | 原版目录查询 | 查询已登记的原生目录或工厂。查询本身不生成物品。 |
| `bool Remove(string identifier)` | 部分适配 | 原版目录操作 | 删除原生工厂后续查询可见；已发布的 PO 定义有独立生命周期。 |
| `bool Add<K>(K identifierValue, Func<T> factoryFunc) where K : Enum` | 部分适配 | 原版目录登记 | 成功注册后可以按键发现和创建原生实例。PO 库存不会因此获得物品定义或执行它的行为。 |
| `bool Set<K>(K identifierValue, Func<T> factoryFunc) where K : Enum` | 部分适配 | 原版目录登记 | 成功注册后可以按键发现和创建原生实例。PO 库存不会因此获得物品定义或执行它的行为。 |
| `bool Has<K>(K identifierValue) where K : Enum` | 完全适配 | 原版目录查询 | 查询已登记的原生目录或工厂。查询本身不生成物品。 |
| `bool Remove<K>(K identifierValue) where K : Enum` | 部分适配 | 原版目录操作 | 删除原生工厂后续查询可见；已发布的 PO 定义有独立生命周期。 |

## ItemDirectory

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `GameItem Empty()` | 部分适配 | 原版目录操作 | 可以构造原生空白实例。该对象无法作为 PO 物品交割。 |
| `GameItem CreateEmptyItem(string identifier = null)` | 部分适配 | 原版目录操作 | 可以构造原生空白实例。该对象无法作为 PO 物品交割。 |
| `GameItem CreateEmptyItem<K>(K identifierValue) where K : Enum` | 部分适配 | 原版目录操作 | 可以构造原生空白实例。该对象无法作为 PO 物品交割。 |

## DirectoryMaster

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `bool AddDirectory<T>(Directory<T> directory) where T : DirectoryEntry` | 部分适配 | 原版目录登记 | 成功注册后可以按键发现和创建原生实例。PO 库存不会因此获得物品定义或执行它的行为。 |
| `void Reset()` | 部分适配 | 原版目录操作 | 更改原生目录，后续原生查询可见。PO 的内容目录独立发布。 |
| `List<string> GetDictionaryClassNameList<T>() where T : DirectoryEntry` | 完全适配 | 原版目录查询 | 查询已登记的原生目录或工厂。查询本身不生成物品。 |
| `List<string> GetIdentifierList<T>(string dictionaryClassName = null) where T : DirectoryEntry` | 完全适配 | 原版目录查询 | 查询已登记的原生目录或工厂。查询本身不生成物品。 |
| `T Create<T>(string identifier) where T : DirectoryEntry` | 部分适配 | 原版目录操作 | 原生目录创建的对象可以交给原生代码。PO 的库存或玩法系统无法使用该实例。 |
| `bool Has<T>(string identifier) where T : DirectoryEntry` | 完全适配 | 原版目录查询 | 查询已登记的原生目录或工厂。查询本身不生成物品。 |
| `Func<T> GetFactory<T>(string identifier) where T : DirectoryEntry` | 完全适配 | 原版目录查询 | 查询已登记的原生目录或工厂。查询本身不生成物品。 |
| `bool Remove<T>(string identifier) where T : DirectoryEntry` | 部分适配 | 原版目录操作 | 删除原生目录项，后续原生查询随之改变；不会撤回独立发布的 PO 定义。 |
| `T Create<T, K>(K identifier) where T : DirectoryEntry where K : Enum` | 部分适配 | 原版目录操作 | 原生目录创建的对象可以交给原生代码。PO 的库存或玩法系统无法使用该实例。 |
| `bool Has<T, K>(K identifier) where T : DirectoryEntry where K : Enum` | 完全适配 | 原版目录查询 | 查询已登记的原生目录或工厂。查询本身不生成物品。 |
| `bool Remove<T, K>(K identifier) where T : DirectoryEntry where K : Enum` | 部分适配 | 原版目录操作 | 删除原生目录项，后续原生查询随之改变；不会撤回独立发布的 PO 定义。 |
| `GameCharacterItem CharacterItem(string identifier)` | 部分适配 | 原版目录操作 | 原生目录创建的对象可以交给原生代码。PO 的库存或玩法系统无法使用该实例。 |
| `GameItem Item(string identifier, bool isOwned = true)` | 部分适配 | 原版目录操作 | 原生目录创建的对象可以交给原生代码。PO 的库存或玩法系统无法使用该实例。 |
| `CombatAbility CombatAbility(string identifier)` | 部分适配 | 原版目录操作 | 原生目录创建的对象可以交给原生代码。PO 的库存或玩法系统无法使用该实例。 |
| `CombatAbilityEffect CombatAbilityEffect(string identifier)` | 部分适配 | 原版目录操作 | 原生目录创建的对象可以交给原生代码。PO 的库存或玩法系统无法使用该实例。 |
| `GameCharacterItem CharacterItem<K>(K identifier) where K : Enum` | 部分适配 | 原版目录操作 | 原生目录创建的对象可以交给原生代码。PO 的库存或玩法系统无法使用该实例。 |
| `GameItem Item<K>(K identifier) where K : Enum` | 部分适配 | 原版目录操作 | 原生目录创建的对象可以交给原生代码。PO 的库存或玩法系统无法使用该实例。 |
| `CombatAbility CombatAbility<K>(K identifier) where K : Enum` | 部分适配 | 原版目录操作 | 原生目录创建的对象可以交给原生代码。PO 的库存或玩法系统无法使用该实例。 |
| `CombatAbilityEffect CombatAbilityEffect<K>(K identifier) where K : Enum` | 部分适配 | 原版目录操作 | 原生目录创建的对象可以交给原生代码。PO 的库存或玩法系统无法使用该实例。 |

## GameItem 的 Tag 读写

旧模组读取或改写的是原生实例的 Tag。PO 中的分类、液体等状态由对应的物品组件持有。

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `TagSystem state` | 部分适配 | 物品 Tag | 可读映射键。已导入工具执行时可写分类位、组分与温度。 |
| `TagSystem modifiedState` | 部分适配 | 物品 Tag | 可读取分类、货权和液体有效状态。PO 外壳未装配原生父库存修饰器。 |
| `bool IsTag(string tagName)` | 部分适配 | 物品 Tag | 查询已映射的启用位。 |
| `bool IsOneOfTags(List<string> tags)` | 部分适配 | 物品 Tag | 原版逐项检查同一实例的有效启用位。 |
| `TagState GetTagReadonly(string tagName)` | 部分适配 | 物品 Tag | 从对应 PO 能力取值后返回原版副本。 |
| `GameItem ModifyTag(string tagName, Action<TagState> action, bool skipValidate = false)` | 不适配 | 显式导入后的工具操作 | 运行原版写入委托，通过校验后提交基础分类位、组分与温度。 |
| `bool EnableTag(string tagName, bool skipValidate = false)` | 不适配 | 按业务映射实例状态 | 在原版基础状态启用键。 |
| `bool DisableTag(string tagName, bool skipValidate = false)` | 不适配 | 按业务映射实例状态 | 在原版基础状态停用键。 |
| `bool SetEnableDisableTag(string tagName, bool isEnabled)` | 不适配 | 按业务映射实例状态 | 按传入布尔值启用或停用原版键。 |
| `bool IsTag<T>(T tagName) where T : Enum` | 不适配 | 按业务映射实例状态 | 读取有效状态的启用位。 |
| `TagState GetTagReadonly<T>(T tagName) where T : Enum` | 不适配 | 按业务映射实例状态 | 克隆有效 Tag 的读数；工具可能用它取得该实例的容量、剂量等数值。 |
| `GameItem ModifyTag<T>(T tagName, Action<TagState> action) where T : Enum` | 不适配 | 按业务映射实例状态 | 执行旧写入委托，并按重载约定重新验证形状与状态。 |
| `bool EnableTag<T>(T tagName) where T : Enum` | 不适配 | 按业务映射实例状态 | 在原版基础状态启用键。 |
| `bool DisableTag<T>(T tagName) where T : Enum` | 不适配 | 按业务映射实例状态 | 在原版基础状态停用键。 |

## GameItemFunc 的 51 个行为委托

REV13 把委托保存在每件物品上。已导入的普通工具和液体工具在首次暴露给旧代码时创建对应的原生实例，保留工厂安装的闭包。来源通过 `IItemTargetTool` 接收操作，接收方通过 `IItemDropTarget.OnDropItem` 接收操作。预检查使用 REV13 的 `MayTarget` 和 `CanTarget`。每个参与者可以修改已映射的基础分类位，具备液体能力的参与者也可修改组分与温度。[实现](../../src/adapters/vanilla/items/VanillaTargetTool.cs)

适配层提供 `VanillaItemRegistration.Import/Bridge`。目前需要显式指定工厂，游戏加载时还不会从已安装旧模组的目录自动导入这些物品。下表按旧模组原样安装的结果标记状态，“适配路径”列另列已导入物品上可用的操作。

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `Func<GameItem, GameInventory, bool> mayInventoryAddItemFunc` | 不适配 | 衔接实例、上下文及委托 | 库存是否允许放入。 |
| `Func<GameItem, GameInventory, bool> mayInventoryRemoveItemFunc` | 不适配 | 衔接实例、上下文及委托 | 库存是否允许取出。 |
| `Func<GameItem, GameItem, bool> mayStackItemFunc` | 不适配 | 衔接实例、上下文及委托 | 两件物品是否可以堆叠。 |
| `Func<GameItem, GameInventory, SlotMarker, int> maxSlotAddItemFunc` | 不适配 | 衔接实例、上下文及委托 | 槽位本次最大放入量。 |
| `Func<GameItem, GameInventory, SlotMarker, int> maxSlotRemoveItemFunc` | 不适配 | 衔接实例、上下文及委托 | 槽位本次最大取出量。 |
| `Func<GameItem, GameInventory, SlotMarker, int> maxSlotAmountItemFunc` | 不适配 | 衔接实例、上下文及委托 | 槽位可容纳的最大数量。 |
| `Func<GameItem, GameInventory, SlotMarker, int> minSlotAmountItemFunc` | 不适配 | 衔接实例、上下文及委托 | 槽位需要保留的最小数量。 |
| `Action<GameItem, GameInventory, SlotMarker> onSlotAddItemFunc` | 不适配 | 衔接实例、上下文及委托 | 物品进入具体库存与槽位后的副作用。 |
| `Action<GameItem, GameInventory, SlotMarker> onSlotRemoveItemFunc` | 不适配 | 衔接实例、上下文及委托 | 物品离开具体库存与槽位后的副作用。 |
| `Action<GameItem, GameInventory, SlotMarker> onSlotChangeAmountItemFunc` | 不适配 | 衔接实例、上下文及委托 | 槽内数量变化后的副作用。 |
| `Action<GameItem> onChangeAmountItemFunc` | 不适配 | 衔接实例、上下文及委托 | 物品数量变化后的副作用。 |
| `Func<GameItem, GameInventory, SlotMarker, int> slotPriorityFunc` | 不适配 | 衔接实例、上下文及委托 | 选择放置槽位时的优先级。 |
| `Func<GameItem, GameInventory, SlotMarker, GameItem, bool> slotSearchPassthroughForItemFunc` | 不适配 | 衔接实例、上下文及委托 | 寻找槽位时能否继续检查内部。 |
| `Func<GameItem, GameInventory, SlotMarker, GridShape, TagSystem, GameItem, GridShape> parentItemShapeModifierForItemFunc` | 不适配 | 衔接实例、上下文及委托 | 父物品对占格形状的修改。 |
| `Func<GameItem, GameInventory, SlotMarker, GridShape, TagSystem, GameItem, List<ItemSpriteModifier>> parentItemSpriteModifierForItemFunc` | 不适配 | 衔接实例、上下文及委托 | 父物品对贴图图层的修改。 |
| `Func<GameItem, List<ItemSpriteModifier>> getItemSpriteModifierForItemFunc` | 不适配 | 衔接实例、上下文及委托 | 物品自身提供的贴图修正。 |
| `Func<GameItem, GameInventory, SlotMarker, GridShape, TagSystem, GameItem, List<ItemStateModifier>> parentItemStateModifierForItemFunc` | 不适配 | 衔接实例、上下文及委托 | 父物品对 Tag 状态的修改。 |
| `Func<GameItem, GameInventory, SlotMarker, GridShape, TagSystem, bool> isItemStateValidFunc` | 不适配 | 衔接实例、上下文及委托 | 当前形状与 Tag 状态的合法性。 |
| `Func<GameItem, GameInventory, SlotMarker, GridShape, TagSystem, RichTextBuilder> tooltipRichTextFunc` | 不适配 | 衔接实例、上下文及委托 | 将该物品的信息追加到原版 Tooltip。 |
| `Func<GameItem, GameInventory, SlotMarker, bool> maySelectSlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 物品是否提供被选取的交互。 |
| `Func<GameItem, GameInventory, SlotMarker, bool> canSelectSlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 当前槽位是否允许选取。 |
| `Func<GameItem, GameItem, bool> mayItemTargetItemFunc` | 不适配 | 显式导入后的工具操作 | 来源与目标是否提供此操作。 |
| `Func<GameItem, GameItem, bool> canItemTargetItemFunc` | 不适配 | 显式导入后的工具操作 | 来源与目标当前能否执行。 |
| `Action<GameItem, GameItem> onItemTargetItemFunc` | 不适配 | 显式导入后的工具操作 | 来源与目标之间的实际操作。 |
| `Func<GameItem, GameItem, bool> mayThisTargetItemFunc` | 不适配 | 显式导入后的工具操作 | 本物品作为来源能否提供操作。 |
| `Func<GameItem, GameItem, bool> canThisTargetItemFunc` | 不适配 | 显式导入后的工具操作 | 本物品作为来源当前能否操作。 |
| `Action<GameItem, GameItem> onThisTargetItemFunc` | 不适配 | 显式导入后的工具操作 | 以本物品为来源执行。 |
| `Func<GameItem, GameItem, bool> mayItemTargetThisFunc` | 不适配 | 显式导入后的工具操作 | 本物品作为目标时能否提供操作。 |
| `Func<GameItem, GameItem, bool> canItemTargetThisFunc` | 不适配 | 显式导入后的工具操作 | 本物品作为目标时当前能否操作。 |
| `Action<GameItem, GameItem> onItemTargetThisFunc` | 不适配 | 显式导入后的工具操作 | 以本物品为目标执行。 |
| `Func<GameItem, GameInventory, SlotMarker, GameItem, bool> maySlotItemTargetItemFunc` | 不适配 | 衔接实例、上下文及委托 | 从指定来源槽操作另一物品的可见性。 |
| `Func<GameItem, GameInventory, SlotMarker, GameItem, bool> canSlotItemTargetItemFunc` | 不适配 | 衔接实例、上下文及委托 | 从指定来源槽操作另一物品的可用性。 |
| `Action<GameItem, GameInventory, SlotMarker, GameItem> onSlotItemTargetItemFunc` | 不适配 | 衔接实例、上下文及委托 | 从指定来源槽操作另一物品。 |
| `Func<GameItem, GameItem, GameInventory, SlotMarker, bool> mayItemTargetSlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 对指定目标槽内物品操作的可见性。 |
| `Func<GameItem, GameItem, GameInventory, SlotMarker, bool> canItemTargetSlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 对指定目标槽内物品操作的可用性。 |
| `Action<GameItem, GameItem, GameInventory, SlotMarker> onItemTargetSlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 对指定目标槽内物品执行操作。 |
| `Func<GameItem, GameInventory, SlotMarker, bool> mayActivateSlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 物品是否提供激活操作。 |
| `Func<GameItem, GameInventory, SlotMarker, bool> canActivateSlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 当前库存与槽位是否允许激活。 |
| `Action<GameItem, GameInventory, SlotMarker> onActivateSlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 执行激活并产生效果。 |
| `Func<GameItem, GameInventory, SlotMarker, bool> mayToggleSlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 物品是否提供开关操作。 |
| `Func<GameItem, GameInventory, SlotMarker, bool> canToggleSlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 当前是否允许切换。 |
| `Action<GameItem, GameInventory, SlotMarker> onToggleSlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 执行开关状态切换。 |
| `Action<GameItem, GameInventory, SlotMarker> onConfigureSlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 配置该槽内的物品。 |
| `Action<GameItem, GameInventory, SlotMarker> onCycleEndEarlySlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 周期结束的早期处理。 |
| `Action<GameItem, GameInventory, SlotMarker> onCycleEndSlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 周期结束时处理。 |
| `Action<GameItem, GameInventory, SlotMarker> onCycleEndLateSlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 周期结束的晚期处理。 |
| `Action<GameItem, GameInventory, SlotMarker> onTurnEndSlotItemFunc` | 不适配 | 衔接实例、上下文及委托 | 回合结束时处理。 |
| `Action<GameItem, GameInventory, SlotMarker> onOneSecondItemFunc` | 不适配 | 衔接实例、上下文及委托 | 每秒更新实例。 |
| `Action<GameItem> onLoaded` | 不适配 | 衔接实例、上下文及委托 | 原生实例载入后的初始化。 |
| `Action<GameItem> onUnlockedFunc` | 不适配 | 衔接实例、上下文及委托 | 原生物品解锁后的副作用。 |
| `Action<GameItem, GameItem> onUnloadChildItemFunc` | 不适配 | 衔接实例、上下文及委托 | 从原生父物品卸出子物品。 |
