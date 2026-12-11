# 6. 宿主服务与事件协作

当状态属于“整家店铺”“当前玩家”或“顾客这一次进店”，而不是某一件物品时，把它封装成组件挂到对应的**宿主**上。

## 四个运行时宿主的作用域

| 宿主 | 生命周期 | 常见用途 | 可查契约表 |
| :--- | :--- | :--- | :--- |
| `GameRun` | 贯穿整局存档 | 开局配置、难度、共享日历与全局运行状态 | [查看契约](/reference/hosts/game-run) |
| `Player` | 单个玩家实例 | 类型化玩家属性、特性、随身背包与外出状态 | [查看契约](/reference/hosts/player) |
| `ShopSession` | 单家店铺会话 | 货架网格、水电账单、订单板、安保与店铺级账本 | [查看契约](/reference/hosts/shop-session) |
| `ShopVisit` | 单次顾客来访 | 对话、议价、易货、委托与当次治安判定 | [查看契约](/reference/hosts/shop-visit) |

宿主同样遵循**精确契约匹配**与薄容器分工：宿主本身负责生命周期托管与按接口索引，具体业务状态留在各自挂载的组件里。

## 第一步：定义自己的宿主服务组件

假设我们要统计这家店铺累计补货的次数。与物品组件一样，先定义接口（实现 `IComponent`），再写实现类：

<<< @/../examples/SupplyPack/ShopSupplyLedger.cs#host-service

## 第二步：在店铺创建时挂载

在注册阶段调用 `OnShopCreated`，每当框架初始化一个 `ShopSession` 时，就会执行回调为你挂上该店铺独立的服务实例：

<<< @/../examples/SupplyPack/SupplyPackContent.cs#register-shop-host

多店铺会话之间各自持有独立的 `ShopSupplyLedger`，避免使用静态全局字段导致读档串档或跨存档污染状态。

## 定义轻量事件结构

当模块之间需要解耦通知（例如补货完成后通知统计或音效模块），优先使用只读 `struct` 定义事件载荷并通过 `EventBus` 发布与订阅：

<<< @/../examples/SupplyPack/ShopSupplyLedger.cs#custom-event

## 与其他模组协作的三件套

设计希望被其他模组二次扩展的系统时，优先暴露以下三种契约而不是公开可变静态集合：

- **新增 `ContentFlow<TWriter, TResult>`**：开放可供多方注册、排序与覆盖的内容目录（详见 [注册流索引](/reference/flows/)）。
- **暴露 `HandlerSlot<T>`**：开放可被追加或替换的策略回调，按注册顺序协作执行。
- **暴露 `IModifiableProperty<TValue, TModifier>`**：开放可按来源标识增删的数值修正项（正如第 4 章中的 `IRationCharge.MaxCharges`）。

## 恭喜完成起步教程

至此你已经走完了 ProbablyOverhaul 模组开发的核心闭环。接下来可以按需要继续阅读：

- [架构与生命周期速览](/guide/architecture)：用一张流程图看清启动阶段、依赖排序与宿主层级。
- [扩展与修改原版物品](/guide/recipes/items-and-patching)：在不重写定义的前提下给原版物品加分类、调价或附加组件。
- [各玩法系统扩展地图](/guide/recipes/extending-gameplay)：按 9 大功能域快速定位水培、化学、机器、枪械、商店与剧情的接入点。
- [注册流索引](/reference/flows/) 与 [内置物品目录](/reference/catalog/items)：写代码时随时速查具体 ID 与接口。
