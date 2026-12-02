# Tag 读写端点

[REV13 适配索引](index.md)

这里记录旧物品状态对象的字段、构造器、方法和重载。这些成员操作原生状态对象。对应的 PO 物品状态由其组件持有。物品实例的读取入口见[物品端点](items.md)。

## 物品分类和货权

REV13 的 `OnCreateTooltipLate` 会收到当前 PO 物品对应的原生实例。普通物品和液体都提供 `IS_OWNED_TAG`。已导入的工具通过原版 `MayTarget` 和 `CanTarget` 预检，在柜台拖放时执行工厂登记的物品委托。工具可以调用原版辅助函数，或在这次同步操作内使用字符串 Tag 的启用、禁用、切换和字段赋值。适配层把下列基础启用位的变化交给参与物品各自的 `ItemCategories.Set`，PO 的界面、分类查询和存档随之更新。显式查询入口为 `InstalledGameContent.TryGetItemReadTarget`。[分类绑定](../../src/adapters/vanilla/items/VanillaCategoryTags.cs) / [工具装配与执行](../../src/adapters/vanilla/items/VanillaTargetTool.cs)

| REV13 键 | PO 分类 ResourceId |
|---|---|
| `BACKPACK_TAG` | `probablystolen::category/backpack` |
| `CONTAINER_TAG` | `probablystolen::category/container` |
| `PINNED_TAG` | `probablystolen::category/pinned` |
| `NESTABLE_DEVICE_TAG` | `probablystolen::category/nestable_device` |
| `STORABLE_PACKAGE_TAG` | `probablystolen::category/storable_package` |
| `IMPORTANT_TAG` | `probablystolen::category/protected_property` |
| `CIGARETTE_TAG` | `probablystolen::category/cigarette` |
| `HAZARDOUS_WASTE_TAG` | `probablystolen::category/hazardous_waste` |

货权由玩家持有系统更新。回调抛错、改写货权或液体拒收时会丢弃待提交的分类变化。工厂提供的基础启用位和有效启用位如果本来不同，该键留给原生修饰器。库存父级、槽位及整张状态字典的替换仍需分别适配。已导入工具的私有基础值按下文的同步操作约定保存。向已打开的容器添加或移除分类，只影响分类查询，容器的槽位和交割继续由对应能力管理。

分类定义在该内容目录第一次暴露物品时绑定一次。主线程按实例复用原生对象，反复悬停检查分类版本；分类变化或一次工具写回只检查本次参与实例上的已映射键。离店或销毁会解除订阅。游戏 Mono 离线采样中，注册一个读取背包标记的旧 Tooltip 订阅者后，首件提示为 11.88 ms，另 63 件首次提示合计 0.61 ms。同一件与轮换 64 件各调用 10 万次，分别为 70.69 和 68.84 ms。修改分类再读提示 2,000 次合计 2.82 ms。采样覆盖兼容回调与原版文本构建器，未运行 Unity 绘制，分配计数器校准无效。原版对照使用同一库存筛选和固定辅助函数，在 PO 侧还验证了实际拖放、存档恢复、拒收与异常。[REV13 与 PO 对照](../../checks/compatibility/liquid-tags/CategoryUse.cs)

## 旧工具的私有 Tag 存档

通过 `VanillaItemRegistration.Import` 或 `Bridge` 导入带拖放委托的工具后，模组可以沿用自己的原键。举例说，一次采样给工具写入来源字符串、扣除剩余次数并清掉空充能时，只要这次操作成功，三项都会随该工具保存。回调抛错、液体拒收或尝试改写货权时，工具回到操作前的私有状态。普通 PO 物品继续由已有组件持有状态。没有映射的原版系统键也只在该工具的原生回调里可见。

REV13 的 `SaveManager.EncodeNodes` 读取基础 `state`。`SaveItemNode.OnBeforeSerialize` 保留启用或任意载荷非默认的键，载荷包括字符串、布尔和四种数值类型。PO 把这些值、原标识和显示名的变化写入 `probablystolen::component/native_tool_state`。清除原来有值的工厂键也会记录。载入时用原生工厂重建委托，再恢复基础值和相应的可读值。已映射的分类、货权和液体仍由对应的 PO 状态恢复。有效状态中的独立临时修饰只参与失败回滚。离线验证比较了真实 REV13 的上述保存入口与 PO 商店拖放后的 JSON 往返，覆盖停用但带值的键、清除、忽略临时修饰、拒收、异常及向已有实例应用快照。[原版保存](../../../dist/baselines/rev13-src/SaveItemNode.cs) / [适配实现](../../src/adapters/vanilla/items/VanillaToolTags.cs) / [对照样本](../../checks/compatibility/liquid-tags/PrivateToolTags.cs)

## 旧回调读取 PO 液体

旧回调得到一个原版 `GameItem`。例如 `target.GetTagReadonly("CURRENT_PART_WATER").GetInt()` 返回当前目标内的水量，单位为微升。`target.state.GetTag("CONTAINER_TEMP_TAG").GetDouble()` 返回摄氏温度。原版以多个有类型的 Tag 表示容器，没有一个存放整瓶 JSON 的 `LIQUID` 键。

| REV13 键 | PO 数据来源与原版返回值 |
|---|---|
| `CURRENT_PART_<组分>` | `ILiquidContainer.Contents.GetAmount(chemical)`。36 个原版组分在内置化学目录中均可绑定，空组分启用且值为零。同名第三方化学品不占用原版键。 |
| `CONTAINER_TEMP_TAG`、`LIQUID_CONTAINER_CAPACITY` | 分别取样品温度（double，°C）和已装配的 `ILiquidCapacity.Microlitres`（int，µL）。 |
| `LIQUID_CONTAINER_TAG`、`LIQUID_CONTAINER_DROPPER_TAG`、`FILTER_CONTAINER_TAG` | 分别对应可表示容量的开放容器、滴管和滤芯插槽。 |
| `IS_OWNED_TAG` | 当前这局玩家的 `HeldItems` 是否持有该实例。覆盖玩家在店内持有的液体物品，交割后已取得的 Tag 引用也同步更新。尚未进入游戏时该位关闭。 |
| `WINE_CONTAINER_TAG`、`WINE_CONTAINER_STATE` | 读取酒瓶能力和阶段（准备 0、发酵 1、成酒 2）。原版开始发酵时清空组分读数并停用液体容器标记，因此成酒的旧组分读数仍为零。 |

商店物品提示的末尾事件会把目标传给已订阅的旧模组。`TryGetLiquidReadTarget` 返回该 PO 物品对应的原生对象，普通读取沿用原版 Tag API。`GetTagReadonly` 返回独立副本。[适配器](../../src/adapters/vanilla/items/VanillaItemTargets.cs)

旧委托可以把目标继续传给辅助函数。两瓶之间的同步写操作经 `TryEditLiquidTargets` 或已导入物品自己的工具组件进入。回调中的 `ModifyTag`、`GetTag(...).SetInt/SetDouble`、对基础 `TagState` 数值字段的赋值都可以立即读回。回调结束时按变更的组分与温度构造样品，保留其他命名空间的组分，再通过 `ILiquidContainer.SetContents` 提交。目标拒收或旧回调抛错时，两端的液体数据保留原值。原版 UI、音效和第三件物品等外部副作用不在这次提交范围内。[双端提交](../../src/adapters/vanilla/items/VanillaItemTagEdit.cs) / [原版与柜台拖放对照](../../checks/compatibility/liquid-tags/ToolUse.cs)

主线程首次暴露某件物品时绑定该实例的组分和数值栏。相同目录下每次读一个已绑定组分只访问对应的组件与索引。`GetTagReadonly` 沿用原版的单值拷贝分配。常规液体提交变化时更新已暴露对象的原生字段，工作量随这一个容器的已绑定组分数增长。内置样品只换热时沿用组成版本，单独更新温度。外部组件若跳过通知，下一次 `GetTag(string)` 仍取当前值，旧代码若只持有字段引用而再也不查询，则不能保证最长陈旧时间。销毁物品或退出店铺释放相应绑定。适配器不逐帧扫描店内物品，也不向存档写入 Tag 副本。

每个已暴露的容器在主线程订阅一次当前玩家对该实例的持有变化，交割提交时更新一个启用位。嵌套容器转手沿用持有系统已有的子物品通知。原版回调读取归属直接访问该位，销毁物品或离店时撤销订阅。实机帧耗时未测。

只有旧 Tooltip 订阅、导入工具或调用原生液体接口时才需要 Tag 读取补丁。已有订阅和工具在内容注册或发布时准备补丁。在没有这些使用者的 PO 局中，Tooltip 兼容入口只检查当前订阅，物品不会因此获得原生外壳。旧模组如果在发布后才订阅或直接请求原生实例，补丁会在第一次实际请求液体时安装，在同一次模组启用期间复用。读取原版事件订阅字段所需的 `reflection-external` 已在安装清单声明。

游戏自带 Mono 上一次 64 瓶的离线采样中，没有旧订阅者时，发布阶段的订阅检查为 0.12 ms，Tooltip 兼容入口首次调用 0.41 ms，轮换 64 瓶调用 10 万次合计 1.08 ms，原版 `GetTag(string)` 上没有 PO 补丁。启用旧读取路径后，一次性安装用时 245 ms，首瓶绑定 11.35 ms，随后 63 瓶合计 2.03 ms。同瓶活引用读取 10 万次为 23.98 ms，轮换 64 瓶为 31.85 ms，只读副本为 40.23 ms。另一份后缀补丁收到全部 10 万次调用。2,000 次单瓶组分提交并读取为 5.03 ms，纯换热为 0.77 ms，两瓶交替移液提交为 50.49 ms。采样只计兼容代码，不含 Unity 绘制或满载机器区帧时。线程分配计数器对已知分配也返回零，本次无可靠分配数据。

上面的 245 ms 是那次离线进程安装首个 Harmony 补丁的读数。PO 正常启用时先安装七个 `ModHelper` 查询补丁，之后才可能安装液体的 `TagSystem.GetTag(string)` 补丁。另用游戏自带的 x64 Mono 对调两组正式安装函数的顺序，每种顺序各启动七个独立进程，按组计时并核对实际安装的方法数。结果为毫秒中位数。[实际启用顺序](../../../src/adapters/vanilla/loader/ProbablyOverhaulMod.cs) / [查询补丁](../../src/adapters/vanilla/loader/VanillaRunQueries.cs)

| 安装顺序 | 七个查询补丁合计 | 单个液体 Tag 补丁 |
|---|---:|---:|
| 查询 → Tag（PO 顺序） | 585.78 | 3.05（1.87–3.36） |
| Tag → 查询（对调） | 50.32 | 543.67（515.04–793.73） |

两组中谁先执行，谁就承担较高的首次安装成本。计时包含进入安装函数后的初始化、JIT 和安装工作，各部分未单独计量，也未计入 Unity 启动或绘制。REV13 的五种按键操作分别有字符串、整数和枚举重载。字符串版 `GameItem.GetTagReadonly` 与 `GameItem.ModifyTag` 取值时都经过 `GetTag(string)`。`IsTag(string)` 直接读取字典，液体适配为已映射的启用位同步原生状态。扩展同一入口下的键映射可以复用已有补丁。公开字典上的直接改写、其他重载各有独立语义。[REV13 物品入口](../../../dist/baselines/rev13-src/GameItem.cs) / [REV13 TagSystem](../../../dist/baselines/rev13-src/TagSystem.cs)

## 兼容层可行性（2026-12-01）

REV13 源码里能直接确定 824 个通过 Tag 方法访问的键，还有 577 处键取自参数、字段、列表或运行时拼接。按旧键可以找到原版读写方，再判断它对应 PO 中的哪项数据、哪次操作。下表的适配状态仍按已交付版本填写。[固定键、调用端点与动态键来源](tag-keys.md)

| 原版用法 | 中间层能做到什么 | 限制 |
|---|---|---|
| 分类启用位，如 `BACKPACK_TAG` | 绑定到实例的 `ps::category/backpack`，让已支持的读写入口使用同一份分类归属。 | 添加分类只影响分类查询。创建背包容量、接收物品和打开面板各有自己的入口。 |
| 多个键共同定义行为，如酵母的类型和效力、容器里的各液体组分 | 旧回调只查询某个组分时，映射该键并返回 PO 当前值即可。来源和目标的已映射液体组分在回调结束时一起提交。 | PO 的内置酵母效力由可共享的只读组件提供，单件酵母改写不能修改共享定义。[酵母能力](../../../src/gameplay/wine/WineIngredients.cs) / [移液操作](../../../src/gameplay/chemistry/LiquidTransfer.cs) |
| 旧模组自有键，只在自己的代码里读写 | 已导入工具在同步回调中通过原对象读写基础 Tag。成功后工具自己的 PO 组件保留相对工厂值的改变，包含清除记录，供下次恢复。 | 可用原版 Tag API 或直接给字段赋值。存档保留原键，组件使用规范 ID。回调结束后保留引用并延迟写入，超出同步提交范围。 |

**其他物品 Tag 的转换。** 可以按 PO 能力为已绑定实例附加相应的旧键。在注册时绑定分类定义，单次查询可直接使用 `ItemCategories.Contains`。旧键增减只改变分类归属；库存容量和准入仍由存储能力决定。

| 一组旧键 | PO 数据来源 | 已核对的行为 |
|---|---|---|
| `INGOT_PURITY_TAG`、`INGOT_PURITY_FAKE_TAG` | `IMetalMaterial.Purity` | 源码中 `SetPurity` 把两键写成同一等级，还更新原生 `ItemFeature` 的成色、估值与显示。两个读取入口可从同一材料等级派生。只改其中一个键或查询原生 Feature 的路径需单独处理。 |
| `STOLEN_TAG`、`STOLEN_VALUE_INT` | `IStolenGoods.IsStolen`、`Heat` | 正常过夜时，REV13 的 `UpdateStolenItem` 在热值降到零时清掉标记。直接调用 `SetHeat(0)` 可以得到“仍有标记、热值为零”的原生状态，离线已对照该调用。柜台出售和订单交付的销赃金额按热值百分比加权，此时贡献为零；常规搜索也不会仅凭零热值查扣该物。另有成就追踪直接检查标记。 |
| 模组私有的字符串、启用位及数值 | 同一原生实例上的私有 Tag | 仅由旧模组读写的字段可以留在适配层。已导入工具保存启用位和有意义的载荷，包括停用但非零的数值。若字段参与 PO 估价、持有或加工，需明确驱动该玩法的组件与通知。 |

金属纯度为源码对照，离线宿主缺少 Unity 本地化环境，未执行原版完整 Feature 更新。赃物对照使用游戏自带 Mono，未向正式包新增这些映射。[原版金属纯度](../../../dist/baselines/rev13-src/IngotPurityHelper.cs) / [PO 金属材料](../../../src/gameplay/manufacturing/MetalMaterial.cs) / [原版赃物](../../../dist/baselines/rev13-src/StolenHelper.cs) / [PO 货物来源](../../../src/gameplay/shop/CounterSecurity.cs)

REV13 与 PO 商店夜间处理的离线对照中，一件热值 25 的自有物品两晚后依次为 7、0，最后清掉赃物标记。PO 样本放在店铺库存的背包内。原版初始化为最高违禁等级的同热值样本首晚也降到 7。原版把常规违禁等级存在一个数值和字符串键中，过夜降热另行查询同名启用位；原版初始化器没有设置那些位。PO 沿用原版内置物品每晚降 18 的结果，复用已有夜间物品快照，在该物品执行普通过夜操作前更新。详见[过夜更新](../../../dist/baselines/rev13-src/StolenHelper.cs)、[PO 店铺夜间处理](../../../src/gameplay/shop/ShopSession.Night.cs)、[销赃计价](../../../dist/baselines/rev13-src/SecData.cs)、[常规搜查](../../../dist/baselines/rev13-src/ContrabandHelper.cs)和[售出记录](../../../dist/baselines/rev13-src/SoldItem.cs)。

**实例与写入时机。** 普通 PO 液体第一次传给旧代码时，适配层创建一个 `VanillaGameItem`。它只调用原版托管基类构造器，不创建 Unity 物体、贴图或窗口。对带有旧操作委托的导入工具，注册时用工厂样品取得定义并销毁样品。第一次使用某一实例时只保留工厂为它创建的原对象，以维持委托捕获的 `this` 和 Tag 引用；具体工厂可能自行创建渲染组件。两种实例都按物品复用，销毁或离店时释放。每次同步写操作复制并核对两个参与者的样品，耗时和临时内存随这两件物品的化学目录大小增长。普通预览执行原版判定。首次绑定导入工具以及原版重建有效 Tag 字典时，适配层浅复制该工具的字典以保留条目引用。已导入工具的私有基础状态可随 PO 存档恢复。槽位上下文仍需分别适配。[物品导入器](../../src/adapters/vanilla/items/VanillaItemRegistration.cs)

**写入约定。** 保留的 Tag 引用可在下一次合法的同步写回调内使用。受支持的写入必须在这次回调返回前完成。回调外延迟修改旧字段不属于支持的操作，适配层不会为此轮询物品。

**离线对照。** 在游戏自带 Mono 中调用未替换的 REV13 程序集，使用只初始化 `state`、`modifiedState` 的原生物品。对原生物品和绑定到 PO 小背包的样本执行同一段 `ModifyTag(..., skipValidate: true)` 回调，在回调入口读取 PO 分类、出口提交启用位。原版 `ContainerHelper.AllowOnlyTaggedItem` 生成的库存准入回调，修改前接受两个样本，取消背包分类后均拒收。PO 物品快照能恢复该变化。PO 恢复分类后，旧回调下次进入时也能读到。此对照覆盖一个预先存在、没有修饰器的键和显式回调边界。未运行 Unity 场景或整局文件互导。

另外复现了三个决定适配上限的原版行为。

- `TagSystem.Clone()` 复制字典，同一键里的 `TagState` 仍是同一个对象。在基础字典里换掉该条目后，被保留的旧引用和旧的有效状态仍能读到彼此后续的字段写入。原版 `GameItem` 会从基础状态浅复制，再施加物品修饰器。映射需分别核对基础值、有效值和 `skipValidate` 的可见时机。
- `GameItem.GetTagReadonly()` 返回单个值的副本，修改它不影响物品。读取缺失键时，原版会在有效状态字典中建一个停用条目。`TagSystem.GetTag()` 返回的则是活引用。
- REV13 自身也有 `state.GetTag(tag).valueInt = value` 的写法（`GameCharacterItem.cs:709`）。同一次回调内的旧代码能立即读回直接写入的原生字段，PO 在同步操作成功结束后提交。离线分类样本另验证了回调结束后直接修改被保留的 `TagState` 只改变原生视图，这种写法超出上面的写入约定。

**存档方向（已确认，待实现）。** PO 本体还原 REV13 内容。两边通常可以对应同一件物品或同一段剧情，但保存结构不同。REV13 的 `PlayerStore.WriteSlotFile` 通过 ES3 保存商店和站点，物品工厂在读取时恢复行为和子库存关系。PO 根据归一化的定义、组件 ID 和快照引用恢复实例。后续提供可选的「原版转 PO」和「PO 转原版」，均生成独立新槽。有损转换前列出具体物品或状态，区分「转换器尚未映射」和「目标端确无对应内容」，由玩家决定继续或取消。日常保存无需双写。该功能未随液体 Tag 接入。[PO 物品快照](../../../src/core/item/ItemFactory.cs) / [PO 整局快照](../../../src/gameplay/newgame/GameRun.cs)

常规 PO 存档只序列化旧工具最近一次成功提交的差量。首次执行前或首次应用已保存的差量时，适配器在游戏主线程读取这件工具的工厂基础状态。每次执行仅临时复制参与的导入工具的非映射基础值与有效值，用于失败回滚；回调结束后释放临时副本。扫描成本随这两件工具的键数增长，快照的大小随改变的私有键数增长。悬停、可用性查询和逐帧更新复用原对象。实机帧耗时和大量模组工具的内存占用未测。

## TagSystem

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `Dictionary<string, TagState> dict` | 部分适配 | 已导入工具、映射物品 | 同步操作中新增、修改或删除工具自身未映射的基础键，可保存在该工具快照里。映射字段按各自的约定提交。 |
| `TagSystem()` | 不适配 | 按键语义映射状态 | 创建原版状态字典。 |
| `TagSystem(TagSystem tagSystem)` | 部分适配 | 液体只读视图 | 复制字典并保留同一组液体 TagState 引用。 |
| `TagSystem Clear()` | 不适配 | 按键语义映射状态 | 清除原版字典中的所有键。 |
| `TagSystem Clone()` | 部分适配 | 液体只读视图 | 浅复制保留液体条目引用，查询仍读取已绑定内容。 |
| `bool IsTag(string tag)` | 部分适配 | 物品 Tag | 读取已映射的分类、货权与液体启用位。 |
| `TagState GetTag(string tag)` | 部分适配 | 物品 Tag | 返回活引用。拖放回调内可提交映射分类的基础启用位、液体组分与温度。 |
| `TagSystem EnableTag(string tag)` | 部分适配 | 显式导入后的工具操作 | 工具回调中启用已映射分类。 |
| `TagSystem DisableTag(string tag)` | 部分适配 | 显式导入后的工具操作 | 工具回调中停用已映射分类。 |
| `TagSystem ToggleTag(string tag)` | 部分适配 | 显式导入后的工具操作 | 工具回调中切换已映射分类。 |
| `bool IsTag(long targetTag)` | 部分适配 | 已导入工具的私有基础状态 | 按原版键查询启用位。 |
| `TagState GetTag(long targetTag)` | 部分适配 | 已导入工具的私有基础状态 | 缺键时初始化并返回原生可变 TagState。 |
| `TagSystem EnableTag(long targetTag)` | 部分适配 | 已导入工具的私有基础状态 | 直接改变原生字典中该键的启用位。 |
| `TagSystem DisableTag(long targetTag)` | 部分适配 | 已导入工具的私有基础状态 | 直接改变原生字典中该键的启用位。 |
| `TagSystem ToggleTag(long targetTag)` | 部分适配 | 已导入工具的私有基础状态 | 直接改变原生字典中该键的启用位。 |
| `bool IsTag<T>(T targetTag) where T : Enum` | 部分适配 | 已导入工具的私有基础状态 | 按原版键查询启用位。 |
| `TagState GetTag<T>(T targetTag) where T : Enum` | 部分适配 | 已导入工具的私有基础状态 | 缺键时初始化并返回原生可变 TagState。 |
| `TagSystem EnableTag<T>(T targetTag) where T : Enum` | 部分适配 | 已导入工具的私有基础状态 | 直接改变原生字典中该键的启用位。 |
| `TagSystem DisableTag<T>(T targetTag) where T : Enum` | 部分适配 | 已导入工具的私有基础状态 | 直接改变原生字典中该键的启用位。 |
| `TagSystem ToggleTag<T>(T targetTag) where T : Enum` | 部分适配 | 已导入工具的私有基础状态 | 直接改变原生字典中该键的启用位。 |
| `string EnumToString<T>(T enumValue) where T : Enum` | 完全适配 | 沿用原版键处理 | 把枚举、数字或字符串编码为原版键或显示名。 |
| `string EnumToDisplayString<T>(T enumValue) where T : Enum` | 完全适配 | 沿用原版键处理 | 把枚举、数字或字符串编码为原版键或显示名。 |
| `string LongToString(long longValue)` | 完全适配 | 沿用原版键处理 | 把枚举、数字或字符串编码为原版键或显示名。 |
| `string StringToDisplayString(string stringValue)` | 完全适配 | 沿用原版键处理 | 把枚举、数字或字符串编码为原版键或显示名。 |

## TagState

| 端点 | PO 状态 | 适配路径 | 行为与边界 |
|---|---|---|---|
| `bool valueEnabled` | 部分适配 | 物品 Tag | 读取映射启用位，导入工具可更改基础分类位。 |
| `int valueInt` | 部分适配 | 液体操作 | 容量、组分或酒瓶阶段的数值栏。同步液体操作内可写组分数量。 |
| `float valueFloat` | 部分适配 | 已导入工具的私有基础状态 | 原版键的标识、启用位或独立数值载荷。 |
| `long valueLong` | 部分适配 | 已导入工具的私有基础状态 | 原版键的标识、启用位或独立数值载荷。 |
| `double valueDouble` | 部分适配 | 液体操作 | 温度的数值栏。同步液体操作内可写温度。 |
| `bool valueBool` | 部分适配 | 已导入工具的私有基础状态 | 原版键的标识、启用位或独立数值载荷。 |
| `string identifier` | 部分适配 | 液体只读视图 | 读取映射键的原版字符串。 |
| `string identifierName` | 部分适配 | 液体只读视图 | 读取原版字符串键的显示标识。 |
| `string valueString` | 部分适配 | 已导入工具的私有基础状态 | 原版键的标识、启用位或独立数值载荷。 |
| `TagState(string identifier, string identifierName)` | 不适配 | 按键语义映射状态 | 构造原版单键状态。 |
| `TagState Clone()` | 部分适配 | 液体只读视图 | 复制当前启用位和数值，副本脱离液体绑定。 |
| `TagState(string key)` | 不适配 | 按键语义映射状态 | 构造原版单键状态。 |
| `bool IsEnabled()` | 部分适配 | 物品 Tag | 读取当前键的启用位。 |
| `TagState SetEnabled(bool enabled)` | 部分适配 | 已导入工具的私有基础状态 | 已导入工具的回调可更改映射分类的基础启用位。 |
| `TagState Enable()` | 部分适配 | 已导入工具的私有基础状态 | 已导入工具的回调可更改映射分类的基础启用位。 |
| `TagState Disable()` | 部分适配 | 已导入工具的私有基础状态 | 已导入工具的回调可更改映射分类的基础启用位。 |
| `TagState ToggleEnabled()` | 部分适配 | 已导入工具的私有基础状态 | 已导入工具的回调可更改映射分类的基础启用位。 |
| `TagState Destroy()` | 部分适配 | 已导入工具的私有基础状态 | 重置载荷并停用此键。 |
| `string GetString()` | 部分适配 | 已导入工具的私有基础状态 | 访问此原生实例的 String 载荷。 |
| `int GetInt()` | 部分适配 | 液体只读视图 | 返回当前原生条目的容量、组分或酒瓶阶段。 |
| `float GetFloat()` | 部分适配 | 已导入工具的私有基础状态 | 访问此原生实例的 Float 载荷。 |
| `long GetLong()` | 部分适配 | 已导入工具的私有基础状态 | 访问此原生实例的 Long 载荷。 |
| `double GetDouble()` | 部分适配 | 液体只读视图 | 返回摄氏温度。 |
| `bool GetBool()` | 部分适配 | 已导入工具的私有基础状态 | 访问此原生实例的 Bool 载荷。 |
| `TagState SetString(string val)` | 部分适配 | 已导入工具的私有基础状态 | 访问此原生实例的 String 载荷。 |
| `TagState SetInt(int val)` | 部分适配 | 导入工具私有状态、已映射的液体操作 | 访问此原生实例的 Int 载荷。 |
| `TagState SetFloat(float val)` | 部分适配 | 已导入工具的私有基础状态 | 访问此原生实例的 Float 载荷。 |
| `TagState SetLong(long val)` | 部分适配 | 已导入工具的私有基础状态 | 访问此原生实例的 Long 载荷。 |
| `TagState SetDouble(double val)` | 部分适配 | 导入工具私有状态、已映射的液体操作 | 访问此原生实例的 Double 载荷。 |
| `TagState SetBool(bool val)` | 部分适配 | 已导入工具的私有基础状态 | 访问此原生实例的 Bool 载荷。 |
| `TagState Set(TagState state)` | 部分适配 | 已导入工具的私有基础状态 | 复制载荷，保留目标当前的启用位。 |
| `TagState Reset()` | 部分适配 | 已导入工具的私有基础状态 | 将各类型载荷归零，保留启用位。 |
| `void UpdateReadableName(string keyReadableName)` | 完全适配 | 沿用原版键处理 | 使用或更新原版显示标识。 |
| `string ToString()` | 完全适配 | 沿用原版键处理 | 使用或更新原版显示标识。 |
