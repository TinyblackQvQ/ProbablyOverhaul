# 架构与生命周期速览

如果你已经跟着起步教程写完 `SupplyPack`，这一页把前面分散接触到的几个核心概念拼成一张全景图。

## 为什么不用继承体系

在模组共存场景里，单继承很快会撞墙：A 模组想让箱子支持冷藏，B 模组想给同一个箱子加密码锁，双方无法同时替换它的基类。ProbablyOverhaul 因此采用两套解耦机制：

- **启动期：有序注册流（`ContentFlow`）** —— 所有模组在统一管线里分阶段提交或修改定义，阶段结束后冻结为只读目录。
- **运行期：薄宿主 + 组合组件** —— `GameRun`、`Player`、`ShopSession`、`ShopVisit` 与 `IGameItem` 负责托管生命周期并按准确接口类型索引组件，具体业务数据和规则各自落在独立组件中。

## 启动与加载生命周期

从游戏启用模组到进入主菜单，框架按以下顺序推进（画布支持拖拽平移与滚轮缩放）：

```mermaid
flowchart LR
  S1["1. IMod.OnEnable\n提交 ContentMod"]
  S2["2. ConfigureRegistration\n挂载 OnRegister / OnPostRegister"]
  S3["3. 拓扑排序\n按顺序与显式 After/Before 排列"]
  S4["4. 逐流执行写入器\nOnPre → OnRegister → OnPost → Freeze"]
  S5["5. PreparingAssets\n后台并行读取贴图与音频"]
  S6["6. Publish\n主线程上传资源并激活只读目录"]
  S1 --> S2 --> S3 --> S4 --> S5 --> S6
```

## 注册流与执行顺序

每个 `ContentFlow<TWriter, TResult>` 对应一类内容目录（例如 `BuiltInFlows.Assets`、`BuiltInFlows.Categories`、`BuiltInFlows.Items`）。同一个流内部还细分为三个回调时机：

1. **`OnPreRegister`**：适合在大多数内容注册前准备基础钩子或默认条目。
2. **`OnRegister`**：常规入口，用来注册你自己的新物品、配方、贴图、分类与服务。
3. **`OnPostRegister`**：所有常规定义都已提交、但目录尚未冻结，适合在这里读取并修改原版或其他模组注册的条目。

当你需要精确控制与其他流的先后关系时，流定义支持声明顺序或显式 `After` / `Before` 依赖；各流的具体次序可在 [注册流索引](/reference/flows/) 中按 9 大功能域查阅。

## 宿主作用域与层级关系

写新功能时，先问自己“这份数据应该跟着谁生、跟着谁灭”，再挑对应的宿主挂载：

```mermaid
flowchart TD
  Run["GameRun\n整局存档：开局剧本、难度、共享日历"]
  Player["Player\n单个玩家：属性键、特性、随身背包、声望"]
  Shop["ShopSession\n单家店铺：货架网格、水电、订单板、安保、店铺服务"]
  Visit["ShopVisit\n单次顾客来访：对话、议价、易货、当次治安"]
  Item["IGameItem\n单个物品实例：占格、容器、耐久/状态、窗口、提示"]
  Run --> Player
  Run --> Shop
  Shop --> Visit
  Player -.持有.-> Item
  Shop -.陈列与存放.-> Item
  Visit -.携带.-> Item
```

- **别把局内状态塞进 `static` 字段**：改挂到对应宿主上，多店铺、读档回退与单元测试都能自然隔离。
- **按精确接口类型存取**：`Set<IMyService>(impl)` 后统一用 `Get<IMyService>()` 或 `TryGet<IMyService>(out var svc)` 检索。
- **组件实例独占宿主**：携带可变状态的组件每次装配都创建新实例；无状态只读组件实现 `ISharableComponent` 后可在同类物品间共享。

## 延伸阅读

- [起步教程 4：编写物品组件与存档状态](/guide/getting-started/components-and-state)
- [起步教程 6：宿主服务与事件协作](/guide/getting-started/events-and-hosts)
- [宿主与物品能力索引](/reference/hosts/)
- [框架内部生命周期实现](/advanced/lifecycle)
