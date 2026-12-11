using ProbablyOverhaul.NewGame;
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Trading;
using static ProbablyOverhaul.Shop.EquipmentOrderContent;
using static ProbablyOverhaul.Shop.EquipmentOrderDefinition;

namespace ProbablyOverhaul.Shop;

public interface IEquipmentOrder : ICounterCommission, IServiceSaleMaterials
{
    long? Bid(IGameItem item);
    long? Payment(IGameItem item);
    void Delivered(IGameItem item);
    void Cancel();
}

// The host and presentation ask for specialized contracts. Resolve the current order on every action.
internal sealed class EquipmentOrderCounter : ICounterCommission, IServiceSaleMaterials, ICounterDismissal, ITradeConversation, IConversation
{
    private readonly ShopVisit visit;
    internal EquipmentOrderCounter(ShopVisit visit) => this.visit = visit;
    private IEquipmentOrder Active => visit.Get<IEquipmentOrder>();
    private IConversation Greeting => Active as IConversation;
    public string FirstLine => Greeting?.FirstLine;
    public string Cursor { get => Greeting?.Cursor; set { if (Greeting is { } model) model.Cursor = value; } }
    public bool Finished { get => Greeting?.Finished ?? true; set { if (Greeting is { } model) model.Finished = value; } }
    public bool AllowsDismiss => Greeting?.AllowsDismiss ?? true;
    public DialogueLine Build(string key) => Greeting?.Build(key) ?? new DialogueLine(null, null);
    public bool Pending => Active.Pending;
    public IGameItem Candidate => Active.Candidate;
    public string SubmitLabel => Active.SubmitLabel;
    public string PaymentLabel => Active.PaymentLabel;
    public long BasePayment => Active.BasePayment;
    public long? Quote(IGameItem item) => Active.Quote(item);
    public void Describe(IGameItem candidate, Action<string,string> addRow, Func<long,string> credits) =>
        Active.Describe(candidate, addRow, credits);
    public bool TrySubmit(IGameItem item, long expectedPrice) => Active.TrySubmit(item, expectedPrice);
    public bool AllowsWork(IGameItem item, IGameItem supply) => Active.AllowsWork(item, supply);
    public Action PrepareWork(IGameItem item, IGameItem supply) => Active.PrepareWork(item, supply);
    public bool VisitServiceParts(IGameItem delivered, Action<IGameItem,long> accept) => Active.VisitServiceParts(delivered, accept);
    public bool Intercept(ShopSession shop, ShopVisit visitor) => Active is ICounterDismissal dismissal && dismissal.Intercept(shop, visitor);
    public void Accepted(ShopSession shop, TradeDirection direction) => (Active as ITradeConversation)?.Accepted(shop, direction);
    public void Resume(ShopSession shop) => (Active as ITradeConversation)?.Resume(shop);
}

internal sealed class EquipmentCommission : IEquipmentOrder, ICounterDismissal, ITradeConversation, IConversation
{
    private readonly ShopSession shop;
    private readonly ShopVisit visit;
    private readonly OrderText text;
    private readonly TextRef name;
    private readonly int tier;
    private readonly TextRef request;
    private readonly ItemDefinition model;
    private readonly bool service, best;
    private readonly ResourceId? family;
    private readonly long basePay;
    private readonly List<Requirement> criteria = new();
    private static readonly ResourceId ammo = StockItem.Category("ammunition"), melee = StockItem.Category("melee_weapon"),
        munition = StockItem.Category("munition"), junk = StockItem.Category("junk"), tool = StockItem.Category("tool"),
        household = StockItem.Category("household_good");
    private JObject State { get; }
    public bool Pending => !State.Value<bool>("complete");
    public string SubmitLabel => text.Accept.Value;
    public string PaymentLabel => text.Fee.Value;
    public long BasePayment => Reward(basePay);

    internal EquipmentCommission(ShopSession shop, ShopVisit visit, int tier, EquipmentOrderDefinition[] specs,
        IReadOnlyDictionary<ResourceId, EquipmentOrderDefinition> legacyOrders, ItemDefinition[] models, TextRef speaker, OrderText text)
    {
        this.shop = shop; this.visit = visit; this.tier = tier; this.text = text; name = speaker;
        const string slot = "probablystolen::component/equipment_order";
        if (visit.Data[slot] == null)
        {
            var random = GameplayRandom.Current;
            bool favorService = !Array.Exists(models, definition => shop.Player.HeldItems.Count(definition) > 0) && random.Next(100) < 50;
            int pick = favorService ? specs.Length + 1 : random.Next(specs.Length + 2);
            var state = new JObject { ["greeting"] = random.Next(text.Greetings.Length), ["extraPay"] = random.Next(11) };
            if (pick < specs.Length)
            {
                state["spec"] = specs[pick].Id.FullId;
                state["terms"] = CaptureTerms(specs[pick]);
            }
            else if (pick == specs.Length) state["best"] = true;
            else
            {
                int grade = random.Next(100);
                state["model"] = models[random.Next(100) < (tier == 1 ? 70 : 60) ? 0 : 1].Id.FullId;
                state["grade"] = (int)(grade < 40 ? EquipmentGrade.Poor : grade < 80 ? EquipmentGrade.Fair : EquipmentGrade.Good);
            }
            visit.Data[slot] = state;
        }
        State = (JObject)visit.Data[slot];
        if (State.Value<string>("spec") is { } specId)
        {
            var id = ResourceId.Parse(specId);
            if (State["terms"] is not JObject terms)
            {
                if (!legacyOrders.TryGetValue(id, out var original)) throw new ArgumentException("Unknown legacy equipment order " + id);
                terms = CaptureTerms(original);
                State["terms"] = terms;
            }
            var key = (string)terms["request"];
            var split = key.LastIndexOf(':');
            var requestId = ResourceId.Parse(key.Substring(0, split));
            request = shop.Texts.ForSource(requestId.Source).Bind(requestId, key.Substring(split + 1), (string)terms["fallback"]);
            if (terms.Value<string>("cartridge") is { } cartridge) family = ResourceId.Parse(cartridge);
            foreach (JArray row in (JArray)terms["criteria"])
                criteria.Add(new Requirement((Metric)(int)row[0], (int)row[1], (int)row[2]));
            basePay = (int)terms["pay"];
        }
        if (State.Value<string>("model") is { } modelId)
        {
            var id = ResourceId.Parse(modelId);
            model = Array.Find(models, m => m.Id.Equals(id)) ?? throw new ArgumentException("Unknown commission model " + id);
            service = true;
            if (State["criteria"] is JArray rows)
                foreach (JArray row in rows) criteria.Add(new Requirement((Metric)(int)row[0], (int)row[1], (int)row[2]));
        }
        best = State.Value<bool>("best");
        if (best) family = tier == 1 ? Light : Heavy;
        else
        {
            if (service) basePay = tier == 1 ? 30 : tier == 2 ? 60 : 100;
            basePay += State.Value<int>("extraPay");
        }
    }

    private static JObject CaptureTerms(EquipmentOrderDefinition definition)
    {
        var criteria = new JArray();
        foreach (var rule in definition.Rules) criteria.Add(new JArray((int)rule.Metric, rule.Threshold, rule.Bonus));
        return new JObject { ["request"] = definition.Request.FullKey, ["fallback"] = definition.Request.Value,
            ["pay"] = definition.Reward, ["cartridge"] = definition.Cartridge?.FullId, ["criteria"] = criteria };
    }

    public string FirstLine => "hello";
    public string Cursor { get; set; }
    public bool Finished { get; set; }
    public bool AllowsDismiss => true;
    public DialogueLine Build(string line) => line == FirstLine
        ? new DialogueLine(name, text.Greetings[State.Value<int>("greeting")], "request")
        : new DialogueLine(name, service ? string.Format(text.Service.Value, shop.Texts.ForSource(model.Id.Source).Bind(model.Id, "name", model.DefaultName).Value) : best
            ? string.Format(text.Best.Value, FamilyName(family.Value)) : request.Value, null, Issue);

    private string FamilyName(ResourceId id) => id.Equals(Light) ? text.LightName.Value : id.Equals(Heavy) ? text.HeavyName.Value :
        shop.Texts?.Bind(id, "name").Value ?? id.Id;

    private void Issue()
    {
        if (!ReferenceEquals(visit.Get<IEquipmentOrder>(),this) || !service || !Pending || State["criteria"] != null) return;
        var item = shop.ItemFactory.Create(model);
        try
        {
            item.Get<IEquipmentGrade>().Grade = (EquipmentGrade)State.Value<int>("grade");
            if (!shop.Get<ShopCounterTrade>().PlaceCommissionWorkpiece(item)) throw new InvalidOperationException("Customer property could not be placed.");
            var choices = new List<Metric> { Metric.Firepower, Metric.Style, Metric.Reliability, Metric.Recoil, Metric.Ergonomics, Metric.Accuracy };
            if (model.Id.Equals(Shotgun)) choices.Remove(Metric.Firepower);
            int main = tier == 1 ? 1 : 2, side = tier == 3 ? 3 : 2, step = 6 + tier * 2;
            var ratings = item.Get<IEquipmentRatings>();
            for (int i = 0; i < main + side; i++)
            {
                int pick = GameplayRandom.Current.Next(choices.Count);
                var metric = choices[pick]; choices.RemoveAt(pick);
                int threshold = Requirement.Value(item, ratings, metric) + step - 1;
                if (i < main)
                {
                    criteria.Add(new Requirement(metric, threshold));
                    criteria.Add(new Requirement(metric, threshold + step, tier == 1 ? 15 : tier == 2 ? 25 : 40));
                }
                else criteria.Add(new Requirement(metric, threshold, tier == 1 ? 12 : tier == 2 ? 20 : 32));
            }
            var rows = new JArray();
            foreach (var rule in criteria) rows.Add(new JArray((int)rule.Metric, rule.Threshold, rule.Bonus));
            State["criteria"] = rows;
        }
        catch { item.Destroy(); throw; }
    }
    private static readonly ResourceId Shotgun = StockItem.Item("shotgun");
    private IGameItem Workpiece => service && Pending ? VisitTradeStock.Find(shop.CurrentVisit)?.CommissionWorkpiece : null;
    public IGameItem Candidate
    {
        get
        {
            if (!Pending) return null;
            if (service) return Workpiece;
            IGameItem first = null;
            foreach (var placement in shop.Counter.Placed)
                if (!VisitTradeStock.Contains(shop.CurrentVisit, placement.Item) && placement.Item.TryGet<IEquipmentRatings>(out _))
                {
                    first ??= placement.Item;
                    if (Quote(placement.Item) is > 0) return placement.Item;
                }
            return first;
        }
    }
    public bool AllowsWork(IGameItem item, IGameItem supply) => item != null && ReferenceEquals(item, Workpiece) &&
        (supply == null || supply.TryGet<IAssemblyPart>(out _) || supply.TryGet<IEquipmentAttachment>(out _));
    public Action PrepareWork(IGameItem item, IGameItem supply)
    {
        if (!shop.Player.HeldItems.Contains(supply)) return null;
        item.TryGet<IEquipmentGrade>(out var equipment);
        item.TryGet<IItemSockets>(out var mounts);
        bool repair = equipment != null && supply.TryGet<IAssemblyPart>(out _);
        bool attachment = mounts != null && supply.TryGet<IEquipmentAttachment>(out _);
        if (!repair && !attachment) return null;
        var grade = equipment?.Grade;
        long value = repair ? MarketPrice(supply) : 0;
        var definition = supply.Definition.Id;
        return () =>
        {
            if (repair && supply.Lifecycle == ItemLifecycle.Destroyed)
            {
                ((JArray)(State["consumed"] ??= new JArray())).Add(definition.FullId);
                if (equipment.Grade > grade) State["repair"] = (long)Math.Min(long.MaxValue, (decimal)State.Value<long>("repair") + value);
            }
            else if (attachment)
            {
                foreach (var socket in mounts.Sockets)
                    if (ReferenceEquals(socket.Installed,supply))
                    {
                        ItemPossession.Transfer(supply,shop.Player.HeldItems);
                        break;
                    }
            }
        };
    }

    public void Describe(IGameItem candidate, Action<string, string> row, Func<long,string> credits)
    {
        row(text.Mandatory.Value, "");
        if (family.HasValue) row(text.Caliber.Value, FamilyName(family.Value));
        IEquipmentRatings ratings = null;
        candidate?.TryGet(out ratings);
        bool bonusHeading = false;
        foreach (var rule in criteria)
        {
            if (rule.Bonus > 0 && !bonusHeading) { row(text.Bonus.Value, ""); bonusHeading = true; }
            string stat = text.Stats[(int)rule.Metric].Value;
            string value = ratings == null ? "" : Requirement.Value(candidate, ratings, rule.Metric).ToString() + " ";
            row(stat + " > " + rule.Threshold, value + (rule.Bonus > 0 ? "(+" + credits(Reward(rule.Bonus)) + ")" : ""));
        }
        if (best)
        {
            row(text.Bonus.Value,"");
            long? price = candidate != null && Payment(candidate).HasValue ? MarketPrice(candidate) : null;
            row(text.MarketPrice.Value, price.HasValue ? "+" + credits(price.Value) : "");
            row(text.Premium.Format(50), price.HasValue ? "+" + credits((long)decimal.Round(price.Value / 2m)) : "");
        }
        if (service) row(text.Parts.Value, "+" + credits(Parts(candidate)));
        if (shop.GetMarketPrices() is { } prices)
        {
            bool heading = false;
            void Show(TradePriceLine line)
            {
                if (!heading) { row(text.Market.Value, ""); heading = true; }
                row(line.Label.ResolveIn(shop.Texts, shop.Text), line.Amount.ToString("+0;-0") + "%");
            }
            prices.CategoryPricePercent(weapon, Show);
            prices.CategoryPricePercent(firearm, Show);
        }
    }
    private static readonly ResourceId weapon = StockItem.Category("weapon"), firearm = StockItem.Category("firearm");
    private int OrderMarketPercent => (shop.GetMarketPrices()?.CategoryPricePercent(weapon) ?? 0) + (shop.GetMarketPrices()?.CategoryPricePercent(firearm) ?? 0);
    private long Reward(long basis) => (long)Math.Clamp(decimal.Round(basis * Math.Max(0, 100m + OrderMarketPercent + shop.Get<RunOpening>().RetailMarkupPercent) / 100m), 0, long.MaxValue);
    private long MarketPrice(IGameItem item, bool includeContents = true)
    {
        decimal rate = Math.Max(0,100m + (shop.GetMarketPrices()?.PricePercent(item) ?? 0) + shop.Get<RunOpening>().RetailMarkupPercent);
        decimal value = decimal.Round(item.UnitValue * rate / 100m);
        if (includeContents && item.TryGet<ITradeContents>(out var contents))
            foreach (var child in contents.ContainedItems) value += MarketPrice(child);
        return (long)Math.Clamp(value,0,long.MaxValue);
    }
    public bool VisitServiceParts(IGameItem delivered, Action<IGameItem,long> accept)
    {
        if (!service || !Pending) return false;
        if (delivered?.TryGet<IItemSockets>(out var mounts) == true)
            foreach (var socket in mounts.Sockets)
                if (socket.Installed is { } part && shop.Player.HeldItems.Contains(part))
                    accept(part, MarketPrice(part,includeContents:false));
        return true;
    }
    private long Parts(IGameItem item)
    {
        decimal total = State.Value<long>("repair");
        VisitServiceParts(item, (_,value) => total += value);
        return (long)Math.Min(long.MaxValue,total);
    }
    public long? Payment(IGameItem item)
    {
        if (!Pending || item == null || service && !ReferenceEquals(item, Workpiece) || !item.TryGet<IEquipmentRatings>(out var ratings) ||
            family.HasValue && (!item.TryGet<ICartridgeFamily>(out var chamber) || !family.Value.Equals(chamber.Family))) return null;
        if (best)
        {
            long price = MarketPrice(item);
            return (long)Math.Min(long.MaxValue, price + decimal.Round(price / 2m));
        }
        decimal pay = Reward(basePay);
        foreach (var rule in criteria)
            if (rule.Met(item, ratings)) pay += Reward(rule.Bonus);
            else if (rule.Bonus == 0) return null;
        return (long)Math.Min(long.MaxValue, pay + (service ? Parts(item) : 0));
    }
    public long? Bid(IGameItem item)
    {
        if (Pending) return null;
        bool allowed = State.Value<bool>("wantsMelee") && item.Categories.Contains(melee) &&
            (tier < 2 || !item.Categories.Contains(junk)) && (tier < 3 || !item.Categories.Contains(tool) && !item.Categories.Contains(household));
        allowed |= State.Value<bool>("wantsMunition") && item.Categories.Contains(munition);
        allowed |= item.Categories.Contains(ammo) && item.TryGet<ICartridgeFamily>(out var rounds) && rounds.Family.FullId == State.Value<string>("ammo");
        return allowed ? TradeValue.Of(item) : null;
    }
    public long? Quote(IGameItem item)
    {
        if (!Pending || !shop.Get<ShopCounterTrade>().CanDiscussTrade || item == null) return null;
        return shop.Get<ShopCounterTrade>().TryQuoteTrade(item, out var direction, out long pay) && direction == TradeDirection.PlayerSells ? pay : null;
    }
    public bool TrySubmit(IGameItem item, long expectedPrice)
    {
        return Pending && shop.CurrentVisit == visit && item != null && shop.Get<ShopCounterTrade>().TryTradeAt(item, TradeDirection.PlayerSells, expectedPrice);
    }
    public void Delivered(IGameItem item)
    {
        if (!Pending || !item.TryGet<IEquipmentRatings>(out var ratings)) return;
        State["complete"] = true;
        int bonus = 0;
        foreach (var rule in criteria) if (rule.Bonus > 0 && rule.Met(item, ratings)) bonus += 5;
        var random = GameplayRandom.Current;
        bool wantsAmmo = random.Next(100) < 50 + bonus && item.TryGet<ICartridgeFamily>(out _);
        bool wantsMelee = random.Next(100) < 40 + bonus;
        bool wantsMunition = tier >= 2 && random.Next(100) < 30 + bonus;
        decimal budget = (wantsMelee ? MeleeBudget : 0) + (wantsMunition ? tier == 2 ? 150 : 350 : 0);
        if (wantsAmmo)
        {
            State["ammo"] = item.Get<ICartridgeFamily>().Family.FullId;
            long value = TradeValue.Of(item);
            budget += decimal.Round((shop.GetMarketPrices()?.Value(item,value) ?? value) * .33m);
        }
        State["wantsMelee"] = wantsMelee; State["wantsMunition"] = wantsMunition;
        visit.Get<VisitTrading>().Budget = FactionRanks.Budget(shop,visit,(long)Math.Min(long.MaxValue, budget));
        if (!wantsAmmo && !wantsMelee && !wantsMunition) return;
        State["reply"] = "requests";
        Resume(shop);
    }
    public void Accepted(ShopSession session, TradeDirection direction) => Resume(session);
    public void Resume(ShopSession session)
    {
        if (session.CurrentVisit != visit || session.Get<DialogueSession>().IsActive || State.Value<string>("reply") is not { } reply) return;
        var lines = new List<string>();
        if (reply == "stay") lines.Add(text.Stay.Format(visit.Get<VisitTrading>().Budget));
        else
        {
            if (State.Value<string>("ammo") is { } familyId) lines.Add(text.FollowAmmo.Format(FamilyName(ResourceId.Parse(familyId))));
            if (State.Value<bool>("wantsMelee")) lines.Add(text.FollowMelee.Value);
            if (State.Value<bool>("wantsMunition")) lines.Add(text.FollowMunition.Format(text.Munition.Value));
            lines.Add(text.More.Format(visit.Get<VisitTrading>().Budget));
        }
        session.Get<DialogueSession>().Open(new Conversation("reply", _ => new DialogueLine(name, string.Join(" ", lines), null,
            () => State.Remove("reply")), true));
    }
    private int MeleeBudget => tier == 1 ? 60 : tier == 2 ? 120 : 250;
    public void Cancel()
    {
        if (Workpiece == null || !shop.Get<ShopCounterTrade>().TryReleaseCommissionWorkpiece(out var item)) return;
        if (item.TryGet<IItemSockets>(out var mounts))
            foreach (var socket in mounts.Sockets)
                if (shop.Player.HeldItems.Contains(socket.Installed) && socket.TryRemove(out var part)) shop.RestoreItem(part);
        if (State["consumed"] is JArray used)
            foreach (string id in used) shop.RestoreItem(shop.ItemFactory.Create(ResourceId.Parse(id)));
        State.Remove("consumed");
        item.Destroy();
    }
    public bool Intercept(ShopSession session, ShopVisit visitor)
    {
        if (!Pending) return false;
        if (visit.TryGet<IConversation>(out var greeting)) greeting.Finished=true;
        session.Get<DialogueSession>().Close();
        Cancel();
        State["complete"] = true; State["wantsMelee"] = true; visit.Get<VisitTrading>().Budget = FactionRanks.Budget(shop,visit,MeleeBudget);
        State["reply"] = "stay";
        Resume(shop);
        return true;
    }
}
