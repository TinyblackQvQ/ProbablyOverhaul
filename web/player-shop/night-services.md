# 夜间服务

夜间服务（`NightServiceDefinition`）用于描述闭店后的可选支出项目、过夜结算动作、可欠费后付账单，以及配合 `IShopSeizureRules` 决定哪些店内物品会在夜间失窃或抵债。

---

## 一、基本用法

### 1. 注册一项新的夜间服务（`BuiltInFlows.NightServices`）

```csharp
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

plan.OnRegister(BuiltInFlows.NightServices, services =>
{
    var serviceId = new ResourceId("myfirstmod", "store_service", "watch_patrol");
    var texts = services.Texts.ForSource(Source);

    var title = texts.Bind(serviceId, "name", "夜间巡逻");
    var log = texts.Bind(serviceId, "log", "巡逻队昨晚照看了店铺门窗。");

    services.Register(new NightServiceDefinition(
        id: serviceId,
        name: title,
        cost: shop => 30 + shop.Day / 10,
        resolve: (shop, selected) =>
        {
            if (selected) shop.Get<ShopNightServices>().AddNightReportLine(log);
        },
        available: shop => shop.IsServiceUnlocked(serviceId),
        selectedByDefault: false));
});
```

### 2. 自定义不可失窃/可抵债规则（`IShopSeizureRules`）

在 `ContentContext.OnShopCreated(shop => ...)` 中替店铺装配或包装 `IShopSeizureRules`：

```csharp
plan.OnRegister(BuiltInFlows.NightServices, services =>
{
    var safeId = new ResourceId("myfirstmod", "item", "vault_box");

    services.OnShopCreated(shop =>
    {
        var previous = shop.Get<IShopSeizureRules>();
        shop.Override<IShopSeizureRules>(new CustomSeizureRules(previous, safeId));
    });
});

sealed class CustomSeizureRules : IShopSeizureRules
{
    private readonly IShopSeizureRules inner;
    private readonly ResourceId vaultId;

    public CustomSeizureRules(IShopSeizureRules inner, ResourceId vaultId)
    {
        this.inner = inner;
        this.vaultId = vaultId;
    }

    public SeizureDisposition Classify(IGameItem item)
        => item.Definition.Id == vaultId ? SeizureDisposition.Protected : inner.Classify(item);
}
```

---

## 二、核心 API 参考（`ProbablyOverhaul.Shop`）

### 1. `NightServiceDefinition`（`NightServices.cs`）

```csharp
public sealed class NightServiceDefinition : FunctionDefinition
{
    public ResourceId Id { get; }
    public DialogueText Name { get; }
    public HandlerSlot<Func<ShopSession, long>> Cost { get; }
    public HandlerSlot<Func<ShopSession, bool>> Available { get; }
    public bool SelectedByDefault { get; }
    public bool Mandatory { get; set; }
    public bool EarnsNetworkFavor { get; set; }
    public bool AllowArrears { get; set; }
    public HandlerSlot<Action<ShopSession, bool, Action<DialogueText, string>>> DescribeBill { get; }
    public HandlerSlot<Action<ShopSession, bool>> SettleAccount { get; }
    public HandlerSlot<Action<ShopSession, bool>> Resolve { get; }

    public NightServiceDefinition(
        ResourceId id,
        DialogueText name,
        Func<ShopSession, long> cost,
        Action<ShopSession, bool> resolve,
        Func<ShopSession, bool> available = null,
        bool selectedByDefault = false,
        Action<ShopSession, bool> settleAccount = null,
        Action<ShopSession, bool, Action<DialogueText, string>> describeBill = null);
}
```

- `Mandatory = true`：表示该项服务在可用时强制扣费/生效（玩家不可取消勾选）。
- `AllowArrears = true`：允许账户余额不足时记入拖欠，并与 `DescribeBill` / `SettleAccount` 配合展示和结清欠费。

### 2. 电费账户与扣押规则接口（`ConverterBill.cs`、`ShopSeizureRules.cs`）

```csharp
public interface IShopElectricityAccount : IComponent
{
    long BillingDay { get; }
    decimal RateMultiplier { get; }
    long NightUnits { get; }
    long DayUnits { get; }
    long OverdueCredits { get; }
    long AmountDue { get; }
    bool Suspended { get; }
    bool CanRecord(int units, decimal unitRate);
    bool TryRecord(int units, decimal unitRate);
    void Settle(bool paid);
}

public enum SeizureDisposition { Protected, SearchContents, Take }

public interface IShopSeizureRules : IComponent
{
    SeizureDisposition Classify(IGameItem item);
}
```

### 3. `ShopSession` 夜间服务控制方法

- `IntroduceService(ResourceId)` / `IsServiceIntroduced(ResourceId)`
- `SetServiceUnlocked(ResourceId, bool)` / `IsServiceUnlocked(ResourceId)`
- `NightServiceSelected(NightServiceDefinition)` / `SelectNightService(NightServiceDefinition, bool)`
- `InvalidateNightServiceQuotes()`
- `AddNightReportLine(TextRef, params object[])` / `NightReportLines()`
- `PowerOn`、`UninsuredNights`、`Vandalized`、`NightServiceBillingDay`、`IsOvernightProcessing`
