# 难度系统

难度定义（`DifficultyDefinition`，位于 `ProbablyOverhaul.NewGame`）在 `BuiltInFlows.Difficulties` 阶段注册，集中托管房产按揭、水电保险、鉴定成本、交易折扣、派系好感与保安惩罚等全局参数。支持自定义难度的版本（`101-rev4`）另开放难度分区、难度设置项与难度预设流，并将玩家配置编码为难度代码。

## 核心扩展槽位

- `BindEffects`（`HandlerSlot<Action<RunEffectBinding>>`）：挂载贯穿整局的托管修饰与事件订阅，读档自动重建。
- `InitializeNew`（`HandlerSlot<Action<GameRun>>`）：仅在新建存档时执行一次。

## 主要经济与规则属性

| 分组 | 属性与默认值 |
| :--- | :--- |
| 房产与按揭 | `PropertyBasePrice = 12000`、`MortgageDownShare = 0.15m`、`MortgageWeeks = 12`、`MortgageInterest = 50`、`PropertyDailyStep = 50`、`PropertyIncreaseCap = 5000` |
| 运营账单 | `UpgradePriceMultiplier = 1`、`PowerMultiplier = 1`、`InitialPowerBonus = 0`、`InitialJanitorialBonus = 0`、`InitialInsuranceBonus = 0`、`InsuranceMultiplier = 1` |
| 鉴定与伪装 | `AppraisalFeeMultiplier = 1`、`AppraisalProgressGain = 1`、`AppraisalProgressLoss = 1`、`ImpostorTell = true` |
| 交易与折扣 | `FirstPurchaseDiscountPercent = 75`、`InventorMarkup = 15`、`RetiredSupplierMarkup = 15`、`MerchantPurchaseDiscount = 15`、`RetailMarkupPercent = 0` |
| 网络与许可 | `NetworkIntroFavor = 200`、`TradeFavorRate = 0.05m`、`ServiceFavorRefund = 0.5m`、`BusinessPermitFee = 1500` |
| 义体通缉威胁 | `AugKillPresenceDrop = 25`、`AugEscapePresenceRise = 10` |

## 注册示例

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Resources;

plan.OnRegister(BuiltInFlows.Difficulties, difficulties =>
{
    var id = new ResourceId("mymod", "difficulty", "tight_margins");
    var texts = difficulties.Texts.ForSource(Source);

    difficulties.Register(new DifficultyDefinition(
        id: id,
        title: texts.Bind(id, "title", "Tight Margins"),
        description: texts.Bind(id, "desc", "Higher utility bills and lower trade favor gain."))
    {
        PowerMultiplier = 2,
        InsuranceMultiplier = 2,
        TradeFavorRate = 0.03m
    });
});
```

## 相关页面

- [开局剧本](/guide/player-shop/scenarios)
- [查看开局与难度注册流](/reference/flows/run/newgame)
- [查看 DifficultyDefinition 定义](/reference/api/probablyoverhaul-newgame#difficultydefinition)
