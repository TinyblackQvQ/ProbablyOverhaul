using ProbablyOverhaul.Content;
using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed class MarketEventDefinition : FunctionDefinition
{
    private bool drawRandomly = true;
    private bool closesTransit;
    private bool startsLockdown;
    private bool blockedDuringLockdown;
    private bool interruptsGridPower;
    private bool publishInNewspaper = true;
    private TextRef newsTitle;
    private TextRef newsBody;
    private int priceDirection;
    private IReadOnlyList<ResourceId> offeredOrders = Array.Empty<ResourceId>();
    private IReadOnlyList<(ItemCategoryDefinition Category,int Percent)> calendarPriceChanges = Array.Empty<(ItemCategoryDefinition Category,int Percent)>();
    public TextRef Title { get; }
    public TextRef Description { get; }
    public int Duration { get; }
    public int Cooldown { get; }
    public int Weight { get; }
    public bool Cosmetic { get; }
    /// <summary>Scripted events can be scheduled by content or assigned a fixed opening date.</summary>
    public bool DrawRandomly { get => drawRandomly; set { RequireEditable(); drawRandomly = value; } }
    public HandlerSlot<Func<int, bool, bool>> StartsOnDay { get; }
    public bool ClosesTransit { get => closesTransit; set { RequireEditable(); closesTransit = value; } }
    public HandlerSlot<Func<ShopSession, bool>> RetiresWhen { get; }
    public bool StartsLockdown { get => startsLockdown; set { RequireEditable(); startsLockdown = value; } }
    public bool BlockedDuringLockdown { get => blockedDuringLockdown; set { RequireEditable(); blockedDuringLockdown = value; } }
    public bool InterruptsGridPower { get => interruptsGridPower; set { RequireEditable(); interruptsGridPower = value; } }
    public FactionOperation Operation { get; private set; }
    public void DefineOperation(FunctionWriter writer, ResourceId faction, Func<FactionActivity, int, bool> eligible,
        Action<FactionActivity> apply, Func<Players.Player, bool> canDisclose)
    {
        writer.RequireFunction(StartsOnDay);
        if (Operation != null) throw new InvalidOperationException("An operation is already defined for " + Id);
        Operation = new FactionOperation(faction, DefineFunction(eligible, nameof(FactionOperation.Eligible)),
            DefineFunction(apply, nameof(FactionOperation.Apply)), DefineFunction(canDisclose, nameof(FactionOperation.CanDisclose)));
    }
    /// <summary>Orders offered to each store when this event starts.</summary>
    public IReadOnlyList<ResourceId> OfferedOrders
    {
        get => offeredOrders;
        set { RequireEditable(); offeredOrders = Array.AsReadOnly(value.ToArray()); }
    }
    /// <summary>Direction of the price movement indicated on the calendar.</summary>
    public int PriceDirection { get => priceDirection; set { RequireEditable(); priceDirection = value; } }
    public bool PublishInNewspaper { get => publishInNewspaper; set { RequireEditable(); publishInNewspaper = value; } }
    public TextRef NewsTitle { get => newsTitle; set { RequireEditable(); newsTitle = value; } }
    public TextRef NewsBody { get => newsBody; set { RequireEditable(); newsBody = value; } }
    public HandlerSlot<Func<ResourceId, int>> CategoryPricePercent { get; }
    /// <summary>Ordered category effects shown when the player selects this event on the calendar.</summary>
    public IReadOnlyList<(ItemCategoryDefinition Category,int Percent)> CalendarPriceChanges
    {
        get => calendarPriceChanges;
        set { RequireEditable(); calendarPriceChanges = Array.AsReadOnly(value.ToArray()); }
    }
    internal string CalendarDetail()
    {
        var changes = new System.Text.StringBuilder();
        foreach (var (category,percent) in CalendarPriceChanges)
        {
            if (category == null || percent == 0) continue;
            if (percent > 0) changes.Append('+');
            changes.Append(percent).Append("% ").Append(category.DisplayName).Append('\n');
        }
        return changes.ToString();
    }
    public HandlerSlot<Func<IGameItem,int>> PricePercent { get; }
    public HandlerSlot<Action<ShopSession,GenerateShopCustomers>> GenerateVisitors { get; }
    public MarketEventDefinition(ResourceId id, TextRef title, TextRef description, int duration, int weight, int cooldown = 3, bool cosmetic = false) : base(id)
    {
        if (id.Kind != "market_event" || duration <= 0 || weight <= 0 || cooldown < 0) throw new ArgumentException("Invalid market event.");
        Title = title ?? throw new ArgumentNullException(nameof(title)); Description = description;
        Duration = duration; Weight = weight; Cooldown = cooldown; Cosmetic = cosmetic;
        StartsOnDay = DefineFunction<Func<int, bool, bool>>(static (_, _) => false, nameof(StartsOnDay));
        RetiresWhen = DefineFunction<Func<ShopSession, bool>>(static _ => false, nameof(RetiresWhen));
        CategoryPricePercent = DefineFunction<Func<ResourceId, int>>(static _ => 0, nameof(CategoryPricePercent));
        PricePercent = DefineFunction<Func<IGameItem,int>>(static _ => 0, nameof(PricePercent));
        GenerateVisitors = DefineFunction<Action<ShopSession,GenerateShopCustomers>>(static (_, _) => { }, nameof(GenerateVisitors));
    }
}
