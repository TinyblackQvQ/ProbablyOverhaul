# REV13 原版模组 API 适配状态

> 本表记录 2026-12-02 归档前的端点状态。当前 PO 的扩展方式见[归档说明](../../README.md)。

基线为 Probably Stolen REV13，最近核对日期为 2026-12-01。本文回答的是旧模组调用某个原版入口时，在 PO 的一局游戏中可以得到什么结果。每个重载、事件和物品行为委托单独列出。

| 要查的问题 | 端点清单 |
|---|---|
| 旧物品能否被发现、生成、导入或操作？ | [物品目录、GameItem 状态入口及 51 个实例行为委托](items.md) |
| 一个旧模组调用的辅助方法接到哪里？ | [ModHelper 全部 145 个公开静态方法签名](mod-helper.md) |
| PO 游戏内哪个阶段会通知旧订阅者？ | [ModHook 全部 44 个事件及 REV13 触发点](mod-hook.md) |
| 模组绕过 ModHelper，直接向注册表写入会怎样？ | [直接注册表、加载器生命周期与界面入口](registries.md) |
| 模组直接操作 Tag 字典、启用位或数值会怎样？ | [TagSystem 和 TagState 的字段、方法与重载](tags.md) |

以下判断以旧模组原样安装为前提。目录可枚举、贴图可加载、商品可购买，各自只能证明对应的操作。物品委托若需要原生 `GameItem`、库存或 Tag，须核对玩家使用物品时回调收到的实例以及最终写入的状态。[物品端点](items.md)

## 如何读状态

| 状态 | 含义 |
|---|---|
| 完全适配 | 旧模组直接使用此端点，可以在 PO 中完成该端点的全部原版职责。 |
| 部分适配 | 旧模组直接使用此端点，有列明的功能生效，其他功能或输入仍有缺口。 |
| 不适配 | 旧模组通过此端点无法在 PO 中发挥该项能力。 |

“适配路径”说明调用经过的位置或仍缺的连接。单独的实验、手工导入和要求作者改用 PO API 都不计入适配。设置窗口如果仍由原版控件调用读写委托，则按该控件实际完成的操作判断。该委托内部若再调用其他游戏 API，分别查相应端点。

## 注册回调的执行时机

| 原版入口 | 能在哪一阶段适配 | 已核实的边界 |
|---|---|---|
| `ModHelper.AddDifficulty(..., configure, basedOn, ...)` | 原版克隆基础规则并执行一次 `configure`。PO 注册难度时可以读取登记后的规则，以模组来源和原版 ID 建立 `ResourceId` 映射。 | 在游戏自带 Mono 中用原注册入口设置加价 37%、电费倍率 4，离线转换后从 PO 难度目录读回两值，回调共执行一次。PO 完成注册后，原版 `ModifyDifficulty` 把倍率改为 7，PO 目录中仍为 4。动态标题、显示顺序及后续修改需要分别接入。 |
| `ModHelper.AddNetworkUpgrade(..., onUnlock, ...)` | 标题与说明保留为显示时读取的委托，奖励保留到实际解锁，前置升级按来源解析。 | REV13 先写入已解锁状态，再执行奖励，然后处理冷却并发出 `OnNetworkUpgradeUnlocked`。PO 的 `ApplyToShop` 发生在写入购买记录前，购买事件发生在扣费并放置奖励后。奖励内部若查询本次升级是否解锁，所见状态取决于调用点。 |
| `PlantDefinition.OnHarvest`、`onGrowTick` | 同一物种可以复用定义和已登记的回调。触发时需把此次种子、机器、模块和产物接到对应 PO 实例。 | 旧收获回调可通过 `PlantHarvestContext.OutputById` 创建物品并写入输出格，只传一份植物参数无法交付产物。 |
| 物品工厂安装的 `onActivateSlotItemFunc`、`onToggleSlotItemFunc` | 发布时保存工厂，在每件物品上持有该工厂创建的委托。接 PO 操作时还需提供该次操作的库存和槽位。 | REV13 的激活操作先取得当前槽位，依次调用物品及父库存的委托。旧回调查货权、转移物品或打开窗口时，还要对应真实的 PO 持有人、库存和窗口。 |

难度数据的两字段对照是一次离线可行性验证。现有正式加载器尚未自动导入这些新难度、升级或植物。[原版注册入口](../../../dist/baselines/rev13-src/ModHelper.cs) / [原版网络解锁](../../../dist/baselines/rev13-src/NetworkUpgrade.cs) / [PO 网络购买](../../../src/gameplay/shop/NetworkUpgrade.cs) / [原版收获上下文](../../../dist/baselines/rev13-src/PlantHarvestContext.cs)

## 文件形式的内容入口

| 原版模组包路径 | PO 状态 | 已核对范围 |
|---|---|---|
| `Localization/<locale>.csv` | 完全适配 | 正式包从启用模组的语言表导入对应来源。旧模组的 GetLocalized 仍由同一原版语言服务处理。 |
| `Textures/Items/` | 完全适配 | 已索引模组的物品 Sprite 可按资源标识解析。 |
| `Textures/Paper/` | 完全适配 | 可解析原生纸张 Sprite；书籍定义与交互另见注册表页。 |
| `Textures/` | 完全适配 | 可通过启用模组的纹理表解析 Texture。 |
| `Sounds/` | 完全适配 | 可读取模组音频，异步装载完成由原版通知。 |
| `LootTables/*.json` | 不适配 | 原版加载器登记表、组与补丁；PO 商店的掉落表通过独立流程发布。 |
| `Books/*.json` | 不适配 | 原版可生成页面和书本物品；PO 尚无对应的通用导入。 |

资源读取与命名空间见 [VanillaAssets](../../src/adapters/vanilla/loader/VanillaAssets.cs) 和 [VanillaModIds](../../src/adapters/vanilla/loader/VanillaModIds.cs)。PO 内容发布时序见 [InstalledGameContent](../../src/adapters/vanilla/loader/InstalledGameContent.cs)。

## 核对依据与维护

- 本次状态依据 REV13 声明、事件触发方和 PO 正式入口的源码。隔离游戏的既有目录和普通商品样例只覆盖注明的行为。仓库中的[语言查询对照](../../checks/compatibility/i18n/Program.cs)与[设置分组和开关对照](../../checks/compatibility/option-section/Program.cs)记录了各自的输入和比较项。
- 修改适配器时，更新对应类型及签名的行，注明调用方向、实际生效阶段、支持的输入和证据。若两个重载走不同路径，分别登记结论。原版基线升级时核对签名增删和事件触发位置。
- 将某个旧入口列为已验证时，在该行给出原版与 PO 在相同初始状态下的可观察结果，并区分离线夹具与实机。涉及工具、机器或容器时，按实际职责核对交割、作用对象、持久状态和 UI 操作。
- 清单聚焦原版模组注册及相邻运行接口。直接注册表页按已核查的内容领域收录；游戏全部 public 成员、Harmony 的任意补丁目标和每个工坊包的整包兼容性不在端点计数内。
