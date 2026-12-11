using ProbablyOverhaul.Components;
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

public interface ICommissaryStamp : IPlayerItemUse
{
    int FaceValue { get; }
    void Issue(int amount, bool genuine);
}

public sealed class CommissaryInventory : IHostStateComponent
{
    private static readonly ResourceId SnapshotId = new("probablystolen", "component", "commissary_inventory");
    ResourceId IHostStateComponent.StateId => SnapshotId;

    private readonly ShopSession ownerShop;
    internal CommissaryInventory(ShopSession shop) => ownerShop = shop;
    internal static FlowOrdering DefineFlow(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.CommissaryProducts, writer => writer.OnShopCreated(static shop => shop.Set(new CommissaryInventory(shop))));
        plan.OnRegister(BuiltInFlows.CommissaryProducts, writer => writer.OnShopCreated(shop =>
            shop.Events.Subscribe<OpeningMarketDay>(day => shop.Get<CommissaryInventory>().RestockProvisions(day.FirstDay))));
        return plan.DefineDefinitions(BuiltInFlows.CommissaryProducts);
    }


    internal int ProvisionRevision { get; private set; }
    private readonly Dictionary<ResourceId,int> provisions = new();
    public int CommissaryQuantity(CommissaryProduct p) => provisions.TryGetValue(p.Id, out int n) ? n : 0;
    public bool CanBuyProvision(CommissaryProduct p) => ownerShop.Get<ShopTravel>().CurrentDestination?.Id.Equals(OutingEvents.Commissary) == true &&
        p != null && ownerShop.Catalog.Results.Get(BuiltInFlows.CommissaryProducts).TryGetValue(p.Id, out var registered) && registered == p &&
        CommissaryQuantity(p) > 0 && ownerShop.Player.Get<PlayerProperties>().Get(CommissaryStock.Credit) >= p.Price;
    public bool TryBuyProvision(CommissaryProduct p)
    {
        ownerShop.RequireServiceAccess();
        if (!CanBuyProvision(p)) return false;
        using var transfer = ItemPossession.BeginTransfer();
        var credit = ownerShop.Player.Get<PlayerProperties>().GetProperty(CommissaryStock.Credit);
        int balance = credit.Value - p.Price;
        var item = ownerShop.ItemFactory.Create(p.Item);
        try
        {
            if (!ownerShop.Get<ShopTravel>().DropOnOutingGround(item)) return false;
            provisions[p.Id]--;
            ProvisionRevision++;
            item.TransferOwnership(ownerShop.Player.OwnerId);
            try { credit.SetBase(balance); }
            catch
            {
                // SetBase publishes after writing the balance. A listener failure leaves a paid purchase intact.
                if (credit.BaseValue != balance)
                {
                    provisions[p.Id]++;
                    ProvisionRevision++;
                    item.Destroy();
                }
                throw;
            }
            return true;
        }
        finally { if (item.Components.InventoryHolder == null) item.Destroy(); }
    }
    internal void RestockProvisions(bool opening)
    {
        ProvisionRevision++;
        double bonus = opening ? 0 : OutingEvents.Modifier(ownerShop, OutingEvents.Commissary, OutingEvents.Restock);
        foreach (var p in ownerShop.Catalog.Results.Get(BuiltInFlows.CommissaryProducts).Values)
        {
            int change = opening ? 0 : ownerShop.GetMarketPrices()?.CategoryPricePercent(p.Category) ?? 0;
            int factor = change switch { 0 => 1, > 0 and < 33 => -2, >= 33 and < 66 => -3, >= 66 => -5,
                > -33 => 2, > -66 => 3, _ => 4 };
            long normal = Math.Clamp(CommissaryQuantity(p) + (opening ? 2L : 1L) * p.DailyRestock * factor, 0, p.Capacity);
            provisions[p.Id] = (int)Math.Clamp(normal + Math.Round(p.Capacity * bonus / 100), 0, p.Capacity);
        }
    }
    internal void RecordCommissaryBurglary()
    {
        bool lost = false;
        foreach (var item in VisitTradeStock.Items(ownerShop.CurrentVisit))
        {
            var id = item.Definition.Id;
            if (provisions.TryGetValue(id, out var n) && n > 0) { provisions[id] = n - 1; lost = true; }
        }
        if (lost)
        {
            ProvisionRevision++;
            ownerShop.GetOutingEvents()?.StartOutingEvent(ownerShop.Catalog.Results.Get(BuiltInFlows.OutingEvents)[OutingEvents.Key("commissary_burglary")]);
        }
    }
    internal List<IGameItem> RedemptionItems()
    {
        var result = ownerShop.OwnedItems(accessibleOnly:true);
        result.AddRange(ownerShop.Get<ShopTravel>().OutingItems());
        return result;
    }
    public void RedeemCommissaryStamps()
    {
        ownerShop.RequireServiceAccess();
        if (ownerShop.Get<ShopTravel>().CurrentDestination?.Id.Equals(OutingEvents.Commissary) != true) return;
        foreach (var item in RedemptionItems())
            if (item.TryGet<ICommissaryStamp>(out var stamp)) stamp.TryUse(ownerShop.Player);
    }
    JObject IHostStateComponent.SaveState(IItemFactory factory)
    {
        var data = new JObject();
        var values = new JObject();
        foreach (var entry in provisions) values.Add(entry.Key.FullId, entry.Value);
        data["provisions"] = values;
        return data;
    }
    void IHostStateComponent.RestoreState(JObject data, IItemFactory factory)
    {
        provisions.Clear();
        if (data["provisions"] is not JObject rows) return;
        foreach (var row in rows.Properties())
        {
            var id = ResourceId.Parse(row.Name);
            if (ownerShop.Catalog.Results.Get(BuiltInFlows.CommissaryProducts).TryGetValue(id, out var p))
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
