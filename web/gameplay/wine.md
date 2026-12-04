# 玩法：酿酒

酿酒系统以 `BuiltInFlows.WineRecipes` 为中心，结合 `IWineIngredient`（原料）、`IWineYeast`（酵母）、`WineBottleDefinition`（发酵瓶）和 `WineRackDefinition`（酒架陈酿），由配方结算函数决定投入物的消耗去向以及产出的酒精度、发酵时长和售价规则。

---

## 一、基本用法

### 1. 注册一条新的酿酒配方

在 `BuiltInFlows.WineRecipes` 回调中调用 `RegisterWineRecipe`：

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

plan.OnRegister(BuiltInFlows.WineRecipes, recipes =>
{
    var sugar = new ResourceId("ps", "item", "sugar");
    var yeast = new ResourceId("ps", "item", "wine_yeast");
    var myFruit = new ResourceId("myfirstmod", "item", "plum");
    var myWine = new ResourceId("myfirstmod", "item", "plum_wine");

    recipes.RegisterWineRecipe(
        id: "plum_wine",
        order: 50,
        matches: new[] { myFruit, sugar, yeast },
        resolve: input =>
        {
            if (input.Volume < 500_000)
                return (WineStartResult.InsufficientLiquid, null);

            var fermentation = new WineFermentation(
                duration: 3,
                power: 1,
                initialScore: 40,
                finishedScore: 80,
                qualityTier: 2,
                alcoholStrength: 12,
                baseValue: 180,
                ageValuePerDay: 15,
                emptyValueAfterDiscard: 10);

            var batch = new WineBatch(
                wineId: myWine,
                fermentation: fermentation,
                ingredientUse: item => item.TryGet<IWineYeast>(out var y) && y.Reusable
                    ? WineIngredientUse.Return
                    : WineIngredientUse.Consume);

            return (WineStartResult.Started, batch);
        });
});
```

### 2. 给物品挂载酵母或酿酒原料能力

```csharp
// 可重复使用的特种酵母
builder.Add<IWineYeast>(new WineYeast(power: 2, counterfeit: false, reusable: true));

// 带成色状况的酿酒水果/谷物原料
builder.Add<IWineIngredient>(new WineIngredient(condition: 100));
```

---

## 二、核心 API 参考

### 1. 配方写入与目录（`WineRecipeWriter.cs`、`WineRecipe.cs`）

```csharp
// ProbablyOverhaul.Content
public sealed class WineRecipeWriter : ContentContext
{
    public void Register(WineRecipe recipe);
    public bool RemoveWineRecipe(ResourceId id);
    public WineRecipe RegisterWineRecipe(string id, int order, IEnumerable<ResourceId> matches,
        Func<WineRecipeInput, (WineStartResult Result, WineBatch Batch)> resolve);
}

// ProbablyOverhaul.Machines
public enum WineIngredientUse { Keep, Consume, Return }

public sealed class WineRecipeInput
{
    public IReadOnlyList<IGameItem> Ingredients { get; }
    public long Volume { get; }
    public double Temperature { get; }
    public ChemicalCatalog Chemicals { get; }
    public int GetAmount(Chemical chemical);
}

public sealed class WineFermentation
{
    public int Duration { get; }
    public int Power { get; }
    public int InitialScore { get; }
    public int FinishedScore { get; }
    public int QualityTier { get; }
    public int AlcoholStrength { get; }
    public int BaseValue { get; }
    public int? AgeValuePerDay { get; }
    public int? EmptyValueAfterDiscard { get; }
    public bool IsCounterfeit { get; }

    public WineFermentation(int duration, int power, int initialScore, int finishedScore, int qualityTier,
        int alcoholStrength, int baseValue, int? ageValuePerDay = null, int? emptyValueAfterDiscard = null,
        bool isCounterfeit = false);
}

public sealed class WineBatch
{
    public ResourceId WineId { get; }
    public WineFermentation Fermentation { get; }
    public IItemLiquid Product { get; }
    public WineBatch(ResourceId wineId, WineFermentation fermentation,
        Func<IGameItem, WineIngredientUse> ingredientUse, IItemLiquid product = null,
        Action<IWineBottle> onCommit = null);
}
```

### 2. 原料、酵母、酒瓶与酒架（`WineIngredients.cs`、`WineBottle.cs`、`WineRack.cs`）

```csharp
public interface IWineIngredient : IItemComponent
{
    int Condition { get; }
}

public interface IWineYeast : IItemComponent
{
    int Power { get; }
    bool Counterfeit { get; }
    bool Reusable { get; }
}

public enum WineStage { Preparing, Fermenting, Finished }
public enum WineStartResult { Started, AlreadyStarted, MissingIngredients, InsufficientLiquid, UnplacedIngredients, ContainerDeclined, RecipeDeclined }

public interface IWineBottle : IItemComponent
{
    WineStage Stage { get; }
    int FermentationRemaining { get; }
    int FermentationPower { get; }
    int Score { get; }
    int QualityTier { get; }
    ResourceId? RecipeId { get; }
    ResourceId? ResultWineId { get; }
    bool IsCounterfeit { get; }
    int AgeDays { get; }
    long UnitValue { get; }
    int AlcoholStrength { get; }
    int UnplacedCount { get; }
    SlotGrid IngredientGrid { get; }
    IGameItem GetIngredient(int x, int y);
    bool TryPutIngredient(IGameItem ingredient, int x, int y, int rotation = 0);
    bool TryTakeIngredient(int x, int y, out IGameItem ingredient);
    bool TryTakeUnplacedIngredient(int index, out IGameItem ingredient);
    WineStartResult TryStartFermentation(List<IGameItem> returnedIngredients);
    void AdvanceNight();
    void AdvanceAge(int days);
    bool TryEmptyUndrinkableWine();
}
```

- `WineBottleDefinition` 还暴露 `HandlerSlot<Func<IGameItem, bool>> IngredientInputHandler` 与 `DefaultProduct`、`UpdateStageCategories`，方便第三方修改接纳原料条件或完成品液体生成规则。
- `WineRackDefinition`（酒架）公开 `AcceptsBottle`、`AgeBottle` 与 `AcceptsManual` 槽位，用于扩展酒架收纳物或陈年加成算法。
- 酒瓶实现 `IDrinkableAlcohol`（`ProbablyOverhaul.Nutrition`），饮用时提供 `bool TryDrink(out int strength)`。
