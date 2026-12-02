# REV13 原版模组注册 API 与 PO 适配可行性

> 这是兼容层归档前的可行性评估。[归档说明](../README.md)列出了保留的实现和实验记录。

当前适配状态按签名维护在[原版模组 API 适配索引](vanilla-api/index.md)。本文保留当时的可行性分析和工坊样本口径。

**可以适配有明确语义的注册入口。仅凭旧物品的 ID、工厂签名和一次 Tag 快照，无法把任意已编译模组无损转换成 PO 组件。** 衡量兼容性的单位应当是玩家实际完成的操作。核对工具的目标交互时，还要追踪状态写入、库存交割及读档后的效果。

## 核查口径

以本地 REV13 的 `Assembly-CSharp` 反编译基线为准，对照 PO 的实际发布入口、官方示例以及本地创意工坊包。REV13 的 `ModHelper` 有 **141 个不同的公开静态方法名，计入重载为 145 个方法签名**，其中包括查询、播放声音、管理文件等运行时操作。`ModHook` 有 **44 个公开事件**。下表按内容领域归并同一个注册动作的包装函数、底层注册表与文件入口，另列会影响玩家操作的相邻 API。官方指南随主线更新，例如在线文档中的 `AddEnding` 在本地 REV13 的 `ModHelper` 中没有定义。[ModHelper](../../dist/baselines/rev13-src/ModHelper.cs) · [ModHook](../../dist/baselines/rev13-src/ModHook.cs) · [官方指南](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md)

## 原版入口与适配范围

| 内容 | REV13 的注册或变更入口 | PO 的落点与条件 |
|---|---|---|
| 物品 | `OnModItemDirectoryInit` 给出 `ModItemDirectory`。继承的 `Add/Set(string, Func<GameItem>)` 注册工厂，另有枚举键重载和 `Remove`。目录也公开可写的 `factoryDictionary`。 | 已有目录查询、原生创建和显式导入。已导入的液体工具会按工厂装配自身的目标操作委托，在 PO 拖放时提交组分和温度。原生目录支持后来替换、删除工厂，PO 的定义发布有截止时间。 |
| 资源与语言 | 原版加载器读 `Textures`、`Sounds`、`Localization`，通过 `OnModAssetsLoaded` 通知。 | PO 已按启用的 manifest 索引本地化、贴图和音频；资源可解析与对应物品能否操作可以独立验证。 |
| 掉落表与表组 | 表和组各有注册、增项、删项、改权重、清空，共 **10 个 ModHelper 入口**，也可写 `LootTables/*.json`。抽取后 `OnLootRolled` 允许改写结果。 | 表、组、权重是首批适配候选。PO 有 `ShopLoot.Tables`；要保留跨模组编辑顺序、表组引用、替换结果的时机，以及最终物品 ID 能否由 PO 创建。已有的任意 PO 掉落函数不一定可反向枚举成权重表。 |
| 开局特性 | `AddStartingPerk` / `RemoveStartingPerks`，运行中可查 `IsStartingPerkActive`。注册参数含点数、互斥项、附加槽数等。 | 多数字段可落在 `StartingPerkOption`。旧模组如果在开店或夜间事件中查询特性才发放效果，还要接通那次查询和事件。 |
| 开局方案与难度 | `AddStartingScenario`、`AddDifficulty`、`ModifyDifficulty` 及各自的批量移除。 | PO 已有相应定义。难度的 `configure` 在原版注册时执行，可按配置完成后的规则值逐字段映射。方案的 `startWith` 是显示文字，真正的发钱、给物品等行为可能在 `onStart` 中。 |
| 网络升级 | `AddNetworkUpgrade`、`SetNetworkTabLabel`、`RemoveNetworkUpgrades`；另有解锁查询和事件。 | 费用、前置、冷却天数可以映射。一次解锁必须只收一次钱、对同一家店应用一次奖励；旧 `onUnlock` 若直接操作 `PlayerStore`，需要为真实副作用提供执行路径。 |
| 夜游地点、事件与环境音 | `AddAfterhourLocation` 有参数式与原生对象重载，另有 `AddAfterhourEvent`、`RegisterAfterhourAmbience` 两种重载及地点、事件的移除入口。 | 地点、事件修正、概率与音频可逐字段对应。原版事件支持多个星期条件，当前 PO 定义只收一个可选星期。可用性、到离场、事件起止及 `CustomUIBuilder` 面板各有独立行为。 |
| 鉴定物 | `AddAppraisalItem` / `RemoveAppraisalItems`，可传 `createRandom`、`getCorrectValue`、`isType`。 | 等级和指南引用容易对应。随机样品、估值与种类判断须作用于同一件物品；用新建的原生样品替代玩家正在鉴定的 PO 实例会读到别的状态。 |
| 纸本与书籍 | `Books/*.json`、`RegisterPaperBook`、`RemovePaperBooks`；`OnPaperOpened` 可拿到 `PaperUI` 继续装配。书的 `item` 段还会生成一个原生物品工厂。 | 静态页面可做数据转换，须覆盖书籍物品打开正确页面的路径。PO 有纸张窗口；交互书的按钮、翻页回调及原生控件引用还需要各自的接口。 |
| 顾客与供货 | `OnGenerateCustomer*` 五个阶段给出 `StoreClientManager`，可调用 `AddClient/AddNextClient`。Jackson 的 `OnPlaceInventorInventoryItemEarly/Late` 传可变物品列表。 | 要对接 PO 的当次来访、队列和实际交易柜台。官方示例就在 Jackson 回调里直接经 `PlayerStore.Instance` 放货，只转交列表仍会漏掉商品。 |
| 植物、性状及其他直接写入 | `PlantRegistry.Add/Remove`、`PlantTraitRegistry.Add/Remove` 是原版公开注册表，均在 `ModHelper` 之外。化学系统还公开 `Liquid.Liquids/LiquidDict`。 | 生长参数及已知性状字段可映射；收获、逐周期行为和种子判断可持有原生对象。公开集合的直接改写没有统一注册通知，支持范围要落实到具体读取方。 |
| 设置、调试与运行时界面 | `AddGameOptionSection/Toggle/Slider/Dropdown/KeyBind`（Slider 两个重载）、移除入口；另外有 `ModConfig.Define/DefineEnum`、`AddDebugFunction`、`CustomUIManager.Window` 和 `MachineHelper.CreateMachineryWindow`。 | 设置项要保留原来的 getter、setter 和动态选项。PO 的 `LegacyOptionContent` 只在检查和原型中捕获自定义分组、开关。旧窗口若直接持有原版库存节点，必须先解决该节点由谁读写。 |
| 运行和存档 | `SetModData*/GetModData*`、`SpawnItem`、`MoveItemTo*`、`AddCredit` 及其余生命周期事件常被注册回调调用。 | 这些操作决定回调最终改了哪一局、哪件物品。比如原版 `SetModData` 写当前 `PlayerStore`，PO 有独立的运行与多槽存档；即使成功调用委托，写错存档仍属于不兼容。 |

注册、装载和消费方源码可分别对照 [原版加载器](../../dist/baselines/rev13-src/ModLoader.cs)、[掉落编辑与抽取](../../dist/baselines/rev13-src/LootRegistry.cs)、[纸本物品生成](../../dist/baselines/rev13-src/PaperBookRegistry.cs)、[PO 注册阶段](../../src/gameplay/registration/BuiltInFlows.cs)、[PO 掉落表](../../src/gameplay/shop/ItemLootTable.cs)、[PO 夜游定义](../../src/gameplay/shop/OutingEvents.cs)、[PO 设置原型](../src/adapters/vanilla/settings/LegacyOptionContent.cs)及[官方示例的注册与供货](https://github.com/dragonpan2/probably-stolen-modding/blob/main/Modding/LearnerMod/ModEntry.cs)。

## 为什么仅靠 Tag 会失真

1. **有些 Tag 确实足够。** 原版 `InitYeast` 写入酵母标记与强度，另有可重复使用和非法标记，PO 的 `IWineYeast` 已明确表示后三项。对明确使用这套规则、强度合法且恒定的外部酵母，可以做小范围适配；若工厂为每粒酵母随机强度，就要逐实例保留，不能用注册时的一粒代表整种。[原版酵母规则](../../dist/baselines/rev13-src/WineHelper.cs) · [PO 酵母能力](../../src/gameplay/wine/WineIngredients.cs)
2. **Tag 的值和能力的存在是两件事。** `TagState` 同时有启用位和多种数值。`GameItem.ModifyTag` 写基础 `state`，`IsTag/GetTagReadonly` 读 `modifiedState`；父容器还可修正状态。存档甚至保留停用但载有非零数据的 Tag。将所有启用键当分类，或只保存启用键，都可能改变行为。[TagState](../../dist/baselines/rev13-src/TagState.cs) · [GameItem](../../dist/baselines/rev13-src/GameItem.cs) · [原版物品存档](../../dist/baselines/rev13-src/SaveItemNode.cs)
3. **不少行为直接存在委托里。** `GameItemFunc` 自身公开 **51 个** `Func/Action` 属性，覆盖目标预检与执行、放入取出、形状、Tooltip、过夜及读档等。一次拖用会涉及来源、目标、双方的父库存和槽位。即使知道某个回调存在，也无法从签名推知它会写谁、何时拒绝或下次调用会做什么。[物品委托](../../dist/baselines/rev13-src/GameItemFunc.cs) · [原版拖用判定](../../dist/baselines/rev13-src/GameItem.cs)
4. **ID 也有生命周期。** 旧物品注册接受全局字符串和工厂，签名没有 manifest 参数，`SetSource` 是另行调用的步骤。`Add` 遇到同名时甚至会先调用全局 `Remove<T>`，仅看日志里的“忽略”不足以判定最后生效的工厂。适配器应记录旧键、实际目标定义与贡献来源，把跨模组引用和覆盖解析成规范 `ResourceId`；不能从贴图作者或键名前缀猜所有权。[原版目录](../../dist/baselines/rev13-src/Directory.cs) · [目录查找](../../dist/baselines/rev13-src/DirectoryMaster.cs) · [PO 命名空间](../src/adapters/vanilla/loader/VanillaModIds.cs)

## 真实包与现有验证

从本地 SteamCMD 缓存的 51 个不同工坊包读取 manifest 指定的 51 个 DLL，只计指向 `Assembly-CSharp` 的直接成员引用，每包每项计一次。未加载或执行 DLL。样本是本地缓存，各项可重叠，数字不能用于推算整个工坊的兼容率。

| 样本内可见的引用 | 包数 |
|---|---:|
| 引用至少一个 `ModHook` 的订阅入口 | 36 / 51 |
| 引用 `OnModItemDirectoryInit` 的订阅入口 | 15 / 51 |
| 上述 15 个中，同包还引用物品 Tag 读写方法或 `TagState/TagSystem` 成员 | 15 / 15 |
| 上述 15 个中，同包还直接引用 `PlayerStore.Instance` | 14 / 15 |
| 引用 `PlantRegistry.Add` / `PlantTraitRegistry.Add` | 5 / 51、3 / 51 |
| 引用 `AddStartingPerk` / `AddAfterhourLocation` / `AddNetworkUpgrade` | 2 / 51、2 / 51、1 / 51 |

同包出现两种引用只说明需要检查对应执行路径，无法证明工厂本身访问了店铺。反射、动态调用、直接改字典以及第三方包装函数也可能超出此计数。

### 公开可写字典与注册接管

2026-12-01 复查同一批 51 个工坊包的 manifest 声明 DLL。按包去重，先读取指向 `Assembly-CSharp` 的成员引用，再检查方法体里的调用指令以区分查询、枚举、字典赋值和删除。这是静态取证，不能据此推算整个工坊的占比或运行次数。

| 作用域 | 样本证据 | 对兼容层的意义 |
|---|---|---|
| 单个物品目录的 `Directory<GameItem>.factoryDictionary` | 15 包调用目录的 `Add`，15 包订阅目录初始化，其中 14 包两者都有。2 包直接取得字典，一包在卸载时比对委托再调用目录的 `Remove`，另一包枚举目录并通过索引器把工厂合并到目标目录。 | 优先接目录 API 和事件订阅。需要保留读回、枚举和委托身份。收集初始化期间写入的工厂时，可以在回调组完成后读取最终目录，期间无需构造物品。跨目录同名键需要按原版查找顺序解析。 |
| 全局顾客工厂、电话对话 | 各有 3 包访问 `StoreClientListDict.storeClientDict` 和 `PhoneClientList.DialogFuncs`，在两组中都查到全部 3 包有直接写入。 | 对应顾客和来电服务需要各自的注册适配；物品工厂接通后，同一模组的供货人仍可能缺失。 |
| 液体与养殖物种定义 | 6 包访问 `Liquid.LiquidDict`，其中至少 5 包写入。3 包访问 `AnimalSpecies.All`，其中一包登记新物种，另外两包的对应指令用于读取。 | 液体还需核对 `Liquid.Liquids` 与按名查找表之间的关系。物种目录会被养殖与饲料逻辑读取。 |
| 每件物品的 `TagSystem.dict` | 22 包直接取到字典，样本含枚举、复制条目、删除键。 | 这是实例行为兼容。以原版操作回调为范围处理已映射状态，注册阶段汇总工厂无法覆盖这些写入。 |

适配按每张表的持有者和消费方确定。只在注册结束时核对最终表可以发现预先写入的条目，但不能恢复逐次写入来源、先后和后续动态修改。`LootRegistry` 的表是私有的，原版查询返回条目快照；`PlantRegistry` 也将物种表保存在私有字段，并公开 `Add/Remove` 操作。这些入口可以单独适配。

### 启动期导入与封闭（已确定的设计，待接入）

原版加载器在主菜单依次调用已启用模组的 `Init` 和 `OnEnable`。许多模组此时只订阅目录初始化事件，实际的物品键和工厂委托要等到 `ModItemDirectory.InitDirectory` 通知订阅者才出现。PO 在同步启用阶段结束后关闭贡献入口，再执行各流的注册和后处理。截止前要交付的是适配器的注册计划。每个旧注册事件应在能保持原版可观察顺序的启动阶段执行一次。涉及 `OnModAssetsLoaded` 的注册以对应模组的资源完成信号为准。[原版加载器](../../dist/baselines/rev13-src/ModLoader.cs) · [原版目录事件](../../dist/baselines/rev13-src/ModItemDirectory.cs) · [PO 启动入口](../../src/adapters/vanilla/loader/ProbablyOverhaulMod.cs)

可读范围按原版事件发生时各入口实际返回的结果界定。例如 `Directory.Awake` 先建空表，将当前目录加入 `DirectoryMaster`，成功后才触发初始化。首个订阅者可以查到该目录，后面的订阅者可以读到前面写入的条目。其他目录取决于它们当时是否已经登记，静态定义表还可能在首次访问时初始化。这些条件可用同一组订阅者在原版和适配器上对照，检查当场查询、枚举、覆盖和缺项结果。仅比较末尾键集会遗漏中途因查询结果不同而走错的分支。[原版目录创建](../../dist/baselines/rev13-src/Directory.cs) · [原版目录查找](../../dist/baselines/rev13-src/DirectoryMaster.cs)

这里调度的是内容注册回调，例如订阅 `OnModItemDirectoryInit` 后调用 `directory.Set(key, factory)` 的注册函数。注册期可以取得已有工厂、包装并登记新工厂。构造实例和装配该实例上的行为委托属于创建阶段，拖用、悬停等委托在对应玩家操作发生时执行。注册期创建物品以探测其状态或玩法超出 PO 注册契约。

注册阶段能对应时，通过该流的 `OnRegister` 或 `OnPostRegister` 提交。一个旧注册函数可以改多张旧表，须保持它和相邻注册订阅者之间的即时读写结果。能独立转换的声明可在各自的 PO 流接受写入时按规范 ResourceId 交付。若必须读取后置流的实际结果才能决定对已结束的前置流写什么，且原版语义无法独立重现，该用法按端点列明限制。现有流顺序、结果可读时点及发布后的封闭规则对适配器同样生效。[PO 流执行顺序](../../src/core/registration/FlowSchedule.cs) · [领域注册顺序](../../src/gameplay/registration/BuiltInFlows.cs)

物品、顾客、电话、液体各自按原版查找规则转换新增、覆盖和删除。适配器应在相关旧写入都完成且目标流仍能接收贡献时交付定义，由 PO 持有转换后的可变数据。需要在使用时执行的工厂和行为保留已登记的委托。直接写表只能证明最终结果，来源不明的覆盖避免凭键名猜测贡献者。发布后目录封闭。物品实例在使用回调中修改 Tag 或液量仍按实例的兼容规则处理。[PO 内容发布](../src/adapters/vanilla/loader/InstalledGameContent.cs)

#### 按键修改与实例行为替换

原版键与 PO 定义的映射只能定位目标。例如原版和 PO 都登记了 `bottled_water`。若旧模组按已知键删除水瓶，兼容层可以在目标流的有效阶段对已映射的 RID 提交删除，并保留旧目录操作本身的作用域和返回值。按键替换也能定位同一 RID，新工厂的产物及行为能否正确导入须另外验证。仅有键映射并不能为 `GetFactory` 或字典枚举提供一个能构造原版物品的委托。[原版水瓶](../../dist/baselines/rev13-src/FoodItemDirectory.cs) · [PO 水瓶](../../src/gameplay/chemistry/LiquidContainerContent.cs)

需要适配的情形是旧模组包装某个工厂，在工厂日后创建物品时给该实例的行为槽赋值。例如 REV13 的水瓶在装配时就向 `onThisTargetItemFunc` 追加了倒水行为。模组可以直接替换该槽，也可以保存前一个委托并在自己的委托中有条件地调用它。槽位的最终委托链及其绑定的实例决定执行内容。替换一个槽要保留其他槽的执行顺序。PO 在同一次拖用中额外自动倒水会导致重复执行，尤其会改变包装委托决定跳过原行为的分支。[原版水瓶拖用](../../dist/baselines/rev13-src/WaterHelper.cs) · [原版拖用调度](../../dist/baselines/rev13-src/GameItem.cs)

对已映射的 Tag，调用旧辅助函数和包装委托须共享这一次操作的物品身份与可见值。前一个写入应能在后一个委托内读回。已实现的液体适配在操作结束时校验参与双方并通过液体组件提交组分和温度。原版倒水还可能访问滤芯库存、播放声音或查询水龙头升级，这些副作用需要各自领域的适配。工具私有 Tag 能保留其自有数据；把未适配的原版玩法键存进字典并不会触发对应 PO 能力。[液体读写与提交](../src/adapters/vanilla/items/VanillaItemTagEdit.cs) · [工具私有状态](../src/adapters/vanilla/items/VanillaToolTags.cs)

现有液体对照覆盖显式导入的旧工具拖到 PO 水瓶。把包装工厂自动接回已有 PO 水瓶定义、替换其中一个行为槽并保留其他行为，仍待端到端验证。对照应在相同初始液量下分别检查完全替换、显式调用前一个委托及有条件跳过它时的调用次数、顺序和双方最终液量。[现有拖用对照](../checks/compatibility/liquid-tags/ToolUse.cs)

### 当前物品桥验证范围

- **PO 现有普通商品桥。** 显式 `Import/Bridge` 会在 `Project` 里调用工厂取样，再销毁样品。用它作自动注册入口会违反上述注册期约束。`Project` 会拒绝有内容窗口或没有形状的样品，却不能据此排除无窗口的主动工具。已有目录查询可以列键和取得工厂委托，无须构造物品。[普通商品桥](../src/adapters/vanilla/items/VanillaItemRegistration.cs) · [目录查询](../src/adapters/vanilla/items/VanillaItemCatalog.cs)
- **外部酵母夹具。** 夹具分别注册了原生工厂和 PO 酵母能力，还检查了原生工厂被 `Set/Remove` 后的查找行为。它展示了两种注册如何共存；PO 酿造实际使用的是显式注册的 `IWineYeast`。[酵母夹具](../experiments/scene-prototype/WineBatchSmoke.cs)

## 建议的支持边界

先支持**有数据可核对的入口**，从一个只改已有 PO 商品掉落权重的旧模组切入，贯通表、组、跨包 ID 与玩家实际领取。下一步可选一项开局特性，验证菜单选择、互斥、开局及运行中查询。如果目标是验证旧物品工厂，优先选择规则已知的酵母，分别核对每个实例的强度、酿造结果、是否返还和存读。

含自定义回调的物品按端点及实际操作判断。PO 未提供原生对象身份、库存、Tag 写入及回调时序时，这些玩法委托属于不适配。作者另写 PO 实现属于移植，不计入旧 API 支持。

历史样本给出的是源码可行性证据。当前各端点状态及其对照范围以[适配清单](vanilla-api/index.md)为准。
