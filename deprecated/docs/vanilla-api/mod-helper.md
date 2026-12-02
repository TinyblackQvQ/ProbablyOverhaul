# ModHelper 方法

[REV13 适配索引](index.md)

基线为 REV13 的 `ModHelper.cs`。每行保留返回类型、参数、默认值和泛型约束，同名重载分别记录。查询、窗口控制与数据写入也在表中，方便沿着旧模组的回调查出最终操作的对象。状态以 PO 默认安装为准。

## 物品、货权与店铺

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `void AddCredit(int amount, bool playSound = true)` | 不适配 | 接当前店铺账本 | 写原版 PlayerStore 的现金；PO 账本由当前店铺持有。 |
| `GameItem SpawnItem(string id)` | 不适配 | 衔接实例与交割 | 原版生成器创建 GameItem；PO 生成需解析定义并交付实例。 |
| `GameItem SetItemOwnerShip(GameItem item, bool isOwn)` | 不适配 | 衔接实例与交割 | 改变原版实例的货权；PO 交割还需同步持有者。 |
| `void MoveItemToFrontCounter(GameItem item)` | 不适配 | 衔接实例与交割 | 向前柜台的原生库存请求放入；没有对应的 PO 库存交割。 |
| `void MoveItemToBackCounter(GameItem item)` | 不适配 | 衔接实例与交割 | 向后柜台的原生库存请求放入；没有对应的 PO 库存交割。 |
| `void MoveItemToInventory(GameItem item)` | 不适配 | 衔接实例与交割 | 向原版库存的原生库存请求放入；没有对应的 PO 库存交割。 |
| `void MoveItemToTrash(GameItem item)` | 不适配 | 衔接实例与交割 | 向垃圾区的原生库存请求放入；没有对应的 PO 库存交割。 |
| `void MoveItemToDisplayCase(GameItem item)` | 不适配 | 衔接实例与交割 | 向展示柜的原生库存请求放入；没有对应的 PO 库存交割。 |
| `void MoveItemToAfterhours(GameItem item)` | 不适配 | 衔接实例与交割 | 向夜游区的原生库存请求放入；没有对应的 PO 库存交割。 |
| `void SetSource(GameItem item, string modId, string modName)` | 不适配 | 映射物品来源 | 把作者信息写入物品 Tag；注册时的发布者归属仍需单独解析。 |
| `void SetClientSource(StoreClient client, string modId)` | 不适配 | 映射顾客来源 | 写入原生顾客的来源字段，PO 的顾客定义独立登记。 |

## 语言与声音

语言查询和声音播放沿用原版服务。PO 同时索引已启用模组的文本与声音。[资源读取](../../src/adapters/vanilla/loader/VanillaAssets.cs)

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `Locale GetCurrentLocale()` | 完全适配 | 沿用原版服务 | 返回 Unity 本次选中的 Locale；PO 也跟随游戏语言。 |
| `string GetLocalized(string modId, string key, params object[] args)` | 完全适配 | 沿用原版语言服务 | 原样调用 REV13 的查询、参数格式化与缺键处理。 |
| `string GetSoundIdentifier(string modId, string soundKey)` | 完全适配 | 沿用原版服务 | 生成原版声音键供原生音频系统查找。 |
| `bool PlaySound(string modId, string soundKey)` | 完全适配 | 沿用原版服务 | 调用原版 AudioManager.Play 播放模组声音；PO 的音频目录另按 ResourceId 取资源。 |
| `bool PlaySound2(string modId, string soundKey)` | 完全适配 | 沿用原版服务 | 调用原版 AudioManager.Play2 播放模组声音；PO 的音频目录另按 ResourceId 取资源。 |
| `bool PlaySound3(string modId, string soundKey)` | 完全适配 | 沿用原版服务 | 调用原版 AudioManager.Play3 播放模组声音；PO 的音频目录另按 ResourceId 取资源。 |

## 游戏选项、模组配置与调试

主菜单和店内暂停页都打开 REV13 的 GameOptionUIManager。它从 GameOptionRegistry 读取分组和控件，由原版控件调用模组提供的委托。[主菜单](../../../src/adapters/vanilla/menu/VanillaMenuPresentation.cs)、[暂停菜单](../../../src/adapters/vanilla/shop/VanillaPauseLayout.cs)、[设置页入口](../../../src/adapters/vanilla/menu/VanillaOptionHints.cs)

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `void AddDebugFunction(string modId, string category, string name, Action action, bool tall = false)` | 完全适配 | 沿用原版服务 | 操作原版开发面板中的模组按钮。 |
| `int RemoveDebugFunctions(string modId)` | 完全适配 | 沿用原版服务 | 操作原版开发面板中的模组按钮。 |
| `ModConfig GetConfig(string modId)` | 完全适配 | 沿用原版服务 | 取得该模组的原生 ModConfig。 |
| `string GameOptionId(string modId, string optionId)` | 完全适配 | 沿用原版服务 | 生成原版选项键。 |
| `void AddGameOptionSection(string modId, string sectionId, Func<string> label)` | 完全适配 | 原版设置注册表与窗口 | 登记分组，由原版设置窗口读取动态标题。 |
| `void AddGameOptionToggle(string modId, string sectionId, string optionId, Func<string> label, Func<bool> get, Action<bool> set, Func<string> tooltip = null)` | 完全适配 | 原版设置注册表与窗口 | 开关由原版窗口显示。应用设置时调用原注册的写回委托。 |
| `void AddGameOptionSlider(string modId, string sectionId, string optionId, Func<string> label, Func<float> get, Action<float> set, float min = 0f, float max = 1f, bool wholeNumbers = false, Func<string> tooltip = null, Func<float, string> valueText = null)` | 完全适配 | 原版设置注册表与窗口 | 原版滑块沿用范围、取整、提示及此重载的数值显示规则。 |
| `void AddGameOptionSlider(string modId, string sectionId, string optionId, Func<string> label, Func<float> get, Action<float> set, float min, float max, bool wholeNumbers, Func<string> tooltip)` | 完全适配 | 原版设置注册表与窗口 | 原版滑块沿用范围、取整、提示及此重载的数值显示规则。 |
| `void AddGameOptionDropdown(string modId, string sectionId, string optionId, Func<string> label, Func<IList<string>> options, Func<int> get, Action<int> set, Func<string> tooltip = null)` | 完全适配 | 原版设置注册表与窗口 | 原版下拉框读取选项和索引，应用时调用写回委托。 |
| `void AddGameOptionKeyBind(string modId, string sectionId, string optionId, Func<string> label, Func<KeyCode> get, Action<KeyCode> set, Func<string> tooltip = null)` | 完全适配 | 原版设置注册表与窗口 | 由原版窗口显示按键绑定并写回所选 KeyCode。 |
| `bool RemoveGameOption(string modId, string optionId)` | 完全适配 | 沿用原版服务 | 从原版注销一项。PO 卸载时也用它清理自己的原版开关。 |
| `int RemoveGameOptions(string modId)` | 完全适配 | 沿用原版服务 | 按模组清理原版设置项。 |

## 掉落表及表组

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `void RegisterLootTable(string modId, string tableId, params (string itemId, float weight)[] entries)` | 不适配 | 映射表、组与条目 ID | 注册物品权重表；PO 未导入该表及其跨包物品引用。 |
| `void AddLootEntry(string modId, string tableId, string itemId, float weight)` | 不适配 | 映射表、组与条目 ID | 将条目加入表内物品权重列表。 |
| `void RemoveLootEntry(string modId, string tableId, string itemId)` | 不适配 | 映射表、组与条目 ID | 从表内物品列表删除指定条目。 |
| `void SetLootWeight(string modId, string tableId, string itemId, float weight)` | 不适配 | 映射表、组与条目 ID | 更新表内物品的指定权重。 |
| `void ClearLootTable(string modId, string tableId)` | 不适配 | 映射表、组与条目 ID | 清空指定表内的物品。 |
| `void RegisterLootGroup(string modId, string groupId, params (string tableId, float weight)[] entries)` | 不适配 | 映射表、组与条目 ID | 注册由多个表组成的加权组。 |
| `void AddLootGroupEntry(string modId, string groupId, string tableId, float weight)` | 不适配 | 映射表、组与条目 ID | 将条目加入组内掉落表权重列表。 |
| `void RemoveLootGroupEntry(string modId, string groupId, string tableId)` | 不适配 | 映射表、组与条目 ID | 从组内掉落表列表删除指定条目。 |
| `void SetLootGroupWeight(string modId, string groupId, string tableId, float weight)` | 不适配 | 映射表、组与条目 ID | 更新组内掉落表的指定权重。 |
| `void ClearLootGroup(string modId, string groupId)` | 不适配 | 映射表、组与条目 ID | 清空指定组内的表。 |
| `List<LootEntry> GetLootEntries(string tableId)` | 不适配 | 映射表、组与条目 ID | 查询原版表的有效条目与权重。 |
| `List<LootEntry> GetLootGroupEntries(string groupId)` | 不适配 | 映射表、组与条目 ID | 查询原版组的有效表与权重。 |
| `string RollLootTable(string tableId)` | 不适配 | 接抽取流程与结果回调 | 走原版随机抽取与结果回调，返回原版物品键。 |
| `string RollLootGroup(string groupId)` | 不适配 | 接抽取流程与结果回调 | 走原版随机抽取与结果回调，返回原版物品键。 |
| `GameItem SpawnFromLootTable(string tableId)` | 不适配 | 抽取结果接物品工厂 | 经原版抽取并生成 GameItem；PO 物品工厂没有接管交付。 |
| `GameItem SpawnFromLootGroup(string groupId)` | 不适配 | 抽取结果接物品工厂 | 经原版抽取并生成 GameItem；PO 物品工厂没有接管交付。 |

## 网络升级

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `void AddNetworkUpgrade(string modId, string id, int cost, string subtitle, Func<string> title, Func<string> description, Action onUnlock, string tab = null, string iconKey = null, string[] prerequisites = null, int cooldownDays = 0, Func<string> subtitleLabel = null, Func<string> alreadyBought = null, bool recommended = false)` | 不适配 | 转换定义并接执行回调 | PO 有费用、前置与续购模型。旧注册、动态标题和 onUnlock 奖励仍作用于原版。 |
| `void SetNetworkTabLabel(string tab, Func<string> label)` | 不适配 | 转换定义与动态显示 | 原版标签页保留动态标题提供方。 |
| `int RemoveNetworkUpgrades(string modId)` | 不适配 | 按来源撤回定义 | 按来源清理原版升级定义。 |
| `bool IsNetworkUpgradeUnlocked(string id)` | 不适配 | 绑定当前局的运行状态 | 查询原版玩家的解锁记录。 |
| `NetworkUpgrade GetNetworkUpgrade(string id)` | 不适配 | 提供原生对象语义 | 返回原版运行中的可变升级对象。 |
| `void OpenWildNetwork()` | 不适配 | 接 PO 窗口生命周期 | 控制原版网络窗口。 |
| `void CloseWildNetwork()` | 不适配 | 接 PO 窗口生命周期 | 控制原版网络窗口。 |

## 开局、特性与难度

下列当前局查询共用店铺正在运行的存档。原版内容沿用 REV13 的短 ID，PO 扩展内容返回完整的 `source::kind/id`，同名的不同来源可以区分。离开该局后，查询交还 REV13。开局、难度与地点查询复用已有 ID 字符串。特性查询按玩家当前持有的特性数遍历，只有请求完整列表才分配列表。离线对照覆盖原版调用、特性增减、不同存档、外出状态恢复和退出。未测实机帧时。[适配器](../../src/adapters/vanilla/loader/VanillaRunQueries.cs)、[REV13 对照](../../checks/compatibility/run-queries/Program.cs)

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `void AddStartingScenario(string modId, string id, Func<string> title, Func<string> description, Func<string>[] startWith, Action onStart, string iconKey = null, Func<string> tag = null, StartingScenario.TagTone tagTone = StartingScenario.TagTone.Warning, bool skipIntro = false, bool comingSoon = false)` | 不适配 | 转换定义并接执行回调 | 说明文字与 onStart 分开保存。旧回调发放的物品或金钱需要落在 PO 新局。 |
| `int RemoveStartingScenarios(string modId)` | 不适配 | 按来源撤回定义 | 清理指定模组的原版开局方案。 |
| `string GetStartingScenarioId()` | 完全适配 | 当前局的开局定义 | 返回创建本局时选择的方案 ID。 |
| `bool IsStartingScenario(string id)` | 完全适配 | 原版比较当前方案 ID | 区分大小写，空字符串和 null 返回 false。 |
| `void OpenNewGameSpecialization()` | 不适配 | 接 PO 窗口生命周期 | 控制原版开局方案页。 |
| `void CloseNewGameSpecialization()` | 不适配 | 接 PO 窗口生命周期 | 控制原版开局方案页。 |
| `void AddStartingPerk(string modId, string id, int cost, StartingPerk.StartingPerkType type, Func<string> name, Func<string> description, string iconKey = null, string[] incompatiblePerks = null, int extraPerkSlots = 0, bool mindEditable = false)` | 不适配 | 转换定义与动态显示 | 登记点数、类型、互斥和附加槽；实际效果可能由其他旧回调查询后触发。 |
| `int RemoveStartingPerks(string modId)` | 不适配 | 按来源撤回定义 | 按来源清理原版特性定义。 |
| `bool IsStartingPerkActive(string id)` | 完全适配 | 当前玩家的特性 | 运行中增加或移除特性后立即反映，未持有的 ID 返回 false。 |
| `List<string> GetStartingPerkIds()` | 完全适配 | 当前玩家的特性 | 按持有顺序返回独立列表，调用方修改列表不会修改玩家。 |
| `void OpenNewGamePerks()` | 不适配 | 接 PO 窗口生命周期 | 控制原版特性选择页。 |
| `void CloseNewGamePerks()` | 不适配 | 接 PO 窗口生命周期 | 控制原版特性选择页。 |
| `void AddDifficulty(string modId, string id, int order, Func<string> title, Func<string> subtitle, Action<DifficultyRules> configure = null, string basedOn = "normal", Func<string>[] notes = null, string iconKey = null)` | 不适配 | 映射修改后的规则 | 基于原版规则副本执行 configure，再登记结果。 |
| `void ModifyDifficulty(string id, Action<Difficulty> modify)` | 不适配 | 映射修改后的规则 | 对已登记的原版难度执行修改回调。 |
| `int RemoveDifficulties(string modId)` | 不适配 | 按来源撤回定义 | 按来源移除原版难度定义。 |
| `string GetDifficultyId()` | 完全适配 | 当前局的难度定义 | 返回当前存档所选的难度 ID。 |
| `DifficultyRules GetDifficultyRules()` | 不适配 | 衔接可读写的规则对象 | 查询原版当前难度、规则或排序。 |
| `bool IsDifficultyAtLeast(string id)` | 不适配 | 绑定当前局的运行状态 | 查询原版当前难度、规则或排序。 |

## 鉴定

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `void AddAppraisalItem(string modId, string id, string itemId, int unlockRank, Func<GameItem> createRandom, Func<GameItem, int> getCorrectValue, Func<GameItem, bool> isType = null, string guideItemId = null, Func<string> displayName = null)` | 不适配 | 保持样品身份与估价回调 | 旧生成、判型和估值委托都接收或产生原生 GameItem。 |
| `int RemoveAppraisalItems(string modId)` | 不适配 | 按来源撤回定义 | 按来源移除原版鉴定类型。 |
| `int GetAppraiserRank()` | 完全适配 | 当前店铺的鉴定玩法 | 与鉴定业务读取同一玩家等级，结果限制在 0 到 3。[离线对照](../../checks/compatibility/run-queries/Program.cs) |

## 夜游地点与事件

REV13 启动时逐文件异步加载模组音频。每个文件解码成功后立即登记到全局 `AudioDirectory`，该模组的所有文件处理完才发出 `OnModAssetsLoaded`。

在 REV13 的场景资源中，`StoreSoundsPlayer` 位于 `InventoryScene`。它已经引用店内、垃圾场、配给处及 Jackson 的四个 AudioClip。第一次 `GetAmbient` 才将三个外出地点的默认引用补进实例字典，已有同名登记会被保留。此时无需再加载音频文件。旧模组若在主菜单收到素材就绪事件，`RegisterAfterhourAmbience` 仍会因场景播放器尚未创建而返回 false。该入口没有待处理队列。

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `DelegateAfterhourLocation AddAfterhourLocation(string modId, string id, Func<string> title, Action onArrive = null, Action onLeave = null, Action<CustomUIBuilder> buildPanel = null, string imageKey = null, string backgroundKey = null, string ambienceId = null, Func<bool> isDiscovered = null, Func<bool> isAvailable = null)` | 不适配 | 衔接地点对象及面板 | 原生地点持有可用性、到离场与面板行为；PO 目的地使用自己的定义。 |
| `void AddAfterhourLocation(AfterhourLocation location)` | 不适配 | 衔接地点对象及面板 | 直接登记原版地点对象，可能覆写到离场、Tick 与 BuildPanel。 |
| `int RemoveAfterhourLocations(string modId)` | 不适配 | 按来源撤回定义 | 按来源移除原版目的地。 |
| `AfterhourLocation GetAfterhourLocation(string id)` | 不适配 | 衔接地点对象及面板 | 返回原生地点实例。 |
| `string GetCurrentAfterhourLocationId()` | 完全适配 | 当前玩家的夜游目的地 | 在店内返回空字符串。在外出地点返回该地点 ID，读档后仍可查询。 |
| `bool IsOutsideStore()` | 完全适配 | 当前店铺的外出状态 | 出发后为 true，返店后为 false。[离线对照](../../checks/compatibility/run-queries/Program.cs) |
| `void ReturnFromAfterhour(bool askAboutGroundItems = true)` | 不适配 | 接返店与物品交割 | 按原版地面物品提示和返店流程执行。 |
| `bool RegisterAfterhourAmbience(string modId, string id, string soundKey)` | 不适配 | 绑定音频与地点 ID | 要求模组声音键已加载，随后调用 AudioClip 重载。PO 的夜游播放未读取该登记。 |
| `bool RegisterAfterhourAmbience(string id, AudioClip clip)` | 不适配 | 绑定音频与地点 ID | 写入当前 StoreSoundPlayer 的地点表，可覆盖同名音轨。PO 的地点绑定独立。 |
| `int GetAfterhourVisits(string locationId)` | 不适配 | 绑定当前局的运行状态 | 访问原版存档中该地点的访问次数或命名计数。 |
| `int GetAfterhourCounter(string locationId, string key, int fallback = 0)` | 不适配 | 绑定当前局的运行状态 | 访问原版存档中该地点的访问次数或命名计数。 |
| `void SetAfterhourCounter(string locationId, string key, int value)` | 不适配 | 绑定当前局的运行状态 | 访问原版存档中该地点的访问次数或命名计数。 |
| `AfterhourEventDefinition AddAfterhourEvent(string modId, string id, string locationId, Func<string> title, int durationDays, Func<string> description = null, IEnumerable<AfterhourEffect> effects = null, float dailyChancePercent = 0f, AfterhourEventTone? tone = null, Func<bool> canStart = null, Action onStart = null, Action onEnd = null, IEnumerable<AfterhourWeekday> weekdays = null, bool closesLocation = false)` | 不适配 | 转换排期并接事件回调 | 登记持续天数、多个星期条件、修正及开始结束委托。 |
| `AfterhourEffect AfterhourEffect(Func<string> text, string modifierKey = null, float modifierValue = 0f, AfterhourEffectPolarity polarity = AfterhourEffectPolarity.Neutral)` | 完全适配 | 沿用原版服务 | 构造原版效果值，交给旧事件注册接口使用。 |
| `int RemoveAfterhourEvents(string modId)` | 不适配 | 按来源撤回定义 | 按来源清理原版夜游事件。 |
| `bool StartAfterhourEvent(string eventId, int durationDays = 0)` | 不适配 | 绑定当前局的运行状态 | 修改原版活动状态；PO 的共享排期由世界持有。 |
| `bool EndAfterhourEvent(string eventId)` | 不适配 | 绑定当前局的运行状态 | 修改原版活动状态；PO 的共享排期由世界持有。 |
| `void EndAllAfterhourEvents(string locationId)` | 不适配 | 绑定当前局的运行状态 | 修改原版活动状态；PO 的共享排期由世界持有。 |
| `bool IsAfterhourEventActive(string eventId)` | 不适配 | 绑定当前局的运行状态 | 查询原版活动与对应地点修正。 |
| `List<string> GetActiveAfterhourEventIds(string locationId)` | 不适配 | 绑定当前局的运行状态 | 查询原版活动与对应地点修正。 |
| `float GetAfterhourModifier(string locationId, string key)` | 不适配 | 绑定当前局的运行状态 | 查询原版活动与对应地点修正。 |

## 书籍与纸张窗口

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `PaperUI OpenPaper(string modId, string bookId)` | 不适配 | 对接原生窗口与交互 | 操作或查询原生书籍窗口。 |
| `PaperUI OpenPaper(string fullId)` | 不适配 | 对接原生窗口与交互 | 操作或查询原生书籍窗口。 |
| `void ClosePaper(string modId, string bookId)` | 不适配 | 对接原生窗口与交互 | 操作或查询原生书籍窗口。 |
| `bool IsPaperOpen(string modId, string bookId)` | 不适配 | 对接原生窗口与交互 | 操作或查询原生书籍窗口。 |
| `PaperUI GetOpenPaper(string modId, string bookId)` | 不适配 | 对接原生窗口与交互 | 操作或查询原生书籍窗口。 |
| `void OnPaperOpened(string modId, string bookId, Action<PaperUI> callback)` | 不适配 | 对接原生窗口与交互 | 按书 ID 接收原生 PaperUI 对象。 |
| `void RegisterPaperBook(string modId, PaperBookData data)` | 不适配 | 转换书籍定义与 ID | 原版登记书籍数据及可选书本物品；PO 尚未接入翻页、读书和按钮行为。 |
| `PaperBookData ParsePaperBook(string json)` | 完全适配 | 沿用原版服务 | 从 JSON 构造原生 PaperBookData。 |
| `int RemovePaperBooks(string modId)` | 不适配 | 转换书籍定义与 ID | 按模组清理或列举原版书籍。 |
| `List<string> GetPaperBookIds(string modId)` | 不适配 | 转换书籍定义与 ID | 按模组清理或列举原版书籍。 |
| `PaperUI CreatePaper(string modId, string bookId, string background, float width = 0f, float height = 0f)` | 不适配 | 对接原生窗口与交互 | 按参数创建原生 PaperUI。 |
| `GameItem SpawnPaperItem(string modId, string bookId)` | 不适配 | 书本定义接物品工厂 | 生成原生书本 GameItem。 |

## 加载器、通信与任务

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `bool RequestSteamAuthTicket(string serverIdentity, Action<byte[]> onTicket)` | 完全适配 | 沿用原版服务 | 使用原版加载器的 Steam 票据服务。 |
| `void CancelSteamAuthTicket()` | 完全适配 | 沿用原版服务 | 使用原版加载器的 Steam 票据服务。 |
| `Coroutine StartCoroutine(string modId, IEnumerator routine)` | 完全适配 | 沿用原版服务 | 由加载器管理对应模组的协程或延时回调。 |
| `void StopCoroutine(string modId, Coroutine coroutine)` | 完全适配 | 沿用原版服务 | 由加载器管理对应模组的协程或延时回调。 |
| `void StopAllCoroutines(string modId)` | 完全适配 | 沿用原版服务 | 由加载器管理对应模组的协程或延时回调。 |
| `Coroutine Delay(string modId, float seconds, Action action)` | 完全适配 | 沿用原版服务 | 由加载器管理对应模组的协程或延时回调。 |
| `bool RunInBackground(string modId, Action<CancellationToken> work, Action onFinished = null)` | 完全适配 | 沿用原版服务 | 由原版加载器调度工作，回调若读写游戏对象仍取决于对象归属。 |
| `void RunOnMainThread(string modId, Action action)` | 完全适配 | 沿用原版服务 | 由原版加载器调度工作，回调若读写游戏对象仍取决于对象归属。 |
| `void Expose(string modId, string key, object service)` | 完全适配 | 沿用加载器服务 | PO 用此入口发布 content 服务并在停用时撤销。 |
| `T Lookup<T>(string modId, string key) where T : class` | 完全适配 | 沿用加载器服务 | 有依赖的模组可通过原生服务查找获取 PO 的 InstalledGameContent。 |
| `bool IsModRunning(string modId)` | 完全适配 | 沿用原版服务 | 读取加载器的启用与运行状态。 |
| `void OnMessage(string listenerModId, string channel, Action<string, object> handler)` | 完全适配 | 沿用原版服务 | 通过加载器订阅、退订或发送模组消息。 |
| `void OffMessage(string listenerModId, string channel, Action<string, object> handler = null)` | 完全适配 | 沿用原版服务 | 通过加载器订阅、退订或发送模组消息。 |
| `int SendMessage(string senderModId, string channel, object payload)` | 完全适配 | 沿用原版服务 | 通过加载器订阅、退订或发送模组消息。 |

## 模组存档数据

这 12 个公开方法保留 REV13 的键、类型转换、默认值和按模组清除规则。打开 PO 存档时将共享数据入口绑定到本局。主线程只在开局与离局安装、撤回一次绑定，存读时按键数复制字符串。逐键查询不复制数据。离线对照覆盖真实原版方法、新局隔离和两次快照恢复。[实现](../../src/adapters/vanilla/loader/VanillaRunModData.cs)、[REV13 对照](../../checks/compatibility/run-mod-data/Program.cs)

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `void SetModData(string modId, string key, string value)` | 完全适配 | 当前 PO 存档槽 | 在本局写入。存档修订保留写入时的值。 |
| `string GetModData(string modId, string key, string fallback = null)` | 完全适配 | 当前 PO 存档槽 | 从当前局读取，缺键或类型转换失败时采用原版默认值。 |
| `bool HasModData(string modId, string key)` | 完全适配 | 当前 PO 存档槽 | 检查本局是否存在指定键。 |
| `bool RemoveModData(string modId, string key)` | 完全适配 | 当前 PO 存档槽 | 移除本局指定键，返回是否删除。 |
| `List<string> GetModDataKeys(string modId)` | 完全适配 | 当前 PO 存档槽 | 列出本局该模组的键。 |
| `int ClearModData(string modId)` | 完全适配 | 当前 PO 存档槽 | 按原版前缀删除本模组的键，并返回删除数。 |
| `void SetModDataInt(string modId, string key, int value)` | 完全适配 | 当前 PO 存档槽 | 在本局写入。存档修订保留写入时的值。 |
| `int GetModDataInt(string modId, string key, int fallback = 0)` | 完全适配 | 当前 PO 存档槽 | 从当前局读取，缺键或类型转换失败时采用原版默认值。 |
| `void SetModDataFloat(string modId, string key, float value)` | 完全适配 | 当前 PO 存档槽 | 在本局写入。存档修订保留写入时的值。 |
| `float GetModDataFloat(string modId, string key, float fallback = 0f)` | 完全适配 | 当前 PO 存档槽 | 从当前局读取，缺键或类型转换失败时采用原版默认值。 |
| `void SetModDataBool(string modId, string key, bool value)` | 完全适配 | 当前 PO 存档槽 | 在本局写入。存档修订保留写入时的值。 |
| `bool GetModDataBool(string modId, string key, bool fallback = false)` | 完全适配 | 当前 PO 存档槽 | 从当前局读取，缺键或类型转换失败时采用原版默认值。 |

## 模组文件服务

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `string GetModFolder(string modId)` | 完全适配 | 沿用原版服务 | 访问该模组的安装目录或其中的资源。 |
| `string GetModDataFolder(string modId)` | 完全适配 | 沿用原版服务 | 返回该模组的数据目录；PO 也在自己的目录下保存各局进度。 |
| `bool ModFileExists(string modId, string relativePath)` | 完全适配 | 沿用原版服务 | 访问该模组的安装目录或其中的资源。 |
| `byte[] ReadModFileBytes(string modId, string relativePath)` | 完全适配 | 沿用原版服务 | 访问该模组的安装目录或其中的资源。 |
| `string ReadModFileText(string modId, string relativePath)` | 完全适配 | 沿用原版服务 | 访问该模组的安装目录或其中的资源。 |
| `AssetBundle LoadModAssetBundle(string modId, string relativePath)` | 完全适配 | 沿用原版服务 | 访问该模组的安装目录或其中的资源。 |
| `bool ModDataFileExists(string modId, string relativePath)` | 完全适配 | 沿用原版服务 | 访问该模组的数据文件，作用域为模组目录。 |
| `byte[] ReadModDataFileBytes(string modId, string relativePath)` | 完全适配 | 沿用原版服务 | 访问该模组的数据文件，作用域为模组目录。 |
| `string ReadModDataFileText(string modId, string relativePath)` | 完全适配 | 沿用原版服务 | 访问该模组的数据文件，作用域为模组目录。 |
| `void WriteModDataFileBytes(string modId, string relativePath, byte[] bytes)` | 完全适配 | 沿用原版服务 | 访问该模组的数据文件，作用域为模组目录。 |
| `void WriteModDataFileText(string modId, string relativePath, string text)` | 完全适配 | 沿用原版服务 | 访问该模组的数据文件，作用域为模组目录。 |
| `bool DeleteModDataFile(string modId, string relativePath)` | 完全适配 | 沿用原版服务 | 访问该模组的数据文件，作用域为模组目录。 |
| `List<string> ListModDataFiles(string modId)` | 完全适配 | 沿用原版服务 | 访问该模组的数据文件，作用域为模组目录。 |
