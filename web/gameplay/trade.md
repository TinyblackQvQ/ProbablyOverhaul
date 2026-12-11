# 交易、议价与鉴定

交易围绕 `ShopVisit`（当前来访顾客）和 `ShopSession`（店铺柜台）展开，底层由通用的 `TradeSession` 完成双方出价、扣款、交割、事件发布与失败回滚。除此之外，本模块还包含顾客求购偏好、议价施压、鉴定委托与放大镜图层、装配委托及柜台安保举报。

## 快速上手：配置可购买且可议价的访客

在注册 `CustomerDefinition` 时通过 `CustomerTrade` 声明访客资金上限与收购报价规则，再附带 `CustomerInterests` 告知玩家对方想要哪些分类：

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

plan.OnRegister(BuiltInFlows.Customers, writer =>
{
    var food = writer.Categories.Get(new ResourceId("ps", "category", "food"));
    var collector = new CustomerDefinition(new ResourceId("mymod", "customer", "food_buyer"), "食品买家", _ => { })
    {
        Trade = new CustomerTrade(
            bid: (visit, item) => item.Categories.Contains(food) ? ProbablyOverhaul.Trading.TradeValue.Of(item) * 2 : null,
            startingBudget: shop => 800,
            requireVariety: true,
            bidAdjustmentPercent: (visit, item) => 10)
    };
    collector.Extend(visit => visit.Set<ICustomerInterests>(new CustomerInterests(new[] { food })));
    writer.Register(collector);
});
```

如果访客还要接收或鉴定带防伪证据的物品，可以附着 `IInspectionLayers` 与 `IAppraisalValue` 组件：

```csharp
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using UnityEngine;

public sealed class SerialEvidenceComponent : ItemComponent, IInspectionLayers, IAppraisalValue
{
    public int TrueValue { get; }
    public int Estimate { get; set; }

    public SerialEvidenceComponent(int trueValue) => TrueValue = trueValue;

    public void Compose(IInspectionLayerWriter layers)
    {
        layers.Add(10, new ResourceId("mymod", "inspection_layer", "serial_mark"), "SN-4092");
    }
}
```

---

## API 参考

### 以物易物访客

玩家可以在交易平板切换访客提供的实物选项。访客摆出当前选项后，`ICounterBarterGoods` 按实例记录每件货物。同一物品定义可以同时出现在报价、委托和其他组件的暂存物中。切换选项时，内置访客撤回当前报价并为新选项生成实物。切回原选项也会生成新的实例。保存并继续当前报价时则恢复原有实例及其状态。

- **编辑报价选项。** 在 `BuiltInFlows.BarterStock` 按稳定的 `barter_stock` 资源 ID 登记 `BarterStockOption`，指定顾客、顺序、出现概率和物品。可在同一流的 Post 修改已有选项的顺序或概率。访客首次进场时调用 `ChooseItems` 和 `DrawState`，把抽中的物品 ID 和配置保存到这次来访。展示选项时，`ConfigureItem` 接收实际物品和该选项的配置副本。
- **替换交互。** 在访客上以 `ICounterBarter` 登记自己的实现。需要由原有剧情触发摆货或取消时，同时实现 `ICounterBarterOffer`。平板和剧情读取当前登记的实例。
- **替换货物持有方式。** 保留内置访客交互，在该访客上以 `ICounterBarterGoods` 登记自己的持有组件。组件负责展示、撤回和持久化自己的货物，每组选项使用独立的 `CounterBarterSettlement`。需要反复展示同一件实物时，调用 `shop.TryWithdrawCustomerProperty(item, destroy: false)` 收回原来的物品实例，由组件保管，稍后可原样摆回。柜台上的物品保存引用，单独保管的物品由持有组件保存其数据。用 `RegisterVisitState<ICounterBarterGoods>` 为组件自己的 `StateId` 登记读取函数，使存档在访客尚未重新装配时也能还原持有关系。
- **结算。** 通过 `CounterBarterGoods.For(shop, visit)` 获取当前持有组件，将新建的实物传给 `TryShow`。使用 `shop.Get<ShopCounterTrade>().TrySettleCounterBarter(selectPayments)` 可在结算期间匹配支付物，返回 null 表示拒绝，空列表表示免费。已匹配支付物的调用方也可使用 `shop.Get<ShopCounterTrade>().TryAcceptCounterBarter(payments)`。宿主在发出收据前移交双方货物，并把当前选项的 `Settlement.Completed` 置为真。收据订阅者可直接读取结果或保存游戏。
- **成交后的去向。** 前柜上已属于玩家的散件和刚成交的货物先尝试移到称重柜。启用游戏的“将买到的物品移入库存”设置后，只有刚从前柜买到的货物会继续尝试进入店内仓库或外出地点的地面。目的地放不下时，物品留在原位。模组可在店铺上登记 `ICounterBarterDelivery` 提供默认收纳策略。需要保留其他模组的处理并调整本次决定时，在 `BuiltInFlows.Customers` 上用 `writer.Edit(writer.Shop.CollectBarterReward)` 登记前后置回调。

### 一、顾客交易规则：`CustomerTrade`、`ICustomerInterests`、`ICounterItemObserver`

命名空间：`ProbablyOverhaul.Shop`

```csharp
// 在顾客注册流中编辑已注册的行为。
plan.OnPostRegister(BuiltInFlows.Customers, writer =>
{
    var guest = writer.Get(new ResourceId("mymod", "customer", "food_buyer"));
    writer.Edit(guest.StartingBudget).RegAfter((ref FunctionCall<ShopSession, long?> call) => call.Result += 100);
});
```

价格、预算和违禁品拒收均可在对应的 `CustomerDefinition` 函数槽上修改。

- `Bid`：返回 `null` 表示拒收该物品；`StartingBudget` 返回 `null` 表示资金不限。
- `AgreedPayment`：若设置，则直接作为合同价结算，不再叠加零售加价或市场波动。
- `BidAdjustmentPercent`：针对普通出价按百分比微调顾客出价。
- `BudgetConversionPercent`：访客向玩家卖出货物后，收入转为本次采购预算的百分比（默认 `50`）。

```csharp
public interface ICustomerInterests : IComponent
{
    IReadOnlyList<ItemCategoryDefinition> WantedCategories { get; }
    IReadOnlyList<ItemCategoryDefinition> ExcludedCategories { get; }
    IReadOnlyList<ItemDefinition> WantedItems { get; }
}

public sealed class CustomerInterests : ICustomerInterests
{
    public IReadOnlyList<ItemCategoryDefinition> WantedCategories { get; }
    public IReadOnlyList<ItemCategoryDefinition> ExcludedCategories { get; }
    public IReadOnlyList<ItemDefinition> WantedItems { get; }

    public CustomerInterests(
        IEnumerable<ItemCategoryDefinition> categories,
        IEnumerable<ItemCategoryDefinition> excluded = null,
        IEnumerable<ItemDefinition> items = null);

    public bool Accepts(IGameItem item);
}

public interface IDonationOffer : IComponent
{
    long? CreditValue(IComponentHost donor, IGameItem item);
}

public interface ICounterItemObserver : IComponent
{
    void OnCounterItem(ShopSession shop, ShopVisit visit, IGameItem item);
}

public enum TradeDirection { PlayerBuys, PlayerSells }

public readonly struct ShopTradeCompleted
{
    public ShopVisit Visit { get; }
    public IGameItem Item { get; }
    public TradeDirection Direction { get; }
    public long Price { get; }
}

public sealed class ShopStockOffer
{
    public IGameItem Item { get; }
    public ShopVisit Visit { get; }
    public bool TryPurchase(long agreedPrice);
}
```

---

### 二、通用交易执行：`TradeSession`、`ITradeAbility`

命名空间：`ProbablyOverhaul.Trading`

```csharp
public readonly struct TradeReceipt
{
    public IComponentHost Buyer { get; }
    public IComponentHost Seller { get; }
    public IGameItem Item { get; }
    public long Price { get; }
    public long QuotedPrice { get; }
}

public readonly struct TradeChange
{
    public TradeChange(Action undo, Action notify = null);
}

public interface ITradeAbility : IComponent
{
    long? Funds { get; }
    long? Bid(IComponentHost seller, IGameItem item, long? askingPrice);
    bool CanSell(TradeReceipt trade);
    TradeChange Buy(TradeReceipt trade);
    TradeChange Sell(TradeReceipt trade);
    IEventSource<TradeReceipt> Purchased { get; }
    IEventSource<TradeReceipt> Sold { get; }
}

public interface INegotiableBudget : ITradeAbility
{
    bool TryAdjustBudget(int percentChange);
}

public interface IExplainedBid : ITradeAbility
{
    long? Bid(IComponentHost seller, IGameItem item, long? askingPrice, Action<string, decimal> explain);
}

public abstract class TradeAbility : ITradeAbility
{
    public abstract long? Funds { get; }
    public virtual long? Bid(IComponentHost seller, IGameItem item, long? askingPrice) => askingPrice;
    public virtual bool CanSell(TradeReceipt trade) => true;
    public IEventSource<TradeReceipt> Purchased { get; }
    public IEventSource<TradeReceipt> Sold { get; }
    protected abstract Action ApplyPurchase(TradeReceipt trade);
    protected abstract Action ApplySale(TradeReceipt trade);
    public TradeChange Buy(TradeReceipt trade);
    public TradeChange Sell(TradeReceipt trade);
}

public sealed class TradeSession
{
    public IComponentHost First { get; }
    public IComponentHost Second { get; }
    public bool IsClosed { get; }
    public event Action<IComponentHost, IGameItem> ItemChanged;
    public event Action<TradeReceipt> Completed;
    public event Action Closed;

    public TradeSession(
        IComponentHost first,
        IComponentHost second,
        Func<TradeReceipt, bool> deliver,
        Func<IComponentHost, IGameItem, bool> preparePurchase = null);

    public void UpdateItem(IComponentHost actor, IGameItem item);
    public void Close();

    public bool TryQuote(IComponentHost buyer, IGameItem item, long? ask,
        bool acceptRemainingFunds, out TradeReceipt trade);

    public bool TryQuote(IComponentHost buyer, IGameItem item, long? ask,
        bool acceptRemainingFunds, out TradeReceipt trade, Action<TradePriceLine> explain);

    public bool TryTrade(IComponentHost buyer, IGameItem item, long? ask,
        bool acceptRemainingFunds = false, long? expectedPrice = null);

    public bool TryBargain(IComponentHost participant, BargainOffer offer, int percent);
}
```

**执行顺序与回滚语义**：

```mermaid
sequenceDiagram
    participant Caller as 调用方
    participant Trade as TradeSession
    participant Buyer as 买家 ITradeAbility
    participant Seller as 卖家 ITradeAbility

    Caller->>Trade: TryTrade(buyer, item, ask)
    Trade->>Trade: PreparePurchase(buyer, item)
    Trade->>Buyer: Bid(seller, item, ask) 与 Funds 校验
    Trade->>Seller: CanSell(trade)
    Trade->>Buyer: Buy(trade) 记录 Undo 与 Notify
    Trade->>Seller: Sell(trade) 记录 Undo 与 Notify
    Trade->>Trade: Deliver(trade) 执行实物转移
    alt 全部成功
        Trade->>Trade: Finish(trade) 并触发双方 Notify
        Trade-->>Caller: 返回 true
    else 交割失败或会话已关闭
        Trade->>Seller: 逆序执行 Sell.Undo
        Trade->>Buyer: 逆序执行 Buy.Undo
        Trade-->>Caller: 返回 false
    end
```

1. `TryTrade` 先调用 `preparePurchase(buyer, item)`，再通过 `Quote` 检查双方存活状态、`ITradeAbility.Bid`、资金上限（`acceptRemainingFunds` 允许买家出尽剩余资金）及 `CanSell`。
2. 分别执行 `buying.Buy(trade)` 和 `selling.Sell(trade)` 记录 `TradeChange`。
3. 调用 `TradeSession.Deliver(trade)` 完成实物转移；一旦任意阶段失败，按逆序执行已收集的 `Undo` 委托，确保资金与库存不会出现单边扣除。

---

### 三、议价与施压：`BargainOffer`、`IBargaining`、`IBargainForecast`

命名空间：`ProbablyOverhaul.Trading`

```csharp
public enum BargainOffer
{
    Discount,
    Markup,
    BuyingMarkup,
    BuyingDiscount,
    Blackmail,
    Threaten
}

public interface IVisitPressure : IComponent
{
    bool Coerced { get; }
    bool Threatened { get; }
}

public interface IBargainForecast : IComponent
{
    bool Offered(BargainOffer offer);
    (int Accept, int Leave) Odds(BargainOffer offer, int percent);
    double PreviewReputation(TradeDirection direction, double initial, BargainOffer offer, int percent);
}

public interface IBargaining : IComponent
{
    bool CanOffer(BargainOffer offer);
    bool Propose(BargainOffer offer, int percent);
    decimal PriceFactor(TradeDirection direction);
    double ReputationFactor(TradeDirection direction, double initial);
}
```

- `PriceFactor(TradeDirection)` 返回当前议价叠加勒索/威胁后的最终价格乘数。
- 一次来访中，卖出方向（`Discount` / `Markup`）与买入方向（`BuyingDiscount` / `BuyingMarkup`）各自互斥且只能生效一次；`Blackmail`（勒索）和 `Threaten`（持枪威胁）对安保官员不可用，且受 `IVisitPressure` 记录并影响后续举报能力。

---

### 四、真伪质询、放大镜检验与独立鉴定委托

#### 4.1 放大镜检查与真伪质询

命名空间：`ProbablyOverhaul.Shop` 与 `ProbablyOverhaul.Gameplay`

```csharp
// ProbablyOverhaul.Shop
public interface IInspectionLayers : IItemComponent
{
    void Compose(IInspectionLayerWriter layers);
}

public interface IInspectionLayerWriter
{
    void Add(int order, Sprite normal, Rect normalBounds, Sprite enlarged, Rect enlargedBounds, Color tint);
    void Add(int order, ResourceId artwork, string text = null);
}

public readonly struct InspectionLayer
{
    public int Order { get; }
    public ResourceId? Artwork { get; }
    public Sprite Normal { get; }
    public Rect Bounds { get; }
    public Sprite Enlarged { get; }
    public Rect EnlargedBounds { get; }
    public Color Tint { get; }
    public string Text { get; }
}

public sealed class InspectionGraphic : IContentDefinition
{
    public ResourceId Id { get; }
    public Action<RectTransform, bool, string> Draw { get; }
    public InspectionGraphic(ResourceId id, Action<RectTransform, bool, string> draw); // Id.Kind 必须为 "inspection_layer"
}

public static class ItemInspection
{
    public static bool HasLayers(IGameItem item);
    public static IReadOnlyList<InspectionLayer> Compose(IGameItem item);
}
```

```csharp
// ProbablyOverhaul.Gameplay
public sealed class ItemAppraisalOption
{
    public string Id { get; }
    public DialogueText Label { get; }
    public ItemAppraisalOption(string id, DialogueText label);
}

public enum AppraisalResult { Unavailable, Confirmed, Rejected, Denied }

public interface IItemAppraisal : IItemComponent
{
    string ActualState { get; }
    string ClaimedState { get; }
    IReadOnlyList<ItemAppraisalOption> Options { get; }
    IReadOnlyList<ItemAppraisalOption> InspectionItems { get; }
    bool HasProblem(ItemAppraisalOption option);
    bool MayChallenge(ShopSession shop);
    AppraisalResult Challenge(ShopSession shop, ItemAppraisalOption option);
}

public abstract class ItemAppraisal : ItemComponent, IItemAppraisal
{
    public abstract string ActualState { get; }
    public abstract string ClaimedState { get; }
    public bool Confronted { get; protected set; }
    public abstract IReadOnlyList<ItemAppraisalOption> InspectionItems { get; }
    public abstract bool HasProblem(ItemAppraisalOption option);
    protected abstract void Reveal();
    protected virtual bool CanAffirm { get; }
    public IReadOnlyList<ItemAppraisalOption> Options { get; }
    public bool MayChallenge(ShopSession shop);
    public AppraisalResult Challenge(ShopSession shop, ItemAppraisalOption option);
}
```

#### 4.2 鉴定委托与估价提交

命名空间：`ProbablyOverhaul.Shop`

```csharp
public interface IAppraisalValue : IItemComponent
{
    int TrueValue { get; }
    int Estimate { get; set; }
}

public sealed class AppraisalTypeDefinition : FunctionDefinition
{
    public ResourceId Id { get; }             // Kind 必须为 "appraisal_type"
    public int UnlockRank { get; }
    public DialogueText Name { get; set; }
    public ResourceId? Guide { get; set; }
    public HandlerSlot<Func<ItemLootContext, IGameItem>> Create { get; }

    public AppraisalTypeDefinition(ResourceId id, int unlockRank, Func<ItemLootContext, IGameItem> create);
}

public interface IAppraisalClient : IComponent
{
    bool Submit(ShopSession shop, IGameItem item, int estimate);
}

public sealed class AppraisalClient : IAppraisalClient
{
    public AppraisalClient(ShopVisit owner);
    public bool Submit(ShopSession shop, IGameItem item, int estimate);
}
```

`ShopSession` 上的相关入口：
- `PlaceCustomerProperty(IGameItem item)`：将顾客带来的待鉴物品或委托工件放到前柜台并保留客户物权。
- `shop.Get<ShopAppraisal>().TrySubmitEstimate(item, estimate)`：提交估价，按当前鉴定师等级（`0..3`）与误差档位计算手续费、声望/晋升进度与耐心值。

---

### 五、装配/维修委托：`ICounterCommission` 与 `IServiceSaleMaterials`

命名空间：`ProbablyOverhaul.Shop`

```csharp
public interface ICounterCommission : IComponent
{
    bool Pending { get; }
    IGameItem Candidate { get; }
    string SubmitLabel { get; }
    string PaymentLabel { get; }
    long BasePayment { get; }
    long? Quote(IGameItem item);
    void Describe(IGameItem candidate, Action<string, string> addRow, Func<long, string> credits);
    bool TrySubmit(IGameItem item, long expectedPrice);
    bool AllowsWork(IGameItem workpiece, IGameItem supply);
    Action PrepareWork(IGameItem workpiece, IGameItem supply);
}

public interface IServiceSaleMaterials : IComponent
{
    bool VisitServiceParts(IGameItem delivered, Action<IGameItem, long> accept);
}
```

- 在装配或维修委托期间，顾客工件由 `ShopSession.CommissionWorkpiece` 持有并保留顾客物权；玩家往工件上安装或消耗自身材料时，由 `AllowsWork(workpiece, supply)` 放行，并在交付时通过 `IServiceSaleMaterials.VisitServiceParts` 逐件核算玩家所供材料的价值。

---

### 六、柜台安保与赃物标记：`CounterSecuritySession`、`ICounterSecurityRules`、`IStolenGoods`

命名空间：`ProbablyOverhaul.Shop`

默认证据评估 `EvaluateEvidence` 会遍历 `shop.CustomerStock`（顾客名下摆上柜台与尚未提交的货品，排除玩家自持物品），递归检查未上锁容器内部并识别 `IStolenGoods.IsStolen` 与违禁等级。如需为特殊剧情访客定制盘查结论或赏金结算，可向该 `ShopVisit` 挂载自定义 `ICounterSecurityRules` 或 `ICounterSecuritySubject`。

```csharp
public enum CounterAction { Report, Draw, Holster, Shoot }
public enum SecurityOutcome { None, WantedCapture, IllegalGoods, FalseAlarm, Aug, Innocent, SurvivedShot }

public sealed class CounterInteraction
{
    public ShopSession Shop { get; }
    public Player Player { get; }
    public ShopVisit Customer { get; }
    public CounterAction Action { get; }
    public SecurityOutcome Outcome { get; }
    public CounterReportEvidence Evidence { get; }
    public void Resolve(SecurityOutcome outcome);
}

public readonly struct CounterReportEvidence
{
    public bool Illegal { get; }
    public long Reward { get; }
    public int Severity { get; }
    public CounterReportEvidence(bool illegal, long reward, int severity);
}

public interface ICounterSecurityRules : IComponent
{
    CounterReportEvidence EvaluateEvidence(ShopSession shop, ShopVisit visit);
    void Settle(CounterInteraction action);
}

public sealed class CounterSecuritySession : IComponent
{
    public bool TryAct(Player player, ShopVisit customer, CounterAction action);
}

public interface IStolenGoods : IItemComponent
{
    bool IsStolen { get; }
    int Heat { get; }
    void SetStolen(bool value);
    void SetHeat(int heat);
}
```

---

### 七、市场情报单据：`IMarketTipSlip`

命名空间：`ProbablyOverhaul.Shop`

```csharp
public interface IMarketTipSlip : IItemComponent
{
    TextRef EventTitle { get; }
    int DaysUntilStart { get; }
    int Duration { get; }
    void Issue(TextRef title, int delay, int length);
}
```

`Issue` 会同步更新纸条正文并参与夜间推进（`DaysUntilStart` 逐晚递减，倒计时结束后销毁自身）。

同一顾客可有多次来访，每次分别通过 `visit.Get<VisitTrading>()` 管理预算、重复购买品类限制、违禁品拒收规则和已购物品。柜台陈列的物品与报价由此次来访的 `VisitTradeStock` 和 `ICustomerStock` 管理。离场后，店铺的 `ShopSalesHistory` 接管已购买的实物，供后续销售复核使用。
