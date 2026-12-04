# Hosts 与 Gameplay 分层验收

从仓库根运行以下命令。第一条只依赖 .NET SDK，自行发现模块、子目录、partial 类型和本地声明的枚举、委托。第二、三条使用项目的游戏程序集引用，分别隔离编译 Feature 及以下、Hosts 及以下的源码。

```powershell
dotnet run --project checks/general/layers/MemberAudit/MemberAudit.csproj -c Release -- --members
dotnet build checks/general/layers/Layers.csproj -c Release -p:Layer=Feature
dotnet build checks/general/layers/Layers.csproj -c Release -p:Layer=Hosts
```

CI 对越出 Core 四个框架目录及其命名空间的实现报错，并单独编译和运行只含 Core 的套件。成员检查对宿主和玩法内公开、受保护及程序集可见的基础类型字段报错，涵盖内部类型和可空枚举。常量和静态只读标识可直接声明。复杂对象可以保留字段。私有缓存、同步标记、需要按引用传递的内部数据按实际用途保留。

`--members` 另列出各目录的实例字段数、公开基础属性和实例方法数、函数槽、可修饰属性、直接公布的委托，以及需检查归属的可写静态字段。方法重载分别统计。存放在数组中、由方法返回的句柄不会计入函数槽属性数。SDK 检查读取源码，不加载 Unity 或第三方程序集。表中数量描述声明，是否真的支持其他模组修改还需沿登记、调用和恢复路径验证。

## 2026-12-03 核对范围

`hosts` 有 67 个 C# 文件。`gameplay` 本轮初查有 432 个 C# 文件，分布于 22 个目录和根文件 `GameplayRandom.cs`。下面是这次核对的入口和证据范围。各目录的声明明细由上述命令从当前源码生成。

| 目录 | 核对点 |
| --- | --- |
| hosts/dialogue、hosts/story | 对话游标由实际运行的会话通知持有者。故事宿主维护剧情进度与订阅，具体访客剧情在 gameplay/story。 |
| hosts/player、hosts/run | 创建玩家、附加组件、读取状态、恢复和释放。声望、随身库存、外出、属性和剧情旗标使用组件自己的 RID。世界与店铺的归属分别由运行实例和店铺维护。 |
| hosts/shop、hosts/trade | 核对店铺根存档、等候和当前顾客、交割、报价、外出和返回。账务等十个组件各自恢复状态。可选的顾客组件由顾客流登记构造器，等候时也可恢复和再保存。 |
| gameplay/registration、bootstrap | 通用定义 writer 在开放的同一流程内支持按 RID 取得当前定义。专用目录继续由各自 writer 管理。BuiltInFlows 仍直接列出部分玩法流程及其顺序。 |
| gameplay/agriculture、purifier、wine | 核对物种、机器输入、处理公式与存读。RAS 的六种输入通过角色选择各自的注册槽。鱼类的生产工厂、酒瓶的默认产物和阶段分类均可由定义 writer 编辑。 |
| gameplay/chemistry、processing、manufacturing | 化学配方的主算式、前后钩子和实际调度共用一个槽。配方替换、移除、同批后处理和失效 writer 都有检查。加工结算与面板传入的渲染回调分别盘点。 |
| gameplay/machines、upgrades | 投影加成归本店，叠加和撤销作用在吸引力调整上。充能与电费折扣由升级所属玩法挂载。本体升级和工件准入已有公开槽。模块词缀的初始化、使用、显示、挂载和卸载均已开放函数槽。布局加成按物品实例订阅。 |
| gameplay/medical、scavenging、nutrition、outing | 绷带定义和治疗能力分别由医疗和拾荒登记。检查玩家属性、随身槽与外出返回路径。食品和药物结算还有普通方法，声明盘点不证明每个公式都能被外部钩住。 |
| gameplay/shop、trade | 普通网格容器由定义决定容量和准入。夜间服务、市场日历与顾客交易各自提供可编辑函数槽。库存恢复、顾客香水和议价效果、网络升级与转换器按实际调用验证。 |
| gameplay/newgame、perks、story | 核对起始物品、开局效果、剧情注册与持有者。玩家的特性集合、挂载与解绑流程仍由 Player 实现。 |
| gameplay/audio、dialogue、menu | 核对原版内容贡献、提示文本和菜单输入。单次窗口的取消、绘制、翻页回调由界面实例持有。 |
| gameplay 根目录 | GameplayRandom 使用线程局部随机源。它在同一线程的多局间共享随机序列，本轮未引入按局随机流。 |

## 已验证的外部调用

- `general/flows` 编译单独的贡献方程序集，修改原有背包的行列、追加物品准入判断，通过创建、实际放置和存读检查结果。
- `hosts/shop` 通过注册入口为两家店挂载彼此独立的组件，验证根对象把存读交给正确组件。 `gameplay/trade` 校验等候及当前顾客的效果和再次保存。
- `general/scenes` 中两个有依赖关系的模组分别定义、修改网络升级。真实购买路径验证折价七点、追加一件奖励和替换主回调。奖励准备失败会释放临时物品。
- `gameplay/chemical` 在装有液体的物品上运行已替换且含额外钩子的配方，验证最终液量、产物和调用次数。
- `general/playtest-audit` 使用 REV13 导出资料校验充能器、投影仪和库存显示。开局授予、正常购买和恢复都能重建充能倍率与计费规则。投影加成移除后保留其他来源的修正。此处为离线夹具。

逐目录的动态效果结论、失效来源及后续工作见[玩法效果核对](gameplay-effects/README.md)。

## 定义与调用方的回归范围

| 持有者 | 已迁移入口 | 验证 |
| --- | --- | --- |
| 顾客、电话、目的地 | 来访装配、报价、初始预算、回款、买卖修正、应答、发现、进场准备 | `general/scenes` 用两个内容贡献者改动报价和预算，然后通过在场顾客的交易能力读取结果。 |
| 服务、市场、订单 | 服务报价、预计账单、扣费、夜结、市场事件、集团行动和订单的规则分别由定义持有 | `general/scenes`、`general/story-rev13` 和 `gameplay/trade` 验证实际流程。 |
| 物种、加工与鉴定 | 物种装配、收获、酒瓶产物及阶段分类、鉴定物生成均发布为函数槽 | `gameplay/agriculture`、`gameplay/wine`、`gameplay/appraisal`。 |
| 玩家、店铺和本局 | 特性挂载、撤回及开局阶段通过所属定义调用。剧情进度由剧情注册到本局。网络账户在授予、消费和恢复时分别挂载与释放本店的权益。 | `hosts/run`、`hosts/story`、`general/resilience`、`general/scenes`。 |

成员检查会拒绝 `FunctionDefinition` 子类直接公开委托属性。运行中一次性的界面操作、报价明细接收函数和注册时的构造参数具有独立的使用寿命。BuiltInFlows 当前仍负责内置流之间的组合顺序。多阶段访客剧情与检查实例的后续核对见[逐目录清单](gameplay-effects/README.md)。

## 运行成本

定义查询复用注册批次的索引，按当前流程和 RID 查找。其空间随已登记定义数增长，发布或失败后释放索引引用。注册增加的耗时未单独测量。充能和资费由实际持有的升级贡献修饰，授予或失去时更新；恢复按本店持有记录的差异调整。账单和机器在主线程读取本店已计算的数值，购买价与电量的读操作均不扫描库存。宿主状态段只在保存与恢复时按永久组件枚举。静态检查只在开发命令或 CI 中运行。
