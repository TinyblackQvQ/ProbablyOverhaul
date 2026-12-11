# 玩家与店铺：属性、Perk、开局与难度

玩家（`Player`）与开局、特性（`PerkDefinition`）、难度（`DifficultyDefinition`）和剧本（`StartingScenarioDefinition`）均围绕公开属性系统 `PlayerProperties` 与宿主生命周期运作。

---

## 一、基本用法

### 1. 注册并使用玩家属性（`PlayerPropertyKey<T>`）

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

public static class WorkshopPlayerProperties
{
    public static readonly PlayerPropertyKey<decimal> BonusSaleMultiplier =
        new(new ResourceId("myfirstmod", "player_property", "bonus_sale"));
}

// 1. 在 BuiltInFlows.PlayerProperties 注册属性键与合并规则
plan.OnRegister(BuiltInFlows.PlayerProperties, writer =>
{
    writer.Define(
        key: WorkshopPlayerProperties.BonusSaleMultiplier,
        defaultValue: 1.0m,
        combine: (acc, next) => acc * next);
});

// 2. 运行时读取当前玩家生效值
decimal rate = player.Get<PlayerProperties>().GetOrDefault(WorkshopPlayerProperties.BonusSaleMultiplier);
```

### 2. 注册 Perk（`PerkDefinition`）

```csharp
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

public sealed class FairBrokerPerk : PerkDefinition
{
    public FairBrokerPerk(ResourceId id)
        : base(
            id,
            bindEffects: b => b.Modify(WorkshopPlayerProperties.BonusSaleMultiplier, 1.15m),
            initializeNew: player => player.Get<IPlayerWallet>().Add(100),
            starting: new StartingPerkOption(cost: 2, title: myTitle, description: myDesc)
            {
                Disposition = PerkDisposition.Positive
            })
    { }
}

// 在 BuiltInFlows.Perks 注册：
plan.OnRegister(BuiltInFlows.Perks, perks =>
{
    perks.Register(new FairBrokerPerk(new ResourceId("myfirstmod", "perk", "fair_broker")));
});
```

- **开局奖励 vs 持续修正**：`initializeNew` 与 `afterStartingItems` 只在创建新存档时执行一次（读档不重放）；通过 `bindEffects`（`b.Modify` / `b.Own`）或重写 `OnAttach(Player)` / `OnDetach(Player)` 挂载的效果会在读档、获得/失去特性时自动装配与撤回。

---

## 二、玩家与属性 API 参考（`ProbablyOverhaul.Players`）

### `Player`（`src/hosts/player/Player.cs`）

通过 `player.Get<IPlayerWallet>()` 读取 `Balance` 或调用 `Add(amount)` 结算。通过 `player.Get<PlayerPerks>()` 查询 `Owned`、调用 `TryAdd(id)` 或 `TryRemove(id)`。

拾荒模块注册 `ScavengingInjuries.Condition`，用 `player.Get<PlayerProperties>().GetOrDefault(ScavengingInjuries.Condition)` 读取伤势。养殖模块注册 `HarvestLedger.Total` 及 `IAnimalHarvestLedger`，计数由对应玩家持有。


```csharp
public sealed class Player : StatefulComponentHost
{
    public ItemPossession HeldItems { get; }
    public ShopGrid Inventory { get; }
    public PlayerCarryInventory Carry { get; }
    public PlayerProperties Properties { get; }
    public PlayerReputation Reputation { get; }
    public ItemRuntimeContext Runtime { get; }
    public bool IsMounted { get; }
    public event Action<Player> DayAdvanced;

    public JObject SaveData();
}
```

### `PlayerPropertyKey<T>`、`PlayerPropertyWriter` & `PlayerProperties`

```csharp
public sealed class PlayerPropertyKey<T>
{
    public ResourceId Id { get; }
    public PlayerPropertyKey(string id);
    public PlayerPropertyKey(ResourceId id);
}

public sealed class PlayerPropertyWriter : ContentContext
{
    public void OnPlayerCreated(Action<Player> assemble);
    public void Define<T>(PlayerPropertyKey<T> key, T defaultValue, Func<T, T, T> combine = null, SettingCodec<T> codec = null);
}

public sealed class PlayerProperties : IHostStateComponent
{
    public bool TryGet<T>(PlayerPropertyKey<T> key, out T value);
    public T GetOrDefault<T>(PlayerPropertyKey<T> key);
    public T Get<T>(PlayerPropertyKey<T> key);
    public void Set<T>(PlayerPropertyKey<T> key, T baseValue);
    public void SetModifier<T>(PlayerPropertyKey<T> key, object source, T value);
    public void RemoveModifier<T>(PlayerPropertyKey<T> key, object source);
}
```

---

## 三、Perk、开局与难度 API 参考

### `PerkDefinition`（`ProbablyOverhaul.Perks`，`PerkDefinition.cs`）

```csharp
public enum PerkDisposition { Positive, Negative, Neutral }

public class PerkDefinition : FunctionDefinition
{
    public ResourceId Id { get; }
    public StartingPerkOption Starting { get; }

    public PerkDefinition(ResourceId id, Action<PerkBinding> bindEffects = null, Action<Player> initializeNew = null);
    public PerkDefinition(ResourceId id, Action<PerkBinding> bindEffects, Action<Player> initializeNew,
        StartingPerkOption starting, Action<GameRun> beforeStartingItems = null, Action<GameRun> afterStartingItems = null);

    public HandlerSlot<Action<Player>> Attach { get; }
    public HandlerSlot<Action<Player>> Detach { get; }
    public HandlerSlot<Action<Player>> InitializeNew { get; }
    public HandlerSlot<Action<PerkBinding>> BindEffects { get; }
    public HandlerSlot<Action<GameRun>> BeforeStartingItems { get; }
    public HandlerSlot<Action<GameRun>> AfterStartingItems { get; }
    protected virtual void OnAttach(Player owner);
    protected virtual void OnDetach(Player owner);
}

public sealed class StartingPerkOption
{
    public int Cost { get; }
    public ResourceId? Icon { get; set; }
    public PerkDisposition Disposition { get; set; }
    public int ExtraSlots { get; }
    public bool MindEditable { get; set; }
    public TextRef Title { get; }
    public TextRef Description { get; }
    public string DisplayDescription { get; }

    public StartingPerkOption(int cost, int extraSlots = 0, TextRef title = null, TextRef description = null, params ResourceId[] incompatible);
    public StartingPerkOption WithDescriptionArguments(params object[] values);
}

public sealed class PerkBinding : PlayerEffectBinding
{
    // Player { get; } / ItemRuntimeContext Runtime { get; }
    // void Modify<T>(PlayerPropertyKey<T> key, T value);
    // void Own(IDisposable effect);
}
```

### `StartingScenarioDefinition` & `DifficultyDefinition`（`ProbablyOverhaul.NewGame`，`NewGameDefinitions.cs`）

```csharp
public sealed class StartingScenarioDefinition : FunctionDefinition
{
    public ResourceId Id { get; }
    public TextRef Title { get; }
    public TextRef Description { get; }
    public bool IsAvailable { get; }
    public ResourceId? Icon { get; set; }
    public TextRef Tag { get; set; }
    public IReadOnlyList<TextRef> StartingDetails { get; set; }
    public bool ForceSkipIntro { get; }
    public bool ConfirmOnFirstRun { get; }
    public HandlerSlot<Action<Player>> AssemblePlayer { get; }
    public HandlerSlot<Action<GameRun>> InitializeNew { get; }

    public StartingScenarioDefinition(ResourceId id, TextRef title = null, TextRef description = null,
        bool isAvailable = true, bool forceSkipIntro = false, bool confirmOnFirstRun = false,
        Action<GameRun> initializeNew = null, Action<Player> assemblePlayer = null);
}

public sealed class DifficultyDefinition : FunctionDefinition
{
    public ResourceId Id { get; }
    public HandlerSlot<Action<RunEffectBinding>> BindEffects { get; }
    public HandlerSlot<Action<GameRun>> InitializeNew { get; }
    public int PropertyBasePrice { get; set; } = 12000;
    public decimal MortgageDownShare { get; set; } = .15m;
    public int MortgageWeeks { get; set; } = 12;
    public int MortgageInterest { get; set; } = 50;
    public int PropertyDailyStep { get; set; } = 50;
    public int PropertyIncreaseCap { get; set; } = 5000;
    public decimal UpgradePriceMultiplier { get; set; } = 1;
    public int PowerMultiplier { get; set; } = 1;
    public int InitialPowerBonus { get; set; }
    public int InitialJanitorialBonus { get; set; }
    public int InitialInsuranceBonus { get; set; }
    public int InsuranceMultiplier { get; set; } = 1;
    public int AppraisalFeeMultiplier { get; set; } = 1;
    public decimal AppraisalProgressGain { get; set; } = 1;
    public decimal AppraisalProgressLoss { get; set; } = 1;
    public bool ImpostorTell { get; set; } = true;
    public int FirstPurchaseDiscountPercent { get; set; } = 75;
    public int InventorMarkup { get; set; } = 15;
    public int RetiredSupplierMarkup { get; set; } = 15;
    public int MerchantPurchaseDiscount { get; set; } = 15;
    public int NetworkIntroFavor { get; set; } = 200;
    public decimal TradeFavorRate { get; set; } = .05m;
    public decimal ServiceFavorRefund { get; set; } = .5m;
    public int AugKillPresenceDrop { get; set; } = 25;
    public int AugEscapePresenceRise { get; set; } = 10;
    public int BusinessPermitFee { get; set; } = 1500;
    public int RetailMarkupPercent { get; }

    public DifficultyDefinition(ResourceId id, Action<RunEffectBinding> bindEffects = null,
        TextRef title = null, TextRef description = null, Action<GameRun> initializeNew = null, int retailMarkupPercent = 0);
}
```

## 开局选项和结局

开局界面从 `BuiltInFlows.Perks` 枚举带有 `StartingPerkOption` 的特性。模式开关在 `BuiltInFlows.RunModes` 注册，每项使用独立的 `run_mode` ID。两个开局界面都按注册顺序分页显示选项。`ForcedValue` 可根据开局配置锁定取值，`FirstRunConfirmation` 可为首次启用添加确认提示。确认开局后，通过 `run.Get<RunOpening>().IsEnabled(id)` 查询本局的选择。

在 `BuiltInFlows.RunEndings` 注册 `RunEndingDefinition`，提供结局原因与说明的本地化引用。玩法调用 `run.Get<RunOutcome>().FinishRun(id)` 即可触发结局。首次达成时执行 `Reached` 函数槽。读档时按 ID 恢复结局与结算页文本。
