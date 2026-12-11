using ProbablyOverhaul.Components;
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

public sealed class NightServiceDefinition : FunctionDefinition
{
    public DialogueText Name { get; }
    public HandlerSlot<Func<ShopSession, long>> Cost { get; }
    public HandlerSlot<Func<ShopSession, bool>> Available { get; }
    public bool SelectedByDefault { get; }
    public bool Mandatory { get; set; }
    public bool EarnsNetworkFavor { get; set; }
    /// <summary>When true, positive nightly quotes are scaled by <see cref="NewGame.DifficultyDefinition.ServiceCostMultiplier"/>.</summary>
    public bool ScalesWithDifficulty { get; set; }
    private BusinessStatEvent? expenseCategory;
    public BusinessStatEvent? ExpenseCategory
    {
        get => expenseCategory;
        set { RequireEditable(); expenseCategory = value; }
    }
    /// <summary>Reserve the other selected services first. Carry this whole bill forward if the remaining credits cannot pay it.</summary>
    public bool AllowArrears { get; set; }
    public HandlerSlot<Action<ShopSession, bool, Action<DialogueText, string>>> DescribeBill { get; }
    /// <summary>Post payment or arrears to this service's account after the debit, before overnight gameplay callbacks.</summary>
    public HandlerSlot<Action<ShopSession, bool>> SettleAccount { get; }
    public HandlerSlot<Action<ShopSession, bool>> Resolve { get; }
    public NightServiceDefinition(ResourceId id, DialogueText name, Func<ShopSession,long> cost, Action<ShopSession,bool> resolve,
        Func<ShopSession,bool> available = null, bool selectedByDefault = false, Action<ShopSession, bool> settleAccount = null,
        Action<ShopSession, bool, Action<DialogueText, string>> describeBill = null) : base(id)
    {
        if (id.Kind != "store_service") throw new ArgumentException("Expected a store service.");
        Name = name ?? throw new ArgumentNullException(nameof(name));
        SelectedByDefault = selectedByDefault;
        Cost = DefineFunction<Func<ShopSession, long>>(cost ?? throw new ArgumentNullException(nameof(cost)), nameof(Cost));
        Available = DefineFunction<Func<ShopSession, bool>>(available ?? (static _ => true), nameof(Available));
        DescribeBill = DefineFunction<Action<ShopSession, bool, Action<DialogueText, string>>>(describeBill ?? (static (_, _, _) => { }), nameof(DescribeBill));
        SettleAccount = DefineFunction<Action<ShopSession, bool>>(settleAccount ?? (static (_, _) => { }), nameof(SettleAccount));
        Resolve = DefineFunction<Action<ShopSession, bool>>(resolve ?? throw new ArgumentNullException(nameof(resolve)), nameof(Resolve));
    }
}

public sealed class ShopNightServices : IHostStateComponent
{
    private static readonly ResourceId SnapshotId = new("probablystolen", "component", "night_services");
    ResourceId IHostStateComponent.StateId => SnapshotId;

    private readonly ShopSession ownerShop;
    internal ShopNightServices(ShopSession shop)
    {
        ownerShop = shop;
        var included = new ModifiableProperty<bool>(false, static (a, b) => a || b);
        included.Changed += (_, _) => NightServiceQuoteRevision++;
        IncludedGridPower = included;
    }

    private readonly Dictionary<ResourceId,bool> nightSelection = new();
    private int serviceSettlementDay;
    private static readonly ShopArea[] InsuredAreas = { ShopArea.Storage, ShopArea.Counter, ShopArea.FrontCounter, ShopArea.DisplayCase, ShopArea.Dossier, ShopArea.Trash };
    private long? insuranceQuote;
    // REV13 applies opening prices until closing the shutter recalculates the first statement.
    private bool UsesOpeningPrices => !ownerShop.ClosedForDay && serviceSettlementDay == 0;
    internal void QuoteInsuranceAtClose()
    {
        decimal assets = ownerShop.Player.Credits;
        foreach (var item in InsuredStock()) assets += Trading.TradeValue.Of(item);
        decimal premium = (decimal.Floor(assets / 400) + 3) * (ownerShop.Difficulty?.InsuranceMultiplier ?? 1);
        if (ownerShop.Player.Properties.TryGet(ShopPlayerProperties.InsurancePricePercent, out int rate)) premium *= rate / 100m;
        insuranceQuote = (long)Math.Clamp(decimal.Round(premium), 0, long.MaxValue);
    }
    private IEnumerable<IGameItem> InsuredStock()
    {
        foreach (var area in InsuredAreas)
            foreach (var placed in ownerShop.HomeGrid(area).Placed)
                if (!ownerShop.IsCustomerStock(placed.Item)) yield return placed.Item;
        foreach (var placed in ownerShop.HomeGrid(ShopArea.Facilities).Placed)
        {
            var fixture = placed.Item;
            if (ownerShop.IsCustomerStock(fixture) || fixture.Storage is ILockableStorage { IsLocked: true } ||
                fixture.Components.Contents is not { } contents) continue;
            foreach (var child in contents.ContainedItems)
                if (!ownerShop.IsCustomerStock(child) && (child.ImmediateHolder() is not IItemExportPolicy policy || policy.CanExportItem(child)))
                    yield return child;
        }
    }
    /// <summary>Include grid power without a nightly fee and maintain supply during a grid outage.</summary>
    public IModifiableProperty<bool> IncludedGridPower { get; }
    public long NightServiceBillingDay => (long)ownerShop.Day + (serviceSettlementDay == ownerShop.Day ? 1 : 0);
    public bool IsOvernightProcessing => ownerShop.IsProcessingNight || ownerShop.IsSettlingDay && serviceSettlementDay == ownerShop.Day;
    internal long NightServiceQuoteRevision { get; private set; }
    /// <summary>Signal that an open closing statement needs new prices or line items.</summary>
    public void InvalidateNightServiceQuotes()
    {
        ownerShop.RequireSessionThread();
        NightServiceQuoteRevision++;
    }
    internal bool GridBlackedOut => ownerShop.GetMarketEvents()?.GridPowerInterrupted == true && !IncludedGridPower.Value;
    private bool paidPower = true;
    internal bool UsesLocalPower => ownerShop.Player.Properties.GetOrDefault(Machines.LocalPower.OffGrid);
    public bool PowerOn => UsesLocalPower ? ownerShop.Player.HeldItems.Count(Machines.LocalPower.Supplying) > 0 :
        !GridBlackedOut && (paidPower || IncludedGridPower.Value);
    public int UninsuredNights { get; private set; }
    public bool NightServiceSelected(NightServiceDefinition service) => nightSelection.TryGetValue(service.Id,out bool value) ? value : service.SelectedByDefault;
    public bool SelectNightService(NightServiceDefinition service, bool value)
    {
        ownerShop.RequireAccess();
        if (service == null || service.Mandatory || !ownerShop.ClosedForDay || ownerShop.IsSettlingDay || serviceSettlementDay == ownerShop.Day || !ownerShop.Catalog.Results.Get(BuiltInFlows.NightServices).Contains(service) || !service.Available.Value(ownerShop)) return false;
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
        internal long Cost { get; }
        internal bool Selected { get; }
        internal bool Paid { get; set; }
        internal ServiceQuote(NightServiceDefinition service, bool selected, long cost)
        { Service = service; Selected = selected; Paid = selected; Cost = cost; }
    }
    internal List<ServiceQuote> QuoteNightServices(bool showUnselectedPrices, out decimal total)
    {
        var lines = new List<ServiceQuote>();
        total = 0;
        foreach (var service in ownerShop.Catalog.Results.Get(BuiltInFlows.NightServices))
        {
            if (!service.Available.Value(ownerShop)) continue;
            bool selected = NightServiceSelected(service);
            long cost = selected || showUnselectedPrices ? service.Cost.Value(ownerShop) : 0;
            if (cost < 0) throw new InvalidOperationException("Negative service cost: " + service.Id);
            if (service.ScalesWithDifficulty && cost > 0 && ownerShop.Difficulty?.ServiceCostMultiplier is decimal mult && mult != 1m)
                cost = Math.Max(1L, (long)decimal.Round(cost * mult, MidpointRounding.ToEven));
            if (selected && !service.AllowArrears) total += cost;
            lines.Add(new ServiceQuote(service, selected, cost));
        }
        foreach (var line in lines)
        {
            if (!line.Selected || !line.Service.AllowArrears) continue;
            line.Paid = total + line.Cost <= ownerShop.Player.Credits;
            if (line.Paid) total += line.Cost;
        }
        return lines;
    }
    internal static ResourceId Service(string id) => new("ps","store_service",id);
    internal bool insuredTonight { get; set; }
    internal bool hiredCrew { get; set; }
    internal int lastVandalism { get; set; }
    internal int criminalNextNight { get; set; }
    private long lastReactorSupply;
    public bool Vandalized { get; internal set; }
    internal void SettleServices()
    {
        if (serviceSettlementDay == ownerShop.Day) return;
        var lines = QuoteNightServices(false, out decimal total);
        insuredTonight = hiredCrew = false;
        if (total > ownerShop.Player.Credits) throw new InvalidOperationException("Insufficient funds for the selected nightly services.");
        overnightLog.Clear();
        ownerShop.Player.AddCredits(-(long)total);
        serviceSettlementDay = ownerShop.Day;

        List<Exception> failures = null;
        foreach (var line in lines)
        {
            if (line.Paid && line.Cost > 0 && line.Service.ExpenseCategory is { } category)
            {
                try { ownerShop.RecordBusiness(category, line.Cost); }
                catch (Exception ex) { (failures ??= new()).Add(new InvalidOperationException(line.Service.Id.FullId, ex)); }
            }
            if (line.Paid && line.Service.EarnsNetworkFavor && ownerShop.Difficulty?.ServiceFavorRefund is > 0m)
                ownerShop.Get<NetworkAccount>().AddNetworkFavor((long)decimal.Truncate(line.Cost * ownerShop.Difficulty.ServiceFavorRefund * ownerShop.Difficulty.WildFavorGainMultiplier));
            try { line.Service.SettleAccount.Value(ownerShop, line.Paid); }
            catch (Exception ex) { (failures ??= new()).Add(new InvalidOperationException(line.Service.Id.FullId, ex)); }
        }
        foreach (var line in lines)
        {
            try { line.Service.Resolve.Value(ownerShop, line.Paid); }
            catch (Exception ex) { (failures ??= new()).Add(new InvalidOperationException(line.Service.Id.FullId,ex)); }
        }
        if (failures != null) throw new AggregateException(failures);
    }
    JObject IHostStateComponent.SaveState(IItemFactory factory)
    {
        var data = new JObject();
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
        return data;
    }
    void IHostStateComponent.RestoreState(JObject data, IItemFactory factory)
    {
        overnightLog.Clear();
        if (data["overnightLog"] is JArray log)
        {
            foreach (var entry in log)
            {
                var saved = (JArray)entry["args"];
                var values = new object[saved.Count];
                for (int i = 0; i < values.Length; i++)
                    values[i] = saved[i]["resource"] is JValue key ? ownerShop.Texts.Bind((string)key) : saved[i]["value"].ToObject<object>();
                overnightLog.Add((ownerShop.Texts.Bind((string)entry["resource"]), values));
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
    internal static readonly ResourceId HazardousWaste = new("ps", "category", "hazardous_waste");
    private static readonly ResourceId RetainedWaste = new("ps", "category", "retained_in_trash");
    internal static FlowOrdering DefineFlow(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.NightServices, w =>
        {
            w.OnShopCreated(static shop => shop.Set(new ShopNightServices(shop)));
            w.OnShopCreated(shop =>
            {
                shop.ShutterClosing += s => s.Get<ShopNightServices>().QuoteInsuranceAtClose();
                shop.NightStarting += s => s.Get<ShopNightServices>().SettleServices();
            });
        });
        return plan.DefineDefinitions(BuiltInFlows.NightServices);
    }

    internal static void RegisterNightServices(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.OutsideDestinations, writer => writer.Edit(writer.Shop.GroundAdmission)
            .RegBefore(static (ref FunctionCall<(ShopSession Shop, IGameItem Item), bool> call) =>
            {
                if (call.Arguments.Shop.CurrentDestination?.AllowsHazardousWaste != true && call.Arguments.Item.Categories.Contains(HazardousWaste))
                    call.Return(false);
            }));
        StorefrontSecurity.Configure(plan);
        AlarmWatch.Configure(plan);
        StorefrontSecurity.RegisterReferrals(plan);
        UndergroundExchange.Configure(plan);
        plan.OnRegister(BuiltInFlows.Categories, w =>
        {
            w.RegisterCategory(StockSeizureRules.Eligible.Id).ShowInTooltip = false;
            w.RegisterCategory(HazardousWaste.Id).ShowInTooltip = false;
            w.RegisterCategory(RetainedWaste.Id).ShowInTooltip = false;
        });
        plan.OnRegister(BuiltInFlows.NightServices, w =>
        {
            void Add(string id, Func<ShopSession,long> cost, Action<ShopSession,bool> apply, bool standard = false, Func<ShopSession,bool> entitled = null, Func<ShopSession,bool> eligible = null, BusinessStatEvent? expense = null)
            {
                var key = new ResourceId("ps", "store_service", id);
                w.Register(new NightServiceDefinition(key, w.Texts.Bind(key, "name"), cost, apply,
                    shop => (eligible?.Invoke(shop) ?? true) && (standard || shop.IsServiceUnlocked(key) || entitled?.Invoke(shop) == true), standard)
                { EarnsNetworkFavor = key.Equals(Insurance), ScalesWithDifficulty = true, ExpenseCategory = expense });
            }
            var power = new ResourceId("ps", "store_service", "power");
            var powered = w.Texts.Bind(power, "on");
            var unpowered = w.Texts.Bind(power, "off");
            Add("power", s => s.GetMarketEvents()?.GridPowerInterrupted == true || s.Get<ShopNightServices>().IncludedGridPower.Value ? 0 : s.Get<ShopNightServices>().UsesOpeningPrices ? 5 + (s.Difficulty?.InitialPowerBonus ?? 0) : (5 + s.Day / 10) * (s.Difficulty?.PowerMultiplier ?? 1),
                (s, on) => { s.Get<ShopNightServices>().paidPower = on; s.Get<ShopNightServices>().AddNightReportLine(s.Get<ShopNightServices>().PowerOn ? powered : unpowered); }, true, eligible: s => !s.Get<ShopNightServices>().UsesLocalPower, expense: BusinessStatEvent.Power);
            var seizureRules = new StockSeizureRules(w.Categories);
            w.OnShopCreated(shop => shop.Set<IShopSeizureRules>(seizureRules));
            w.OnShopCreated(shop => shop.Set<IShopElectricityAccount>(new ConverterBill(shop)));
            var converter = new ResourceId("ps", "store_service", "current_converter");
            var serviceTexts = w.Texts.ForSource(converter.Source);
            DialogueText lastNight = serviceTexts.Bind(converter, "last_night");
            DialogueText daytime = serviceTexts.Bind(converter, "daytime");
            DialogueText overdue = serviceTexts.Bind(converter, "past_due");
            DialogueText cutOff = serviceTexts.Bind(converter, "cut_off");
            var arrears = serviceTexts.Bind(converter, "arrears");
            var settled = serviceTexts.Bind(converter, "settled");
            var reactorSupply = serviceTexts.Bind(converter, "reactor_supply",
                "Your reactor supplied {0} kJ of stored charge to your Current Converters.");
            DialogueText reactorOffsetRow = serviceTexts.Bind(converter, "reactor_offset", "Reactor stored charge");
            w.Register(new NightServiceDefinition(converter, serviceTexts.Bind(converter, "name", "Current converter electricity"),
                s => s.Get<IShopElectricityAccount>().PreviewEnergyOffset(Machines.LocalPower.AvailableStoredEnergy(s), out _),
                (s, _) =>
                {
                    var night = s.Get<ShopNightServices>();
                    if (night.lastReactorSupply > 0)
                    {
                        night.AddNightReportLine(reactorSupply, night.lastReactorSupply);
                        night.lastReactorSupply = 0;
                    }
                    var account = s.Get<IShopElectricityAccount>();
                    if (account.Suspended) night.AddNightReportLine(arrears, account.OverdueCredits);
                    else night.AddNightReportLine(settled);
                },
                s => s.TryGet<IShopElectricityAccount>(out var account) && (account.DayUnits > 0 || account.NightUnits > 0 || account.AmountDue > 0),
                selectedByDefault: true, settleAccount: (s, paid) =>
                {
                    var account = s.Get<IShopElectricityAccount>();
                    var night = s.Get<ShopNightServices>();
                    night.lastReactorSupply = 0;
                    long available = Machines.LocalPower.AvailableStoredEnergy(s);
                    if (available > 0)
                    {
                        account.PreviewEnergyOffset(available, out long wanted);
                        if (wanted > 0)
                        {
                            long drawn = Machines.LocalPower.DrawStoredEnergy(s, wanted);
                            if (drawn > 0) night.lastReactorSupply = account.ApplyEnergyOffset(drawn);
                        }
                    }
                    account.Settle(paid);
                },
                describeBill: (s, paying, row) =>
                {
                    var account = s.Get<IShopElectricityAccount>();
                    row(lastNight, account.NightUnits + " kJ");
                    row(daytime, account.DayUnits + " kJ");
                    long net = account.PreviewEnergyOffset(Machines.LocalPower.AvailableStoredEnergy(s), out long offset);
                    if (offset > 0) row(reactorOffsetRow, "-" + offset + " kJ");
                    if (account.Suspended) row(overdue, account.OverdueCredits.ToString());
                    if (!paying && net > 0) row(cutOff, "");
                }) { AllowArrears = true });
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
                long fee = s.Get<ShopNightServices>().Vandalized ? member ? 30 + s.Day/5 : 75 + s.Day/10 :
                    member ? 0 : 3 + s.Day/10 + (s.Get<ShopNightServices>().UsesOpeningPrices ? s.Difficulty?.InitialJanitorialBonus ?? 0 : 0);
                return fee * Math.Max(0L,100L+s.Player.Properties.GetOrDefault(ShopReputationProperties.JanitorialSurcharge))/100;
            }
            Add("janitorial", JanitorialCost, (s,on) =>
            {
                if (on)
                {
                    if (s.Get<ShopNightServices>().Vandalized)
                    {
                        s.Get<ShopNightServices>().Vandalized=false; s.Get<ShopNightServices>().lastVandalism=s.Day;
                        s.Get<ShopNightServices>().AddNightReportLine(s.Texts.Bind(janitorial,"graffiti_cleaned"));
                    }
                    var trash = s.GetGrid(ShopArea.Trash);
                    var deliveries = s.Get<UndergroundExchange>().Settle(s, trash);
                    static bool PreservedInTrash(IGameItem root)
                    {
                        if (root.Categories.Contains(HazardousWaste) || root.Categories.Contains(RetainedWaste) ||
                            root.TryGet<Manufacturing.IMultiLockKeycard>(out _))
                            return true;
                        if (root.Components.Contents?.PhysicalChildren is { } children)
                            foreach (var child in children)
                                if (PreservedInTrash(child)) return true;
                        return false;
                    }
                    foreach (var placement in trash.Placed.ToArray())
                    {
                        var item = placement.Item;
                        if (PreservedInTrash(item)) continue;
                        if (trash.Export(item)) item.Destroy();
                    }
                    if (deliveries != null) s.RestoreItems(deliveries, ShopArea.Trash);
                }
                s.GarbageLevel = on ? 0 : Math.Min(10,s.GarbageLevel + 2);
                if (on) s.Get<ShopNightServices>().AddNightReportLine(cleaned);
                else s.Get<ShopNightServices>().AddNightReportLine(neglected, s.GarbageLevel switch { <= 2 => tidy, <= 5 => someWaste, <= 8 => muchWaste, _ => extremeWaste });
            }, entitled: Membership, expense: BusinessStatEvent.Janitorial);
            Add("insurance", s => s.Get<ShopNightServices>().insuranceQuote ?? 4 + (s.Difficulty?.InitialInsuranceBonus ?? 0), (s,on) => s.Get<ShopNightServices>().insuredTonight=on,
                eligible: s => s.Get<ShopNightServices>().CanOfferInsurance, expense: BusinessStatEvent.Insurance);
            StorefrontSecurity.RegisterOptionalServices(w);
        });
    }
    private static readonly ResourceId Insurance = new("ps", "store_service", "insurance");
    internal bool UnderCartelProtection => ownerShop.Player.Properties.GetOrDefault(ShopPlayerProperties.CartelAccess);
    private bool CanOfferInsurance => !UnderCartelProtection && !ownerShop.Player.Properties.GetOrDefault(ShopReputationProperties.InsuranceRefused);
    private bool BurglaryServiceAvailable => ownerShop.IsServiceUnlocked(Insurance) && CanOfferInsurance;
    private bool BurglaryGrace => ownerShop.SkipIntro && ownerShop.Day < 4;
    private bool HiddenBurglaryGrace => ownerShop.SkipIntro && ownerShop.Day < 6;
    internal bool CanArmAlarmSlot => ownerShop.Get<AlarmWatch>().armedAlarm == null;
    internal bool CanArmAlarm => CanArmAlarmSlot && BurglaryServiceAvailable && !BurglaryGrace;
    internal bool NeedsBurglaryWatch => !insuredTonight && !ownerShop.Player.Properties.GetOrDefault(ShopPlayerProperties.Alert) &&
        !ownerShop.Player.Properties.GetOrDefault(ShopReputationProperties.BurglaryExemption);

    internal void ResolveInsurance(bool paid)
    {
        var alarm = ownerShop.Get<AlarmWatch>().armedAlarm;
        ownerShop.Get<AlarmWatch>().armedAlarm = null;
        if (alarm?.Owner?.Lifecycle == ItemLifecycle.Alive) alarm.Transmit(ownerShop);
        if (!BurglaryServiceAvailable) return;
        var coverage=ownerShop.Texts.Bind(Insurance,"paid");
        var uninsured=ownerShop.Texts.Bind(Insurance,"unpaid");
        var burglary=ownerShop.Texts.Bind(Insurance,"burglary");
        if (BurglaryGrace)
        {
            int nightsLeft = 3 - ownerShop.Day;
            if (nightsLeft <= 0) AddNightReportLine(ownerShop.Texts.Bind(Insurance, "grace_over"));
            else AddNightReportLine(ownerShop.Texts.Bind(Insurance, "grace"), nightsLeft);
            return;
        }
        if (ownerShop.Player.Properties.TryGet(ShopPlayerProperties.Alert, out bool alert) && alert) return;
        UninsuredNights = paid ? 0 : (int)Math.Min(int.MaxValue, (long)UninsuredNights + 1);
        if (paid)
        {
            AddNightReportLine(coverage);
            if (GameplayRandom.Current.Next(100) >= 6) return;
        }
        else
        {
            AddNightReportLine(uninsured, UninsuredNights);
            long chance = 33L + 5L * UninsuredNights + ownerShop.Player.Properties.GetOrDefault(ShopReputationProperties.BurglaryChanceAdjustment);
            if (HiddenBurglaryGrace || ownerShop.Player.Properties.GetOrDefault(ShopReputationProperties.BurglaryExemption) || GameplayRandom.Current.Next(100) >= chance) return;
        }
        if (!paid && alarm != null && GameplayRandom.Current.Next(100) <= ownerShop.Get<AlarmWatch>().preventionRate)
        { AddNightReportLine(ownerShop.Texts.Bind(Insurance,"stopped")); return; }
        if (alarm != null) burglary=ownerShop.Texts.Bind(Insurance,"alarm_failed");
        var eligible = SeizableItems();
        if (eligible.Count == 0) return;
        var target = eligible[GameplayRandom.Current.Next(eligible.Count)];
        AddNightReportLine(paid ? ownerShop.Texts.Bind(Insurance,"insured_loss") : burglary, target.DisplayName);
        if (!paid)
        {
            long value = ownerShop.CurrentStockValue(target);
            target.Destroy();
            ownerShop.RecordBusiness(BusinessStatEvent.Burglary, value);
        }
    }

    internal List<IGameItem> Collateral(long target)
    {
        var priced = SeizableItems().Select(item =>
        {
            long value = Trading.TradeValue.Of(item);
            return (Item:item, Value:ownerShop.GetMarketPrices()?.Value(item,value) ?? value);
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
        var items = Collateral(ownerShop.GetLease().MortgagePayment);
        if (items == null) { ownerShop.FinishRun(ShopLease.Repossessed); return; }
        string names = string.Join("\n",items.Select(i => i.DisplayName));
        var id = new ResourceId("ps","customer","loan_shark");
        ownerShop.Get<ShopDocuments>().IssueDocument(IssuedDocuments.GeneralSlip,ownerShop.Texts.ForSource(id.Source).Bind(id,"receipt","Repo Slip").Value,names);
        foreach (var item in items) item.Destroy();
        ownerShop.GetLease().DeferMortgage(ownerShop.Day);
    }

    private List<IGameItem> SeizableItems()
    {
        var candidates = new List<IGameItem>();
        if (!ownerShop.TryGet<IShopSeizureRules>(out var rules)) return candidates;
        foreach (var item in InsuredStock()) Gather(item);
        foreach (var slot in ShopSession.ReturnSlots)
            if (ownerShop.Player.Carry[slot] is { } held && !ownerShop.IsCustomerStock(held)) Gather(held);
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
