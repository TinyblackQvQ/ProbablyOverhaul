# 核心概念：内容注册、覆盖与生效流程

## 一、加载阶段顺序

模组在 `IMod.OnEnable` 期间向已安装的内容服务提交贡献者。Unity 调用启动入口后，Core 关闭本批登记，按模组依赖和流依赖执行注册。在注册回调中可以声明或修改本阶段允许的内容。回调结束后，该次取得的 writer 随即失效。

```mermaid
flowchart LR
    A["NotStarted"] --> B["Configuring (ConfigureRegistration)"]
    B --> C["Register (OnRegister)"]
    C --> D["PostRegister (OnPostRegister)"]
    D -->|下一条流| C
    D --> E["Setup (PostSetupContent)"]
    E --> F["PreparingAssets (异步解码与上传)"]
    F --> G["Published (只读发布)"]
    G --> H["Stopped (停用)"]
```

| 阶段 | 谁执行 | 主要工作 |
| --- | --- | --- |
| `Configuring` | `ContentMod.ConfigureRegistration(RegistrationPlan)` | 声明流程、`OnRegister` / `OnPostRegister` 回调，或通过 `ContentEntries.AddTo(plan)` 提交 `[ContentEntry]` |
| `Register` | 各流程的 `OnRegister` 回调 | 注册本 Mod 新增的定义和资源 |
| `PostRegister` | 各流程的 `OnPostRegister` 回调 | 读取和修改同流程已注册的定义（追加组件、替换规则/界面、移除条目） |
| `Setup` | `ContentMod.PostSetupContent(ContentContext)` | 全部流程注册完毕后的跨流程收尾逻辑 |
| `PreparingAssets` | `AssetCatalog` / `AudioSystem` | 后台读取图片与音效，主线程上传资产 |
| `Published` | 注册表对外公开 | 可读取完整注册表并创建运行时实例 |

Core 在资源就绪后才调用游戏目录的发布入口。启动设置生效并绑定语言后，内容服务的 `IsReady` 变为真，音频和菜单可开始使用已发布内容。加载失败进入 `Failed`；停用时先关闭已经启动的消费者，再释放目录资源。Unity 每帧检查就绪的行为只发生在启动等待期间。

单独使用基层库存可以直接创建 `ItemRegistry`、`ItemFactory` 和 `SlotStorage`。这些实例的构造与使用独立于上述生命周期。向游戏提供新物品定义时，才通过游戏的物品注册流交付内容。

---

## 二、内置流程执行顺序（`BuiltInFlows`）

`ProbablyOverhaul.Content.BuiltInFlows` 按固定先后顺序执行，后续流程可以在回调中读取前面流程已发布的 `FlowResults`：

```mermaid
flowchart TD
    S1["1-4 基础配置与资产: Settings → TextEffects → Assets → Audio"]
    S2["5-8 分类、化学与制造定义: Categories → Chemicals → ModuleAffixes → FinishingRecipe"]
    S3["9 物品与基因: PlantGenes / AnimalGenes → Items → ShopLoot"]
    S4["10-15 配方与开局: ChemicalRecipes → WineRecipes → PlayerProperties → Perks → StartingScenarios → RunModes → RunEndings → Difficulties"]
    S5["16-17 世界与经营目录: Factions / Customers / MarketEvents / NightServices / OutsideDestinations 等"]
    S6["18-19 剧情与场景: StoryEvents → Scenes"]
    S1 --> S2 --> S3 --> S4 --> S5 --> S6
```

1. `Settings`（`SettingsWriter` → `SettingsRegistry`）
2. `TextEffects`（`DefinitionWriter<TextEffectDefinition>` → `IReadOnlyDictionary<ResourceId, TextEffectDefinition>`）
3. `Assets`（`AssetWriter` → `AssetCatalog`）
4. `Audio`（`AudioWriter` → `AudioCatalog`）
5. `Categories`（`CategoryWriter` → `CategoryRegistry`）
6. `Chemicals`（`ChemicalWriter` → `ChemicalCatalog`）
7. `ModuleAffixes.Definitions`（`DefinitionWriter<ModuleAffixDefinition>`）
8. `FinishingRecipe.Definitions`（`DefinitionWriter<FinishingRecipe>`）
9. `Items`（`ItemWriter` → `IItemRegistry`，`AgricultureFlows.PlantGenes` 与 `AgricultureFlows.AnimalGenes` 在之前就绪，`ShopLoot.Tables` 排在 `Items` 之后、`OutsideDestinations` 之前）
10. `ChemicalRecipes`（`ChemicalRecipeWriter` → `ChemicalScheduler`）
11. `WineRecipes`（`WineRecipeWriter` → `WineRecipeCatalog`）
12. `PlayerProperties`（`PlayerPropertyWriter` → `PlayerPropertyRegistry`）
13. `Perks`（`DefinitionWriter<PerkDefinition>` → `PerkRegistry`）
14. `StartingScenarios`（`DefinitionWriter<StartingScenarioDefinition>` → `NewGameCatalog`）
15. `RunModes`、`RunEndings`、`Difficulties`（`DefinitionWriter<DifficultyDefinition>` → `NewGameCatalog`）
16. `Factions` → `PhoneContacts` → `WantedNotices` → `InspectionGraphics` → `AppraisalTypes`
17. `Customers` → `ShopOrders` → `OutingEvents` → `CommissaryProducts` → `VendingGoods` → `FountainSales` → `MarketEvents` → `UndergroundExchangeOffer.Definitions` → `NightServices` → `NetworkUpgrades` → `PhoneServices` → `OutsideDestinations`
18. `StoryEvents`（`DefinitionWriter<StoryEventDefinition>` → `StoryCatalog`）
19. `Scenes`（`DefinitionWriter<SceneDefinition>` → `SceneRegistry`）

---

## 三、注册与扩展 API 参考（`ProbablyOverhaul.Content`）

### `ContentMod` & `RegistrationPlan`

```csharp
public abstract class ContentMod
{
    public string Source { get; }
    public IReadOnlyList<string> Dependencies { get; }
    protected ContentMod(string source, params string[] dependencies);
    public virtual void ConfigureRegistration(RegistrationPlan plan);
    public virtual void PostSetupContent(ContentContext context);
}

public sealed class RegistrationPlan
{
    public string Source { get; }
    public FlowOrdering Define<TWriter, TResult>(
        ContentFlow<TWriter, TResult> key,
        Func<IContentFlowHandler<TWriter, TResult>> create);

    public void OnRegister<TWriter, TResult>(ContentFlow<TWriter, TResult> key, Action<TWriter, FlowResults> action);
    public void OnRegister<TWriter, TResult>(ContentFlow<TWriter, TResult> key, Action<TWriter> action);
    public void OnPostRegister<TWriter, TResult>(ContentFlow<TWriter, TResult> key, Action<TWriter, FlowResults> action);
    public void OnPostRegister<TWriter, TResult>(ContentFlow<TWriter, TResult> key, Action<TWriter> action);
}

public sealed class FlowOrdering
{
    public FlowOrdering Before(ContentFlow later);
    public FlowOrdering After(ContentFlow earlier);
}
```

对于按 RID 覆盖定义的目录，提供者可以直接调用 `plan.DefineDefinitions(flow)`。流的 writer 为 `DefinitionWriter<T>`，结果类型可选 `IReadOnlyDictionary<ResourceId, T>` 或 `IReadOnlyList<T>`。每次加载创建独立目录；订阅者用 `writer.Register(definition)` 添加或覆盖条目，在依赖流中用 `results.Get(flow)` 取得最终结果。

```csharp
// Recipes 是本模组声明的流键，配方在物品装配前就绪。
plan.DefineDefinitions(Recipes).Before(BuiltInFlows.Items);
```

### `ContentContext`、`ItemWriter` & `ContentEdits`

```csharp
public class ContentContext
{
    public string Source { get; }
    public IItemRegistry Items { get; }
    public AssetCatalog Assets { get; }
    public CategoryRegistry Categories { get; }
    public SceneRegistry Scenes { get; }
    public IEventBus Events { get; }
    public SettingsRegistry Settings { get; }
    public I18n.I18n Texts { get; }
    public ChemicalCatalog Chemicals { get; }
    public ChemicalScheduler Chemistry { get; }
    public NewGameCatalog NewGame { get; }
    public PerkRegistry Perks { get; }
    public ShopCatalog Shop { get; }
    public WineRecipeCatalog WineRecipes { get; }
    public FlowResults Results { get; }

    public void OnShopCreated(Action<ShopSession> assemble);
}

public sealed class ItemWriter : ContentContext
{
    public void ReplaceInfoBuilder<T>(ComponentInfoBuilder<T> build) where T : class, IItemComponent;
    public void Register(ItemDefinition definition);
    public bool RemoveItem(ResourceId id);
}

public static class ContentEdits
{
    public static void ReplaceHandler<T>(this ContentContext context, ItemDefinition definition, HandlerSlot<T> slot, T handler) where T : Delegate;
    public static void ReplaceHandler<T>(this ContentContext context, SceneDefinition definition, HandlerSlot<T> slot, T handler) where T : Delegate;
    public static void ForItems(this ContentContext context, Action<ItemDefinition> edit, params ResourceId[] targets);
    public static void ForCategories(this ContentContext context, Action<ItemDefinition> edit, params ResourceId[] targets);
    public static void ForAllItems(this ContentContext context, Action<ItemDefinition> edit);
    public static void ReplaceHandler<T>(this ContentContext context, Setting<T> setting, Action<T> handler);
}
```

同一批次内，依赖方可以在 `OnRegister` 或 `OnPostRegister` 中用 `DefinitionWriter<T>.Get(id)` 或 `TryGet(id, out definition)` 取得该流程当前有效的定义。整项替换后，同一 RID 指向新对象。已关闭的 writer 会拒绝查询。后续流程可用 `Results.Get(flow)` 读取已发布目录。

需要改一个函数时，`writer.ReplaceMain(definition.Handler, callback)` 替换主函数，`writer.Edit(definition.Handler).RegBefore(...)` 和 `RegAfter(...)` 在同一函数上登记有序钩子。已被替换或移除的定义不能再编辑。

当物品装配取决于其他注册流的函数槽时，可在 `ItemWriter.BindPublishedDefinitions` 登记一次匹配操作。该操作在所有函数的前置、主函数及后置回调绑定后，逐一接收最终的物品定义；可对匹配的定义调用 `Extend`。例如冷藏规则在这个阶段选择商品，后续每个商品实例直接执行已选中的装配操作。

### 特性自动收集（`ContentEntryAttribute` & `IContentEntryAdapter<T>`）

```csharp
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = false)]
public sealed class ContentEntryAttribute : Attribute
{
    public Type Adapter { get; }
    public string LocalId { get; }
    public ContentEntryAttribute(Type adapter, string localId);
}

public readonly struct ContentDeclaration<T>
{
    public string LocalId { get; }
    public ContentDeclaration(string localId, Func<ResourceId, T> factory);
    public T Create(ResourceId id);
}

public interface IContentEntryAdapter<T>
{
    void Bind(RegistrationPlan plan, IReadOnlyList<ContentDeclaration<T>> entries);
}
```

内置适配器包括物品的 `ItemEntries`、植物基因的 `PlantGeneEntries` 与动物基因的 `AnimalGeneEntries`。自定义流程也可以公开自己的 `IContentEntryAdapter<T>`。


### 在指定定义上扩展回调

顾客、电话服务和外出目的地提供类型化的函数槽。下面的回调只会在指定目的地完成入场时执行。

```csharp
plan.OnPostRegister(BuiltInFlows.OutsideDestinations, writer =>
{
    if (!writer.Shop.TryGetOutsideDestination(harborId, out var harbor)) return;
    writer.Edit(harbor.Enter).RegAfter(
        (ref FunctionCall<ShopSession, ValueTuple> call) => RecordVisit(call.Arguments));
});
```

在每次内容加载中创建定义实例。相同 RID 的新定义会取代旧实例，注册器拒绝对旧实例、另一批次的实例和已经封闭的 writer 进行编辑。函数槽在发布时按顺序冻结，运行时调用已绑定的委托。电话的有效收费从 `Price.Value` 读取，访客的回访间隔从 `RevisitInterval.Value` 读取。两者均支持修改基础值和按来源挂载修饰器。

回调参数是值类型时，要修改其中一个成员，可以复制 `call.Arguments`、修改副本，再整体写回 `call.Arguments`。
