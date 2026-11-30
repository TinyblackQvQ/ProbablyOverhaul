using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed class CommissaryProduct : IContentDefinition
{
    public ResourceId Id { get; }
    public ItemDefinition Item { get; }
    public ResourceId Category { get; }
    public int Price { get; }
    public int DailyRestock { get; }
    public int Capacity { get; }
    public DialogueText Name { get; }
    public CommissaryProduct(ItemDefinition item, ResourceId category, int price, int dailyRestock, int capacity, DialogueText name)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));
        Id = item.Id;
        if (category.Kind != "category" || price < 1 || dailyRestock < 0 || capacity < 1) throw new ArgumentException("Invalid commissary product.");
        Category = category; Price = price; DailyRestock = dailyRestock; Capacity = capacity;
        Name = name ?? throw new ArgumentNullException(nameof(name));
    }
}

public sealed partial class ShopCatalog
{
    public IReadOnlyDictionary<ResourceId, CommissaryProduct> CommissaryProducts { get; internal set; } =
        new Dictionary<ResourceId, CommissaryProduct>();
}

public interface ICommissaryStamp : IPlayerItemUse
{
    int FaceValue { get; }
    void Issue(int amount, bool genuine);
}

public sealed partial class ShopSession
{
    internal int ProvisionRevision { get; private set; }
    private readonly Dictionary<ResourceId,int> provisions = new();
    public int CommissaryQuantity(CommissaryProduct p) => provisions.TryGetValue(p.Id, out int n) ? n : 0;
    public bool CanBuyProvision(CommissaryProduct p) => CurrentDestination?.Id.Equals(OutingEvents.Commissary) == true &&
        p != null && Catalog.CommissaryProducts.TryGetValue(p.Id, out var registered) && registered == p &&
        CommissaryQuantity(p) > 0 && Player.Properties.Get(CommissaryStock.Credit) >= p.Price;
    public bool TryBuyProvision(CommissaryProduct p)
    {
        RequireServiceAccess();
        if (!CanBuyProvision(p)) return false;
        var item = factory.Create(p.Item);
        try
        {
            if (!DropOnOutingGround(item)) return false;
            provisions[p.Id]--;
            ProvisionRevision++;
            Player.Properties.Set(CommissaryStock.Credit, Player.Properties.Get(CommissaryStock.Credit) - p.Price);
            return true;
        }
        finally { if (item.Components.InventoryHolder == null) item.Destroy(); }
    }
    internal void RestockProvisions(bool opening)
    {
        ProvisionRevision++;
        double bonus = opening ? 0 : OutingEvents.Modifier(this, OutingEvents.Commissary, OutingEvents.Restock);
        foreach (var p in Catalog.CommissaryProducts.Values)
        {
            int change = opening ? 0 : Market?.CategoryPricePercent(p.Category) ?? 0;
            int factor = change switch { 0 => 1, > 0 and < 33 => -2, >= 33 and < 66 => -3, >= 66 => -5,
                > -33 => 2, > -66 => 3, _ => 4 };
            long normal = Math.Clamp(CommissaryQuantity(p) + (opening ? 2L : 1L) * p.DailyRestock * factor, 0, p.Capacity);
            provisions[p.Id] = (int)Math.Clamp(normal + Math.Round(p.Capacity * bonus / 100), 0, p.Capacity);
        }
    }
    internal void RecordCommissaryBurglary()
    {
        bool lost = false;
        foreach (var item in CustomerStock)
        {
            var id = item.Definition.Id;
            if (provisions.TryGetValue(id, out var n) && n > 0) { provisions[id] = n - 1; lost = true; }
        }
        if (lost)
        {
            ProvisionRevision++;
            Market?.StartOutingEvent(Catalog.OutingEvents[OutingEvents.Key("commissary_burglary")]);
        }
    }
    internal List<IGameItem> RedemptionItems()
    {
        var result = OwnedItems(accessibleOnly:true);
        result.AddRange(OutingItems());
        return result;
    }
    public void RedeemCommissaryStamps()
    {
        RequireServiceAccess();
        if (CurrentDestination?.Id.Equals(OutingEvents.Commissary) != true) return;
        foreach (var item in RedemptionItems())
            if (item.TryGet<ICommissaryStamp>(out var stamp)) stamp.TryUse(Player);
    }
    private void ReadProvisions(JObject data)
    {
        provisions.Clear();
        if (data["provisions"] is not JObject rows) return;
        foreach (var row in rows.Properties())
        {
            var id = ResourceId.Parse(row.Name);
            if (Catalog.CommissaryProducts.TryGetValue(id, out var p))
            {
                if (row.Value.Type != JTokenType.Integer || (long)row.Value < 0) throw new ArgumentException("Invalid commissary stock.");
                provisions[id] = (int)Math.Min((long)row.Value, p.Capacity);
            }
        }
    }
}

internal static class CommissaryStock
{
    internal static readonly PlayerPropertyKey<int> Credit = new("ps::player_property/commissary_credit");
    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.PlayerProperties, w => w.Define(Credit, 0));
        plan.OnRegister(BuiltInFlows.CommissaryProducts, (w, results) =>
        {
            var items = results.Get(BuiltInFlows.Items);
            void Add(string id, string category, int price, int rate, int cap) =>
                w.Register(new CommissaryProduct(items.Get(StockItem.Item(id)), StockItem.Category(category), price, rate, cap,
                    w.Texts.Bind(StockItem.Item(id), "name")));
            Add("processed_meat","food",25,2,12); Add("nutrifruit","food",12,4,20); Add("galaxy_blend","food",25,2,10);
            Add("processed_juice","food",14,2,12); Add("processed_milk","food",16,2,12);
            Add("water_ration","water",30,2,8); Add("bandage_item","medical",8,2,8);
        });
        InspectionSupplies.Register(plan);
    }
}
