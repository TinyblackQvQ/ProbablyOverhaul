# 顾客定义与来访

顾客体系拆为两层：注册期冻结的模板 **`CustomerDefinition`**（描述谁能来、隔几天再来与抵达/离开动作），以及每次进店实例化的宿主 **`ShopVisit`**（保存当次预算、购买记录、议价加成与可选组件）。

## 注册自定义顾客

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

plan.OnRegister(BuiltInFlows.Customers, customers =>
{
    var id = new ResourceId("mymod", "customer", "night_collector");

    var def = new CustomerDefinition(
        id: id,
        name: "Night Collector",
        arrive: shop => { },
        depart: shop => { },
        available: shop => shop.Day >= 3)
    {
        RevisitDays = 4
    };

    def.Extend((shop, visit) =>
    {
        // 为本次进店的 ShopVisit 挂载兴趣、交易能力或治安规则组件
    });

    customers.Register(def);
});
```

通过 `CustomerDefinition.Invited(...)` 创建的角色会将 `RequiresInvitation` 设为 `true`，仅在剧情或排程显式入队时出现。

## `CustomerDefinition` 与 `ShopVisit` 常用成员

| 类型 | 成员 | 说明 |
| :--- | :--- | :--- |
| `CustomerDefinition` | `Id`、`Name`、`LocalizedName` | 顾客标识与显示名 |
| `CustomerDefinition` | `RequiresInvitation` / `RequiresVisitBeforeClosing` | 是否仅受邀来访、是否必须在打烊前接待 |
| `CustomerDefinition` | `RevisitDays` / `RevisitInterval` | 两次普通来访间隔天数及可修正属性 |
| `CustomerDefinition` | `IsMinorVisitor` / `RandomWarrant` | 是否为次要访客、关联随机通缉令 ID |
| `CustomerDefinition` | `Trade` | 顾客交易配置 |
| `CustomerDefinition` | `Available`、`Arrive`、`Depart`、`Assemble` | 可扩展 `HandlerSlot` |
| `ShopVisit` | `Customer`、`Attraction`、`Data` | 对应模板 ID、吸引来源与 `JObject` 扩展字段 |
| `ShopVisit` | `Budget`、`RequireVariety`、`RefusesContraband`、`Purchases` | 本次预算、多样性要求、拒收违禁品标志与购买清单 |

## 常见来访扩展组件

- **香水效果**：作用于来访者的 `PerfumeInfluence` 组件。
- **议价分析**：使用 `visit.GetBargainBonus()` 读取，扣费成功后调用 `visit.TryApplyBargainAnalysis(bonus, consume)` 登记。
- **举报对话**：通过 `visit.TryGet<IArrestConversation>(out var script)` 读取应答脚本。
- **可选状态存档**：在顾客流调用 `RegisterVisitState` 登记工厂；读档时仅当快照包含该组件段才构造实例（等候队列与当前访客共用此机制）。

## 相关页面

- [剧情事件与日程](/guide/player-shop/story-events)
- [查看内置顾客目录](/reference/catalog/customers)
- [查看 ShopVisit 宿主契约](/reference/hosts/shop-visit)
- [查看剧情与访客注册流](/reference/flows/world/story)
