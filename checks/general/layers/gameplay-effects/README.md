# 玩法效果的逐目录核对

2026-12-03 按效果的提供方、数值的持有者、写入、实际读取和恢复路径核对。目录表对应 gameplay 根文件和 22 个子目录，本次核对时共 433 个 C# 文件。表内列出各目录有代表性的源码入口。“待改”表示已定位到调用方，尚未迁移。实测范围列在表后。

| 玩法目录 | 入口及结论 |
| --- | --- |
| 根目录 | [GameplayRandom](../../../../src/gameplay/GameplayRandom.cs) 提供线程局部随机源。随机数在行动结算时取用。同一线程多局共用序列是另外的运行时议题。 |
| agriculture | [动物性状](../../../../src/gameplay/agriculture/genetics/AnimalGenome.cs)和[血清](../../../../src/gameplay/agriculture/husbandry/LivestockSerum.cs)有可撤销的百分比叠加，见下文。作物按单粒种子的基因版本失效。鱼种的产苗、收获属于定义侧的工厂扩展点。 |
| audio | [GameItemSoundBindings](../../../../src/gameplay/audio/GameItemSoundBindings.cs)给实际交互绑定音效。点击、启停是瞬时触发。 |
| bootstrap | [BaseGameContent](../../../../src/gameplay/bootstrap/BaseGameContent.cs)组装注册贡献。玩法依赖的声明和初始化顺序应在注册流程迁移时核对。 |
| chemistry | [蒸发器](../../../../src/gameplay/chemistry/Evaporator.cs)同时接受通用模块和溶剂回收。本轮已消除双契约数值重复计入。反应按实际成分变化推进。[试剂供货](../../../../src/gameplay/chemistry/ChemicalSupplies.cs)从本店的供货资格读取解锁效果。 |
| dialogue | [ItemActionText](../../../../src/gameplay/dialogue/ItemActionText.cs)提供交互文本，语言变化由本地化服务处理。 |
| machines | [ModuleAffixBinding](../../../../src/gameplay/machines/ModuleAffixBinding.cs)按词缀实例挂载、失效和清理。顶边、侧边、接收器、负反馈、支持节点已迁移。专用模块由各玩法在 module_stat_readers 流登记契约及数值读法。邻接计算、Tooltip 使用同一份已冻结定义。投影仪的次日吸引力由本店持有，有效期依照供电运行日。 |
| manufacturing | [装备评级](../../../../src/gameplay/manufacturing/PrintedEquipment.cs)读取[插槽配件](../../../../src/gameplay/manufacturing/EquipmentSockets.cs)时使用由槽位版本及子件信息通知失效的汇总缓存，恢复后按新的配件重建。消音取最大值，逐项截断顺序也要保留。熔炉的双契约耗电本轮已修正。 |
| medical | [TreatableAddictions](../../../../src/gameplay/nutrition/TreatableAddictions.cs)持有当前玩家可治疗的来源和已挂载的效果。夜报使用这些效果的报告回调，治疗成功时解绑。 |
| menu | [MainMenuScene](../../../../src/gameplay/menu/MainMenuScene.cs)中的选择和取消跟随窗口实例，窗口关闭时结束。 |
| newgame | [DependencePerk](../../../../src/gameplay/newgame/ShopOpenings.cs)为每项已持有特性创建一个 [WithdrawalEffect](../../../../src/gameplay/nutrition/WithdrawalEffect.cs)。使用及缓解时钟的有效值跨过三天时更新该来源的报价罚值，治疗后解除订阅。 |
| nutrition | [RefrigeratedGoods](../../../../src/gameplay/nutrition/RefrigeratedGoods.cs)已用物品自己的来源挂载价格贡献。是否保冷由商品和容器条件决定。食用与治疗直接结算。 |
| outing | [OutingNightReport](../../../../src/gameplay/outing/OutingNightReport.cs)在夜结时输出结果。与携带工具、搜索次数有关的规则见 scavenging。 |
| perks | [MindReprogrammer](../../../../src/gameplay/perks/MindReprogrammer.cs)操作玩家实际选择的特性。特性造成的跨玩法持续收益应由各特性提供方挂载。 |
| processing | [TurboBoost](../../../../src/gameplay/processing/TurboBoost.cs)负责尝试当前加工及其收费、反馈，预检与执行应保留独立语义。 |
| purifier | [PurifierMachine](../../../../src/gameplay/purifier/PurifierMachine.cs)在通用数值和专用数值之间择一。净化能力、实际投料与耗材依照机器运行结算。 |
| registration | [DefinitionWriter](../../../../src/gameplay/registration/DefinitionWriter.cs)在注册期按 RID 提供定义和函数编辑入口。运行时的词缀数据、订阅以及来源分别由物品持有。 |
| scavenging | [DumpingGroundActivity](../../../../src/gameplay/scavenging/DumpingGroundActivity.cs)使用目的地的预览函数。玩家的搜索上限、许可和风险倍率由规则提供方挂载。手电在持有者或祖先容器变化后，向对应玩家报告当前种类。地面与携带状态共用一个可用计数，地上物品仍无货主。工具范围包括外出地面、装备与可访问的内层容器；店内的同名工具不应生效。可用工具按种类计数，成功搜索后按 ToolDrops 的注册顺序结算材料与扫描仪奖励。扫描仪只在执行成功搜索时按原顺序查找第一件有效设备。 |
| shop | [ShopImprovements](../../../../src/gameplay/shop/ShopImprovements.cs)读取本店的展示与推广效果。各网络升级通过 WhileHeld 挂载权益，购入时一次性扩容、发奖由购买路径单独执行。[LotteryLuck](../../../../src/gameplay/shop/LotteryLuck.cs)在玩家装配时分别订阅持币和幸运天数。喝药、外部改值、跨日和恢复共用玩家的属性入口。报警器双契约耗电本轮已修正。 |
| story | [JacksonStock](../../../../src/gameplay/story/content/JacksonStock.cs)和展示柜访客读取本店供货资格与信号。信号由展示柜内实现 IDisplaySignal 的物品发布，各店独立统计。一次性剧情旗标和访客出场条件仍由对应剧情定义持有。 |
| trade | [VisitTradeRegistration](../../../../src/gameplay/trade/VisitTradeRegistration.cs)区分新访客和恢复。持有状态引起的报价修正随来访实例，首次来访的预算掷骰只执行一次。 |
| upgrades | [Upgradable](../../../../src/gameplay/upgrades/Upgradable.cs)公开预检和执行槽。材料消耗、扣费与扩容属于成功执行时的操作。模组可在已有 CanUpgrade 和 TryUpgrade 上按规则 RID 调整预检与执行。 |
| wine | [WineBottle](../../../../src/gameplay/wine/WineBottle.cs)的默认产物与阶段分类均通过定义上的函数槽执行。过夜陈酿改变酒瓶本身，读档重建持续效果时须保留既有酒龄。 |

## 持有者与失效范围

- 模块的基础加成由模块提供。位置输入由物品持有者变更和对应机器槽位的布局事件唤醒，相邻基础加成改变则由相邻模块通知。外部词缀可在自己的挂载槽里订阅其他实际输入，并把解绑函数交给本次绑定。
- 血清涉及同一动物身上同时生效的多个来源。用药量是永久状态，百分比贡献由用量重建。永久的等位基因、累计加成以及疾病惩罚另行持有，读档保留原有的永久惩罚。
- 店铺还包含[世界市场日历](../../../../src/gameplay/shop/WorldMarketCalendar.cs)、交易条款、顾客生成和多个窗口。市场类别指数可随世界日历变化，个别商品的理由行取决于本次报价，外出事件还需在当前店铺求适用条件。黑灯的同种信号由展示柜按频道汇总；电话应答、夜间服务和订单的行为由对应定义持有。
- 后续回归应列入直接写玩家属性、同名多来源、原地变化与跨日、导出后重装，以及新局和恢复不会重复发放。仅统计公开声明不能证明这些路径可用。

## 运行时助手的核查

从仓库根目录运行 `dotnet run --project checks/general/layers/MemberAudit/MemberAudit.csproj -c Release -- --helpers`。它读取 Hosts 和 Gameplay 的 C# 语法树，列出静态方法中直接修改属性、发布或订阅事件、转移或销毁物品、执行买卖、向来访队列加人等操作。默认 CI 也检查同时直接写属性基础值和修饰项的静态函数。名称不参与判定。清单仅覆盖已识别的直接调用，间接委托、注册闭包、第三方写法和只读规则表还须从装配与调用点追踪。

| 核查对象 | 运行时归属及依据 |
| --- | --- |
| 玩家交易与幸运 | [PlayerTradeTerms](../../../../src/gameplay/trade/PlayerTradeTerms.cs)装配时绑定两个报价属性。报价读取缓存，展开明细才按来源合并理由。幸运药和硬币分别维护 +75、+5，持有多枚硬币按有无计算。戒断、药效都推进持久的基础天数，临时偏移只影响有效读数。 |
| 交易、安保、鉴定、许可 | [TradeSession](../../../../src/hosts/trade/TradeSystem.cs)持有当次交易双方、交割回调、忙碌和关闭状态。议价也经过该会话。柜台动作、鉴定报价、许可发放和撤销分别由店铺中的 CounterSecuritySession、ShopAppraisal、FirearmLicensing 调度。许可资格仍归玩家的 ITradePermits。 |
| 拾荒伤势 | [IScavengingInjuries](../../../../src/gameplay/scavenging/ScavengingInjuries.cs)由拾荒玩法装配到每个玩家上。其伤势属性保存在该玩家的属性表，敷料、拾荒和过夜操作均通过该能力执行。 |
| 常规访客 | [RegularVisitorWeight.Definitions](../../../../src/gameplay/story/content/RegularVisitors.cs)按顾客 RID 接受三个吸引力区间的抽选权重。原有 18 条走同一注册流。发布时校验权重总量，店铺的访客生成实例使用同一份只读表；每日抽选仍检查本店的准入和重访冷却。 |
| 化学配方 | [ChemicalRecipeWriter](../../../../src/gameplay/chemistry/ChemicalWriters.cs)登记配方与反应入口。[ChemicalScheduler](../../../../src/gameplay/chemistry/ChemicalScheduler.cs)按目录持有它们，注册后依次在当前液体的工作数据上执行。 |
| 其余候选 | LouVisits、FugitiveReturns、FactionVisitors、AugVisitors 的多阶段剧情与排期，以及 RoutineInspection、LunInspection 的检查和没收，仍有静态调度。后续按对应剧情或检查实例核查存读、事件次序与跨店隔离。StockProcessing 的产物交付、残余物销毁和 HeavyEquipment 的产物归还须跟随一次实际操作核对。UI 子节点清理及失败时释放临时物品也会命中，命中本身不能判定存在持续状态。 |

上述订阅在玩家持有线程触发。改天数只唤醒订阅该时钟的效果；同侧变化直接返回，跨阈值才折叠该报价或幸运属性的活动修饰。注册和移除治疗来源遍历本玩家的活跃治疗项。普通报价不遍历库存。没有新增每帧计时器，实机帧耗时未测。

## 运行与验证

`gameplay/machines` 由外部贡献方走公开注册流，在真实机器容器中验证两个边缘同时生效、旋转移动、失败回滚、基础值更新、跨模块通知、整机恢复、一次性学习、销毁与双契约耗电。`gameplay/agriculture` 验证动态占格变更的通知时点与相关玩法。`gameplay/manufacturing` 运行生产链。

模块数值在持有线程读取已合成的值。写入基础数值需逐项折叠该模块的活动修饰。放置操作在最外层交割结束后通知，同一次交割内同一效果合并一次。专用模块的 Tooltip 首次按优先级查找绑定，后续直接使用已绑定的读取函数。邻接变化时才按已登记契约数查找专用读法。可变专用模块须在数值变更时发布物品信息变更，漏发会使邻居沿用旧值直到下次布局或信息通知。位置变化波及安装在同一模块区的观察者，邻接规则检查对应物品的占格边界和实际邻居。抽出、读回或销毁时解绑旧引用。血清的贡献按每只动物、每种活跃血清分开持有。生效和耗尽时只更新该血清影响的性状，重复读属性不遍历药物。这里的性能数据来自离线 .NET 套件，Unity 的主线程帧耗时需要实机测量。

### 本批的运行成本与回归

- 玩家规则由各特性挂载与撤销。手电转移只重查该工具的持有链与可访问性。一次风险预览读取已合成的倍率。同类工具从随身移到地面时仍属于同一玩家的外出区域，切换区域不会改变该倍率。地点事件排期或适用条件变化时，各店按活跃地点事件更新本店修饰。成功搜索时会创建两个投放回调并调用 ToolDrops；三种材料工具分别读取玩家已有计数，扫描仪沿本次外出的物品依次查到第一台有效设备为止。预览与空闲帧均不会执行掉落回调。
- 装备首次查询或收到插槽、配件通知后，至多处理八格、六项评级。命中缓存后按评级索引读取数值。自定义配件原地变更应通知物品信息变化，否则最迟在下一次插槽变化或信息通知时重建。`gameplay/manufacturing` 检查连续 100 次读取不会再次调用配件公式。
- 展示柜布局变化时解绑旧信号。下次读取按当前柜内物品重建订阅与计数。频道变化只失效计数，普通读取按频道查找。账户持有行为、日历和玩家物品订阅均在所属运行线程执行，实机帧时未测。
- `general/scenes` 覆盖特性与地点赠送次数的先后、地面与随身各一把手电、单独撤回工具规则、不同种类按注册顺序各掉落一次、两种展示物品共享频道并切换、两店权益隔离、恢复失败撤回新权益并恢复原权益。正常购买、重复读回和消费分别验证；一次性奖励只在购买发放。
