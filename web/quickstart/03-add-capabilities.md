# 3. 给物品添加能力与扩展原版

在 ProbablyOverhaul 中，**物品的种类不是靠继承一大堆子类决定的，而是靠挂上去的组件决定的**。你想让一件物品能吃、能装东西、还是能右键使用，就给它挂对应的组件。

下面演示 4 个最常用的能力：做成食物、做成容器、做成右键可用工具，以及怎么去改原版自带的物品。

---

## 一、食物能力（实现 `IItemCalories`）

实现 `IItemCalories` 组件后，喂食机、剧情投喂以及鼠标悬浮提示会自动识别该物品提供的卡路里数值。`builder.Add<T>(component)` 中的泛型参数 `<T>` 即对外暴露的查询接口类型；运行期间系统通过 `item.TryGet<IItemCalories>(out var cal)` 获取对应的组件实例。

```csharp
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Nutrition;

namespace MyFirstMod;

public sealed class RationCalories : ItemComponent, IItemCalories
{
    public int? Calories { get; }

    public RationCalories(int calories) => Calories = calories;
}
```

随后在 `ConfigureRegistration` 中注册该物品，装配 `IItemCalories` 并添加食物分类：

```csharp
var rationId = new ResourceId("myfirstmod", "item", "ration_bar");
var def = new ItemDefinition(rationId, ShapeGrid.SingleCell, builder =>
{
    builder.Add<IItemCalories>(new RationCalories(650));
    builder.Add<ShopSpriteReference>(new ShopSpriteReference(rationSpriteId));
})
{
    DefaultUnitValue = 25
};
def.AddCategory(items.Categories.Get(new ResourceId("ps", "category", "food")));
items.Register(def);
```

---

## 二、可打开的容器（装配 `ItemGridContainer`）

内置组件 `ItemGridContainer` 实现了网格存储、拖拽放置、双击开窗、防循环嵌套以及序列化存取：

```csharp
using ProbablyOverhaul.Shop;

var pouchId = new ResourceId("myfirstmod", "item", "tool_pouch");
var pouch = new ItemDefinition(pouchId, ShapeGrid.Rectangle(2, 2), builder =>
{
    // 创建内部为 4x3 格的容器；第 4 个参数传入物品过滤委托，null 表示不限制放入类型
    builder.Add<ItemGridContainer>(new ItemGridContainer(builder.Factory, 4, 3, null));
    builder.Add<ShopSpriteReference>(new ShopSpriteReference(pouchSpriteId));
})
{
    DefaultUnitValue = 80
};
items.Register(pouch);
```

由于 `ItemGridContainer` 实现了 `IItemGridStorage`，店铺界面会自动开放双击打开容器窗口的功能，并在存档时一并保存其内部子物品。

---

## 三、右键可用工具或消耗品（实现 `IPlayerItemUse`）

实现 `IPlayerItemUse` 后，物品右键上下文菜单会自动增加相应的使用动作：

```csharp
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Scavenging;

namespace MyFirstMod;

public sealed class InstantBandage : ItemComponent, IPlayerItemUse
{
    public DialogueText ActionName => "立即包扎";

    public bool CanUse(Player player)
    {
        // 仅当物品位于玩家持有物中且玩家存在伤势时可执行
        return player.HeldItems.Contains(Owner) && player.TryGet<IScavengingInjuries>(out var injuries) && injuries.CanTreat;
    }

    public bool TryUse(Player player)
    {
        if (!CanUse(player)) return false;

        if (!player.Get<IScavengingInjuries>().TryTreat(1)) return false;
        Owner.Destroy();
        return true;
    }
}
```

---

## 四、扩展已有物品（使用 `OnPostRegister`）

修改原版或其他模组已注册的物品时，应当将扩展逻辑置于 **`OnPostRegister`** 阶段而非 `OnRegister` 阶段。在 `OnRegister` 阶段中，各模组提交定义的先后顺序尚未确定；进入 `OnPostRegister` 时，当前流程内的基础注册已全部完成，此时调用 `TryGet` 即可稳定查找到目标定义（若目标来自其他第三方模组，需同时在 `ContentMod` 构造函数中声明模组依赖）。

以下示例在每次生成原版撬棍实例时为其附加自定义组件：

```csharp
plan.OnPostRegister(BuiltInFlows.Items, writer =>
{
    var targetId = new ResourceId("ps", "item", "crowbar");
    if (writer.Items.TryGet(targetId, out var crowbar))
    {
        crowbar.Extend(builder => builder.Add<MyCustomTag>(new MyCustomTag()));
    }
});
```

如需批量修改某分类下的全部物品，可使用 `ForCategories` 辅助方法：

```csharp
plan.OnPostRegister(BuiltInFlows.Items, writer =>
{
    var foodCat = new ResourceId("ps", "category", "food");
    writer.ForCategories(def =>
    {
        def.Extend(builder => builder.Add<MyFoodTracker>(new MyFoodTracker()));
    }, foodCat);
});
```

下一步：[4. 用纯 C# 写提示与窗口](/quickstart/04-ui-and-events)
