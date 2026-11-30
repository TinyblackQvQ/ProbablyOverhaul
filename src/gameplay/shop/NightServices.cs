using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed class NightServiceDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    public DialogueText Name { get; }
    public Func<ShopSession, long> Cost { get; }
    public Func<ShopSession, bool> Available { get; }
    public bool SelectedByDefault { get; }
    public bool Mandatory { get; set; }
    /// <summary>Reserve the other selected services first. Carry this whole bill forward if the remaining credits cannot pay it.</summary>
    public bool AllowArrears { get; set; }
    public Action<ShopSession, bool, Action<DialogueText, string>> DescribeBill { get; set; }
    /// <summary>Post payment or arrears to this service's account after the debit, before overnight gameplay callbacks.</summary>
    public Action<ShopSession, bool> SettleAccount { get; set; }
    public Action<ShopSession, bool> Resolve { get; }
    public NightServiceDefinition(ResourceId id, DialogueText name, Func<ShopSession,long> cost, Action<ShopSession,bool> resolve,
        Func<ShopSession,bool> available = null, bool selectedByDefault = false)
    {
        if (id.Kind != "store_service") throw new ArgumentException("Expected a store service.");
        Id = id; Name = name ?? throw new ArgumentNullException(nameof(name));
        Cost = cost ?? throw new ArgumentNullException(nameof(cost)); Resolve = resolve ?? throw new ArgumentNullException(nameof(resolve));
        Available = available ?? (_ => true); SelectedByDefault = selectedByDefault;
    }
}

public sealed partial class ShopSession
{
    private readonly Dictionary<ResourceId,bool> nightSelection = new();
    private int serviceSettlementDay;
    private static readonly ShopArea[] InsuredAreas = { ShopArea.Storage, ShopArea.Counter, ShopArea.FrontCounter, ShopArea.DisplayCase, ShopArea.Dossier, ShopArea.Trash };
    private long? insuranceQuote;
    // REV13 applies opening prices until closing the shutter recalculates the first statement.
    private bool UsesOpeningPrices => !ClosedForDay && serviceSettlementDay == 0;
    private void QuoteInsuranceAtClose()
    {
        decimal assets = Player.Credits;
        foreach (var item in InsuredStock()) assets += Trading.TradeValue.Of(item);
        decimal premium = (decimal.Floor(assets / 400) + 3) * (Difficulty?.InsuranceMultiplier ?? 1);
        if (Player.Properties.TryGet(ShopPlayerProperties.InsurancePricePercent, out int rate)) premium *= rate / 100m;
        insuranceQuote = (long)Math.Clamp(decimal.Round(premium), 0, long.MaxValue);
    }
    private IEnumerable<IGameItem> InsuredStock()
    {
        foreach (var area in InsuredAreas)
            foreach (var placed in HomeGrid(area).Placed)
                if (!IsCustomerStock(placed.Item)) yield return placed.Item;
        foreach (var placed in HomeGrid(ShopArea.Facilities).Placed)
        {
            var fixture = placed.Item;
            if (IsCustomerStock(fixture) || fixture.Storage is ILockableStorage { IsLocked: true } ||
                fixture.Components.Contents is not { } contents) continue;
            foreach (var child in contents.ContainedItems)
                if (!IsCustomerStock(child) && (child.ImmediateHolder() is not IItemExportPolicy policy || policy.CanExportItem(child)))
                    yield return child;
        }
    }
    private long tariffRevision = -1;
    private int gridTier;
    internal int GridTier
    {
        get
        {
            if (tariffRevision != networkRevision)
            {
                gridTier = HasNetworkUpgrade(Machines.ChargingEquipment.Hijack3) ? 3 : HasNetworkUpgrade(Machines.ChargingEquipment.Hijack2) ? 2 :
                    HasNetworkUpgrade(Machines.ChargingEquipment.Hijack) ? 1 : 0;
                tariffRevision = networkRevision;
            }
            return gridTier;
        }
    }
    public long NightServiceBillingDay => (long)Day + (serviceSettlementDay == Day ? 1 : 0);
    public bool IsOvernightProcessing => processingNight || endingDay && serviceSettlementDay == Day;
    internal long NightServiceQuoteRevision { get; private set; }
    /// <summary>Signal that an open closing statement needs new prices or line items.</summary>
    public void InvalidateNightServiceQuotes()
    {
        RequireSessionThread();
        NightServiceQuoteRevision++;
    }
    internal bool GridBlackedOut => Market?.GridPowerInterrupted == true && GridTier == 0;
    private bool paidPower = true;
    internal bool UsesLocalPower => Player.Properties.GetOrDefault(Machines.LocalPower.OffGrid);
    public bool PowerOn => UsesLocalPower ? Player.HeldItems.Count(Machines.LocalPower.Supplying) > 0 :
        !GridBlackedOut && (paidPower || GridTier > 0);
    public int UninsuredNights { get; private set; }
    public bool NightServiceSelected(NightServiceDefinition service) => nightSelection.TryGetValue(service.Id,out bool value) ? value : service.SelectedByDefault;
    public bool SelectNightService(NightServiceDefinition service, bool value)
    {
        RequireAccess();
        if (service == null || service.Mandatory || !ClosedForDay || endingDay || serviceSettlementDay == Day || !Catalog.NightServices.Contains(service) || !service.Available(this)) return false;
        nightSelection[service.Id] = value;
        return true;
    }
    private readonly List<(TextRef Message, object[] Arguments)> overnightLog = new();

    /// <summary>TextRef arguments retain their translation across language changes and saved reports.</summary>
    public void AddNightReportLine(TextRef message, params object[] arguments)
    {
        if (message == null) throw new ArgumentNullException(nameof(message));
        if (arguments == null) throw new ArgumentNullException(nameof(arguments));
        var values = arguments.Length == 0 ? Array.Empty<object>() : new object[arguments.Length];
        for (int i = 0; i < values.Length; i++)
        {
            var value = arguments[i];
            values[i] = value is null or TextRef or string or int or long or decimal or double or bool
                ? value : JToken.FromObject(value).ToObject<object>();
        }
        overnightLog.Add((message, values));
    }

    public IEnumerable<string> NightReportLines()
    {
        foreach (var (message, arguments) in overnightLog)
        {
            if (arguments.Length == 0) { yield return message.Value; continue; }
            var values = new object[arguments.Length];
            for (int i = 0; i < values.Length; i++)
                values[i] = arguments[i] is TextRef label ? label.Value : arguments[i];
            yield return message.Format(values);
        }
    }

    internal sealed class ServiceQuote
    {
        internal readonly NightServiceDefinition Service;
        internal readonly long Cost;
        internal readonly bool Selected;
        internal bool Paid;
        internal ServiceQuote(NightServiceDefinition service, bool selected, long cost)
        { Service = service; Selected = selected; Paid = selected; Cost = cost; }
    }
    internal List<ServiceQuote> QuoteNightServices(bool showUnselectedPrices, out decimal total)
    {
        var lines = new List<ServiceQuote>();
        total = 0;
        foreach (var service in Catalog.NightServices)
        {
            if (!service.Available(this)) continue;
            bool selected = NightServiceSelected(service);
            long cost = selected || showUnselectedPrices ? service.Cost(this) : 0;
            if (cost < 0) throw new InvalidOperationException("Negative service cost: " + service.Id);
            if (selected && !service.AllowArrears) total += cost;
            lines.Add(new ServiceQuote(service, selected, cost));
        }
        foreach (var line in lines)
        {
            if (!line.Selected || !line.Service.AllowArrears) continue;
            line.Paid = total + line.Cost <= Player.Credits;
            if (line.Paid) total += line.Cost;
        }
        return lines;
    }
    internal static ResourceId Service(string id) => new("ps","store_service",id);
    private bool insuredTonight, hiredCrew;
    private int lastVandalism, criminalNextNight;
    public bool Vandalized { get; private set; }
    private void SettleServices()
    {
        if (serviceSettlementDay == Day) return;
        var lines = QuoteNightServices(false, out decimal total);
        insuredTonight = hiredCrew = false;
        if (total > Player.Credits) throw new InvalidOperationException("Insufficient funds for the selected nightly services.");
        overnightLog.Clear();
        Player.AddCredits(-(long)total);
        serviceSettlementDay = Day;

        List<Exception> failures = null;
        foreach (var line in lines)
        {
            try { line.Service.SettleAccount?.Invoke(this, line.Paid); }
            catch (Exception ex) { (failures ??= new()).Add(new InvalidOperationException(line.Service.Id.FullId, ex)); }
        }
        foreach (var line in lines)
        {
            try { line.Service.Resolve(this, line.Paid); }
            catch (Exception ex) { (failures ??= new()).Add(new InvalidOperationException(line.Service.Id.FullId,ex)); }
        }
        if (failures != null) throw new AggregateException(failures);
    }
    private void WriteNightServices(JObject data)
    {
        WriteStorefront(data);
        var choices = new JObject();
        foreach (var selection in nightSelection) choices[selection.Key.FullId] = selection.Value;
        var log = new JArray();
        foreach (var (message, arguments) in overnightLog)
        {
            var saved = new JArray();
            foreach (var value in arguments)
                saved.Add(value is TextRef label ? new JObject { ["resource"] = label.FullKey } :
                    new JObject { ["value"] = value == null ? JValue.CreateNull() : JToken.FromObject(value) });
            log.Add(new JObject { ["resource"] = message.FullKey, ["args"] = saved });
        }
        data["overnightLog"] = log;
        data["nightServices"] = choices;
        data["serviceSettlementDay"] = serviceSettlementDay;
        data["insuranceQuote"] = insuranceQuote;
        data["vandalism"] = Vandalized; data["lastVandalism"]=lastVandalism; data["criminalNextNight"]=criminalNextNight;
        data["powerOn"] = paidPower;
        data["uninsuredNights"] = UninsuredNights;
    }
    private void ReadNightServices(JObject data)
    {
        ReadStorefront(data);
        overnightLog.Clear();
        if (data["overnightLog"] is JArray log)
        {
            foreach (var entry in log)
            {
                var saved = (JArray)entry["args"];
                var values = new object[saved.Count];
                for (int i = 0; i < values.Length; i++)
                    values[i] = saved[i]["resource"] is JValue key ? Texts.Bind((string)key) : saved[i]["value"].ToObject<object>();
                overnightLog.Add((Texts.Bind((string)entry["resource"]), values));
            }
        }
        nightSelection.Clear();
        if (data["nightServices"] is JObject choices)
            foreach (var entry in choices.Properties()) nightSelection.Add(ResourceId.Parse(entry.Name), (bool)entry.Value);
        serviceSettlementDay = data.Value<int>("serviceSettlementDay");
        insuranceQuote = data.Value<long?>("insuranceQuote");
        Vandalized=data.Value<bool>("vandalism"); lastVandalism=data.Value<int>("lastVandalism"); criminalNextNight=data.Value<int>("criminalNextNight");
        paidPower = data.Value<bool>("powerOn");
        UninsuredNights = Math.Max(0, data.Value<int>("uninsuredNights"));
    }
    private static readonly ResourceId HazardousWaste = new("ps", "category", "hazardous_waste_tag");
    private static readonly ResourceId RetainedWaste = new("ps", "category", "retained_in_trash");
    internal static void RegisterNightServices(RegistrationPlan plan)
    {
        RegisterReferrals(plan);
        UndergroundExchange.Configure(plan);
        plan.OnRegister(BuiltInFlows.Categories, w =>
        {
            w.RegisterCategory(StockSeizureRules.Eligible.Id).ShowInTooltip = false;
            w.RegisterCategory(HazardousWaste.Id).ShowInTooltip = false;
            w.RegisterCategory(RetainedWaste.Id).ShowInTooltip = false;
        });
        plan.OnRegister(BuiltInFlows.NightServices, w =>
        {
            void Add(string id, Func<ShopSession,long> cost, Action<ShopSession,bool> apply, bool standard = false, Func<ShopSession,bool> entitled = null, Func<ShopSession,bool> eligible = null)
            {
                var key = new ResourceId("ps", "store_service", id);
                w.Register(new NightServiceDefinition(key, w.Texts.Bind(key, "name"), cost, apply,
                    shop => (eligible?.Invoke(shop) ?? true) && (standard || shop.IsServiceUnlocked(key) || entitled?.Invoke(shop) == true), standard));
            }
            var power = new ResourceId("ps", "store_service", "power");
            var powered = w.Texts.Bind(power, "on");
            var unpowered = w.Texts.Bind(power, "off");
            Add("power", s => s.Market?.GridPowerInterrupted == true || s.GridTier > 0 ? 0 : s.UsesOpeningPrices ? 5 + (s.Difficulty?.InitialPowerBonus ?? 0) : (5 + s.Day / 10) * (s.Difficulty?.PowerMultiplier ?? 1),
                (s, on) => { s.paidPower = on; s.AddNightReportLine(s.PowerOn ? powered : unpowered); }, true, eligible: s => !s.UsesLocalPower);
            var seizureRules = new StockSeizureRules(w.Categories);
            w.OnShopCreated(shop => shop.Set<IShopSeizureRules>(seizureRules));
            w.OnShopCreated(shop => shop.Set<IShopElectricityAccount>(new ConverterBill(shop)));
            var converter = new ResourceId("ps", "store_service", "current_converter");
            var serviceTexts = w.Texts.ForSource(converter.Source);
            RegisterNightReportText(serviceTexts, converter);
            DialogueText lastNight = serviceTexts.Bind(converter, "last_night");
            DialogueText daytime = serviceTexts.Bind(converter, "daytime");
            DialogueText overdue = serviceTexts.Bind(converter, "past_due");
            DialogueText cutOff = serviceTexts.Bind(converter, "cut_off");
            var arrears = serviceTexts.Bind(converter, "arrears");
            var settled = serviceTexts.Bind(converter, "settled");
            w.Register(new NightServiceDefinition(converter, serviceTexts.Bind(converter, "name", "Current converter electricity"),
                s => s.Get<IShopElectricityAccount>().AmountDue, (s, _) =>
                {
                    var account = s.Get<IShopElectricityAccount>();
                    if (account.Suspended) s.AddNightReportLine(arrears, account.OverdueCredits);
                    else s.AddNightReportLine(settled);
                },
                s => s.TryGet<IShopElectricityAccount>(out var account) && (account.DayUnits > 0 || account.NightUnits > 0 || account.AmountDue > 0),
                selectedByDefault: true)
            {
                AllowArrears = true,
                SettleAccount = (s, paid) => s.Get<IShopElectricityAccount>().Settle(paid),
                DescribeBill = (s, paying, row) =>
                {
                    var account = s.Get<IShopElectricityAccount>();
                    row(lastNight, account.NightUnits + " kJ");
                    row(daytime, account.DayUnits + " kJ");
                    if (account.Suspended) row(overdue, account.OverdueCredits.ToString());
                    if (!paying && account.AmountDue > 0) row(cutOff, "");
                }
            });
            var janitorial = new ResourceId("ps", "store_service", "janitorial");
            var cleaned = w.Texts.Bind(janitorial, "cleaned");
            var neglected = w.Texts.Bind(janitorial, "neglected");
            var tidy = w.Texts.Bind(janitorial, "tidy");
            var someWaste = w.Texts.Bind(janitorial, "some_waste");
            var muchWaste = w.Texts.Bind(janitorial, "much_waste");
            var extremeWaste = w.Texts.Bind(janitorial, "extreme_waste");
            bool Membership(ShopSession s) => s.Player.Properties.Get(ShopPlayerProperties.JanitorialMembership);
            long JanitorialCost(ShopSession s)
            {
                bool member = Membership(s);
                long fee = s.Vandalized ? member ? 30 + s.Day/5 : 75 + s.Day/10 :
                    member ? 0 : 3 + s.Day/10 + (s.UsesOpeningPrices ? s.Difficulty?.InitialJanitorialBonus ?? 0 : 0);
                return fee * Math.Max(0L,100L+s.Player.Properties.GetOrDefault(ShopReputationProperties.JanitorialSurcharge))/100;
            }
            Add("janitorial", JanitorialCost, (s,on) =>
            {
                if (on)
                {
                    if (s.Vandalized)
                    {
                        s.Vandalized=false; s.lastVandalism=s.Day;
                        s.AddNightReportLine(s.Texts.Bind(janitorial,"graffiti_cleaned"));
                    }
                    var trash = s.GetGrid(ShopArea.Trash);
                    var deliveries = s.Get<UndergroundExchange>().Settle(s, trash);
                    foreach (var placement in trash.Placed.ToArray())
                    {
                        var item = placement.Item;
                        if (item.Categories.Contains(HazardousWaste) || item.Categories.Contains(RetainedWaste)) continue;
                        if (trash.Export(item)) item.Destroy();
                    }
                    if (deliveries != null) s.RestoreItems(deliveries, ShopArea.Trash);
                }
                s.GarbageLevel = on ? 0 : Math.Min(10,s.GarbageLevel + 2);
                if (on) s.AddNightReportLine(cleaned);
                else s.AddNightReportLine(neglected, s.GarbageLevel switch { <= 2 => tidy, <= 5 => someWaste, <= 8 => muchWaste, _ => extremeWaste });
            }, entitled: Membership);
            Add("insurance", s => s.insuranceQuote ?? 4 + (s.Difficulty?.InitialInsuranceBonus ?? 0), (s,on) => s.insuredTonight=on,
                eligible: s => s.CanOfferInsurance);
            RegisterOptionalServices(w);
        });
    }
    private static void RegisterNightReportText(TextCatalog texts, ResourceId converter)
    {
        var en = new Dictionary<string, string>();
        var zh = new Dictionary<string, string>();
        void Line(ResourceId resource, string field, string english, string chinese)
        {
            string key = resource.LocalId + ":" + field;
            en.Add(key, english);
            zh.Add(key, chinese);
        }
        Line(converter, "last_night", "Last night's usage", "昨夜用电");
        Line(converter, "daytime", "Today's usage", "今日用电");
        Line(converter, "past_due", "Past due", "逾期欠费");
        Line(converter, "cut_off", "Unpaid: converters will be disconnected.", "未结清电费，转换器将停供。");
        Line(converter, "arrears", "Converter electricity is suspended. Outstanding balance: {0} credits.", "转换器已停供。欠费 {0} 信用点。");
        Line(converter, "settled", "The converter electricity bill is settled.", "转换器电费已结清。");
        Line(SentinelReport, "collapse_light", "Your body carries some lasting damage from the disorder. It is not dangerous yet, but it will not go away.",
            "病症已给你的身体留下永久损伤。目前还没有危险，但损伤不会消退。");
        Line(SentinelReport, "collapse_lethal", "Your body cannot take another missed injection. One more late injection will kill you.",
            "你的身体已经撑不住了。再错过一次注射就会致命。");
        texts.Register("en", en);
        texts.Register("zh", zh);
    }

    private static readonly ResourceId Insurance = new("ps", "store_service", "insurance");
    private bool UnderCartelProtection => Player.Properties.GetOrDefault(ShopPlayerProperties.CartelAccess);
    private bool CanOfferInsurance => !UnderCartelProtection && !Player.Properties.GetOrDefault(ShopReputationProperties.InsuranceRefused);
    private bool BurglaryServiceAvailable => IsServiceUnlocked(Insurance) && CanOfferInsurance;
    private bool BurglaryGrace => SkipIntro && Day < 4;
    internal bool CanArmAlarm => armedAlarm == null && BurglaryServiceAvailable && !BurglaryGrace;
    internal bool NeedsBurglaryWatch => !insuredTonight && !Player.Properties.GetOrDefault(ShopPlayerProperties.Alert) &&
        !Player.Properties.GetOrDefault(ShopReputationProperties.BurglaryExemption);

    private void ResolveInsurance(bool paid)
    {
        var alarm = armedAlarm;
        armedAlarm = null;
        if (!BurglaryServiceAvailable) return;
        var coverage=Texts.Bind(Insurance,"paid");
        var uninsured=Texts.Bind(Insurance,"unpaid");
        var burglary=Texts.Bind(Insurance,"burglary");
        if (BurglaryGrace) { AddNightReportLine(Texts.Bind(Insurance,"grace"),4-Day); return; }
        if (alarm?.Owner?.Lifecycle==ItemLifecycle.Alive) alarm.Transmit(this);
        if (Player.Properties.TryGet(ShopPlayerProperties.Alert, out bool alert) && alert) return;
        UninsuredNights = paid ? 0 : (int)Math.Min(int.MaxValue, (long)UninsuredNights + 1);
        if (paid)
        {
            AddNightReportLine(coverage);
            if (GameplayRandom.Current.Next(100) >= 6) return;
        }
        else
        {
            AddNightReportLine(uninsured, UninsuredNights);
            long chance = 33L + 5L * UninsuredNights + Player.Properties.GetOrDefault(ShopReputationProperties.BurglaryChanceAdjustment);
            if (Player.Properties.GetOrDefault(ShopReputationProperties.BurglaryExemption) || GameplayRandom.Current.Next(100) >= chance) return;
        }
        if (!paid && alarm != null && GameplayRandom.Current.Next(100) <= preventionRate)
        { AddNightReportLine(Texts.Bind(Insurance,"stopped")); return; }
        if (alarm != null) burglary=Texts.Bind(Insurance,"alarm_failed");
        var eligible = SeizableItems();
        if (eligible.Count == 0) return;
        var target = eligible[GameplayRandom.Current.Next(eligible.Count)];
        AddNightReportLine(paid ? Texts.Bind(Insurance,"insured_loss") : burglary, target.DisplayName);
        if (!paid) target.Destroy();
    }

    internal List<IGameItem> Collateral(long target)
    {
        var priced = SeizableItems().Select(item =>
        {
            long value = Trading.TradeValue.Of(item);
            return (Item:item, Value:Market?.Value(item,value) ?? value);
        }).Where(p => p.Value > 0).OrderByDescending(p => p.Value).ToList();
        if (priced.Sum(p => (decimal)p.Value) < target) return null;
        var result = new List<IGameItem>();
        long due = target;
        IGameItem smallestExcess = null;
        foreach (var entry in priced)
        {
            if (entry.Value <= due)
            {
                result.Add(entry.Item);
                due -= entry.Value;
            }
            else smallestExcess = entry.Item;
        }
        if ((target - due) * 1.25m < target && smallestExcess != null) result.Add(smallestExcess);
        return result;
    }

    internal void RepossessCollateral()
    {
        var items = Collateral(Lease.MortgagePayment);
        if (items == null) { FinishRun(ShopLease.Repossessed); return; }
        string names = string.Join("\n",items.Select(i => i.DisplayName));
        var id = new ResourceId("ps","customer","loan_shark");
        IssueDocument(IssuedDocuments.GeneralSlip,Texts.ForSource(id.Source).Bind(id,"receipt","Repo Slip").Value,names,i => i.Get<ISlipText>().Body=names);
        foreach (var item in items) item.Destroy();
        Lease.DeferMortgage(Day);
    }

    private List<IGameItem> SeizableItems()
    {
        var candidates = new List<IGameItem>();
        if (!TryGet<IShopSeizureRules>(out var rules)) return candidates;
        foreach (var item in InsuredStock()) Gather(item);
        foreach (var slot in ReturnSlots)
            if (Player.Carry[slot] is { } held && !IsCustomerStock(held)) Gather(held);
        return candidates;

        void Gather(IGameItem item)
        {
            if (item.Storage is ILockableStorage { IsLocked: true } ||
                item.TryGet<Machines.IModuleFastening>(out var module) && module.Stuck) return;
            switch (rules.Classify(item))
            {
                case SeizureDisposition.Take:
                    candidates.Add(item);
                    break;
                case SeizureDisposition.SearchContents when item.Components.Contents is { } contents:
                    foreach (var child in contents.ContainedItems)
                        if (child.ImmediateHolder() is not IItemExportPolicy access || access.CanExportItem(child))
                            Gather(child);
                    break;
            }
        }
    }
}
