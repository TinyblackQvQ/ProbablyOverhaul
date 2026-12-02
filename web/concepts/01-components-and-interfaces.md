# 核心概念：组件能力与接口继承

刚开始阅读 ProbablyOverhaul 源码时，常见的疑问是：**为何既有挂载在 `item.Components` 上的组件实例，又有大量直接由类实现的 `interface`？**

理解二者的职责分工，是正确使用本框架的前提。

---

## 一、组件能力与接口继承

两者的核心区别如下：

- **组件能力（挂载到宿主上的 `ItemComponent` / `IComponent` 实例）**：**为特定实例赋予某个能力。**
  - 新建物品实例最初仅包含 ID、名称、占格等基础属性。
  - 若需使其具备容器或液体储藏功能，需向该实例挂载 `LiquidContainer`、`ItemGridContainer` 等组件。
  - 组件可以在定义发布后甚至运行期间追加或替换。第三方模组可以在不修改原定义类的情况下，为原版物品追加附加组件，或替换现有的信息显示行为。
- **继承接口（`interface`）**：**约束某个对象或组件应当对外提供哪些能力。**
  - 业务系统与外部对象交互时，不依赖具体实现类，仅查询约定的接口。
  - 例如，参与热交换的物品须实现 `IItemTemperature`，支持拖入换装的容器须实现 `IItemPutReceiver`。接口提供了编译期可检查的成员规范，确保实现类完整提供所需方法与属性。

### 实际代码中的协作方式

1. **定义能力接口**：
   ```csharp
   public interface IItemCalories : IItemComponent
   {
       int? Calories { get; }
   }
   ```
   凡实现 `IItemCalories` 的组件，均表示自身可以向外部系统提供卡路里数值。

2. **为物品实例装配组件（`ItemBuilder`）**：
   ```csharp
   builder.Add<IItemCalories>(new RationCalories(500));
   ```
   完成装配后，该 `IGameItem` 实例即获得 `IItemCalories` 能力。

3. **系统查询接口（`TryGet<T>` / `Get<T>`）**：
   ```csharp
   if (item.TryGet<IItemCalories>(out var food) && food.Calories is int kcal)
   {
       totalKcal += kcal;
   }
   ```
   进食与喂食系统无需引用 `RationCalories` 具体类，只需检查实例是否挂载了 `IItemCalories` 即可正确处理任意模组定义的食物。

---

## 二、定义模板、实例与组件的三层结构

框架严格区分以下三个层次，切勿将实例状态写入模板定义或静态字段：

| 层次 | 代表类型 | 生命周期与数量 | 示例 |
| :--- | :--- | :--- | :--- |
| **定义模板** | `ItemDefinition`、`PerkDefinition`、`CustomerDefinition` | 共享只读规则。每种配置在注册表中仅存在一份。 | `"ps::item/bottle"` 水瓶的模板定义 |
| **具体实例** | `IGameItem`、`Player`、`ShopSession`、`ShopVisit` | 运行期间创建与持有的独立对象。 | 货架上的第 1 瓶水与第 2 瓶水 |
| **能力组件** | `ItemComponent` 或 `IComponent` 实现类 | 挂载在具体实例上，持有只属于该实例的状态数据（如当前水量、剩余耐久）。 | 第 1 瓶水挂载的 `LiquidContainer`（`500mL`）与第 2 瓶的对应组件（`0mL`） |

模板为所有同 ID 实例共享。若将玩家当前水量、耐久等运行时状态存入 `ItemDefinition` 或静态单例，多件同类物品之间会互相覆盖状态；所有按实例区分的数据必须存放在实例所挂载的组件中。

除 `IGameItem` 外，框架中的核心运行时宿主同样采用组件宿主模型：
- **玩家 `Player`**：继承自 `StatefulComponentHost`，挂载属性、特质、随身背包等组件；
- **店铺 `ShopSession`**：继承自 `StatefulComponentHost`，挂载夜间电费账单、扣押规则、地下交易所等组件；
- **访客 `ShopVisit`**：继承自 `StatefulComponentHost`，挂载单次来访的对话、议价、需求与治安规则。

扩展玩家或店铺能力遵循与扩展物品一致的方式：在构建宿主时调用 `Set<TInterface>(implementation)` 装配组件，在使用方调用 `TryGet<TInterface>(out var component)` 获取并使用。

---

## 三、程序集与分层结构

基础代码、游戏内容与原版接入按职责归属于下列目录。

| 目录 | 命名空间示例 | 职责 |
| :--- | :--- | :--- |
| `src/core/` | `ProbablyOverhaul.Content`、`ProbablyOverhaul.Components`、`ProbablyOverhaul.Resources` | 注册批次的开启、执行、发布和停用，通用组件宿主与资源标识 |
| `src/base/` | `ProbablyOverhaul.Items`、`ProbablyOverhaul.Components` | 物品定义和实例、槽位、库存、物品快照及宿主组件状态 |
| `src/feature/` | `ProbablyOverhaul.I18n`、`ProbablyOverhaul.Audio`、`ProbablyOverhaul.Settings`、`ProbablyOverhaul.Presentation`、`ProbablyOverhaul.Unity.Visuals` | 本地化、配置、资产加载与音频、声明式 UI 与分层渲染管线 |
| `src/gameplay/` | `ProbablyOverhaul.Shop`、`ProbablyOverhaul.Chemistry`、`ProbablyOverhaul.Machines`、`ProbablyOverhaul.Manufacturing` | 店铺经营、交易、机器、化学、净水、酿酒、农牧、工业制造与剧情事件 |
| `src/adapters/vanilla/` | `ProbablyOverhaul.Adapters.Vanilla` | 读取游戏原生资源目录，连接 PO 与游戏加载器和场景 |
