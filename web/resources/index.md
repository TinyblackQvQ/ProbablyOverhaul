# 资源 ID 规范

## 一、基本用法（统一使用 `ResourceId` 命名）

在 ProbablyOverhaul 中，所有物品、分类、贴图、音效、设置项、顾客、配方都有一个全局唯一的名字，类型叫 `ResourceId`（位于 `ProbablyOverhaul.Resources` 命名空间）。

一个完整的 ID 长这样：

```text
来源::类型/本地名称
```

例如：
- `myfirstmod::item/wrench`：来源是 `myfirstmod`，类型是 `item`（物品），名称是 `wrench`
- `probablystolen::category/tool`：来源是原版（`probablystolen`），类型是 `category`（分类），名称是 `tool`
- `myfirstmod::sprite/wrench_icon`：贴图资源

代码里有三种常见写法：

```csharp
using ProbablyOverhaul.Resources;

// 1. 最常用：直接传三个参数
var id1 = new ResourceId("myfirstmod", "item", "wrench");

// 2. 用简写来源访问原版内容（"ps" 会自动转成 "probablystolen"）
var id2 = new ResourceId("ps", "category", "food");

// 3. 从完整字符串解析
var id3 = ResourceId.Parse("myfirstmod::item/wrench");
```

如果需要在字符串键里区分同一个对象的不同字段（比如多语言文本里的标题和描述），后面还可以跟冒号：`myfirstmod::item/wrench:name`。

---

## 二、常用内置 `Kind`（类型段）一览

框架各流程要求传入的 `ResourceId.Kind` 必须匹配各自约定的类型字符串（如果传错会直接抛 `ArgumentException`）：

| 类型段 (`Kind`) | 对应内容 | 注册位置 |
| --- | --- | --- |
| `item` | 物品定义 | `BuiltInFlows.Items` |
| `category` | 物品分类 | `BuiltInFlows.Categories` |
| `sprite` / `texture` | 2D 精灵与原始纹理 | `BuiltInFlows.Assets` |
| `sound` / `audio_channel` | 音效文件与播放通道 | `BuiltInFlows.Audio` |
| `setting` / `setting_group` | 设置项与分组 | `BuiltInFlows.Settings` |
| `text_effect` | 文本播放特效 | `BuiltInFlows.TextEffects` |
| `perk` | 开局/玩家特性 | `BuiltInFlows.Perks` |
| `player_property` | 玩家数值属性键 | `BuiltInFlows.PlayerProperties` |
| `scenario` / `difficulty` | 开局剧本与难度 | `StartingScenarios` / `Difficulties` |
| `run_mode` / `ending` | 开局模式选项与结局 | `RunModes` / `RunEndings` |
| `customer` / `story` / `scene` | 顾客、剧情与场景 | `Customers` / `StoryEvents` / `Scenes` |
| `market_event` / `store_service` / `outside_destination` | 市场事件、夜间服务与外出地点 | `MarketEvents` / `NightServices` / `OutsideDestinations` |

---

## 三、类型与内部规则说明

### `ResourceId`（`src/core/resources/ResourceId.cs`）

```csharp
public readonly struct ResourceId : IEquatable<ResourceId>
{
    public const string VanillaSource = "probablystolen";

    public string Source { get; }
    public string Kind { get; }
    public string Id { get; }
    public string LocalId { get; } // 等同于 Id
    public string FullId { get; }  // "{Source}::{Kind}/{Id}"

    public ResourceId(string source, string kind, string id);
    public static string NormalizeSource(string source);
    public static ResourceId Parse(string fullId);
}
```

- **值类型比较**：`ResourceId` 实现了 `IEquatable<ResourceId>`，适合直接作为 `Dictionary<ResourceId, ...>` 的键，相等比较与 `GetHashCode` 计算均已在构造阶段完成规范化处理。
- **来源简写规整**：`NormalizeSource("ps")` 返回 `ResourceId.VanillaSource`（`"probablystolen"`），所有内置和原版内容都以 `"probablystolen"` 存储。
- **内容定义接口**：所有受框架定义注册表管理的对象都实现 `IContentDefinition`，它只要求暴露一个只读属性：
  ```csharp
  public interface IContentDefinition
  {
      ResourceId Id { get; }
  }
  ```
