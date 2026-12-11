# 开局剧本

开局剧本（`StartingScenarioDefinition`，位于 `ProbablyOverhaul.NewGame`）在 `BuiltInFlows.StartingScenarios` 阶段注册，负责声明新局可选背景、装配初始玩家组件并发放开局物资。

## 可配置项与扩展槽位

| 成员 | 类型 | 默认值 | 说明 |
| :--- | :--- | :--- | :--- |
| `Id` | `ResourceId` | 必填 | 剧本标识 |
| `Title` / `Description` | `TextRef` | `null` | 选单标题与简介 |
| `IsAvailable` | `bool` | `true` | 是否允许玩家在开局界面选中 |
| `Icon` | `ResourceId?` | `null` | 选单图标资源 ID |
| `Tag` | `TextRef` | `null` | 标题旁的短标签 |
| `StartingDetails` | `IReadOnlyList<TextRef>` | `null` | 选单列出的初始条件要点 |
| `ForceSkipIntro` | `bool` | `false` | 跳过开场引导流程 |
| `ConfirmOnFirstRun` | `bool` | `false` | 首次游玩时弹出确认提示 |
| `AssemblePlayer` | `HandlerSlot<Action<Player>>` | — | 创建或读档装配该剧本玩家时执行 |
| `InitializeNew` | `HandlerSlot<Action<GameRun>>` | — | 新局开档发放起始物资与资金时执行 |

## 注册示例

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;

plan.OnRegister(BuiltInFlows.StartingScenarios, scenarios =>
{
    var id = new ResourceId("mymod", "scenario", "night_shift");
    var texts = scenarios.Texts.ForSource(Source);

    scenarios.Register(new StartingScenarioDefinition(
        id: id,
        title: texts.Bind(id, "title", "Night Shift"),
        description: texts.Bind(id, "desc", "Start with extra cash and skip the intro."),
        forceSkipIntro: true,
        initializeNew: run => run.Player.AddCredits(500)));
});
```

## 替换世界日历

在同一 `BuiltInFlows.StartingScenarios` 阶段可通过 `SetWorldCalendar` 注册自定义 `IRunWorldCalendar` 工厂，使每局游戏使用独立的行情、市场事件与外出事件日历（详见 [市场日历与事件](/guide/player-shop/market-calendar)）。

## 相关页面

- [难度系统](/guide/player-shop/difficulty)
- [玩家属性](/guide/player-shop/player-properties)
- [特性](/guide/player-shop/perks)
- [查看开局与难度注册流](/reference/flows/run/newgame)
