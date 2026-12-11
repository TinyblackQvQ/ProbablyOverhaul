using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public interface IAlarmTransmitter : IItemComponent
{
    ResourceId Faction { get; }
    string SignalDescription { get; }
    ModuleStats Contribution => new(0, -50, 0);
}

internal sealed class AlarmTransmitter : ItemComponent, IAlarmTransmitter, IItemContextActions, IItemStateComponent
{
    private static readonly ResourceId[] targets = { FactionRanks.Security, FactionRanks.Market, FactionRanks.Upper, FactionRanks.Revolution };
    private int selected = -1, described = -2;
    private long language;
    private string description;
    public ResourceId Faction => targets[Math.Max(0, selected)];
    private readonly I18n.TextRef initial, security, hint;
    private readonly I18n.TextRef[] choices;
    private AlarmTransmitter(I18n.TextRef initial, I18n.TextRef security, I18n.TextRef[] choices, I18n.TextRef hint)
    { this.initial = initial; this.security = security; this.choices = choices; this.hint = hint; }
    public string SignalDescription => Describe();
    private string Describe()
    {
        if (described != selected || language != initial.Revision)
        {
            description = selected < 0 ? initial.Format(security.Value) : choices[selected].Value + "\n" + hint.Value;
            described = selected;
            language = initial.Revision;
        }
        return description;
    }
    public void GetActions(IGameItem item, Player player, ICollection<ItemContextAction> actions)
    {
        bool Held() => player.HeldItems.Contains(item);
        actions.Add(new ItemContextAction(ItemActionText.Toggle, () =>
        {
            if (!Held()) return;
            selected = (Math.Max(0, selected) + 1) % targets.Length; MarkDataChanged();
        }, Held));
    }
    public string StateKey => "ps::component/alarm_transmitter";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["faction"] = Faction.FullId, ["switched"] = selected >= 0 };
    public void ReadData(JObject data, int version)
    {
        selected = Array.IndexOf(targets, ResourceId.Parse((string)data["faction"]));
        if (selected < 0) throw new ArgumentException("Unknown transmitter faction.");
        if (selected == 0 && (bool?)data["switched"] == false) selected = -1;
    }
    internal static void Register(ItemWriter w)
    {
        var id = StockItem.Item("alarm_module_transmitter");
        var initial = w.Texts.Bind(id,"description");
        var hint = w.Texts.Bind(id,"repeat_hint");
        var security = w.Texts.Bind(FactionRanks.Security,"name");
        var choices = Array.ConvertAll(new[] { "security", "black_market", "upper", "revolution" }, key => w.Texts.Bind(id, key));
        var definition = StockItem.Define(w, id.Id, "Alarm transmitter", 100, StockItem.Art(id.Id), 1, 4, b =>
        {
            var transmitter = new AlarmTransmitter(initial, security, choices, hint);
            b.Add<IAlarmTransmitter>(transmitter); b.Add<IItemContextActions>(transmitter);
        }, "module");
        definition.WithModuleEffect(w, 1);
        definition.DescriptionSource = item => item.Get<IAlarmTransmitter>().SignalDescription;
    }
}

internal sealed class SecurityAlarm : Workstation, IMachinePowerDraw, IEarlyItemProcessor, ISocketStorage, IItemInfoProvider, IRechargeableMachine
{
    private static readonly SlotGrid modules = new(1, 7, 5);
    private static readonly ResourceId note = StockItem.Item("postit");
    private readonly I18n.TextRef chance;
    private SecurityAlarm(WorkstationDefinition d, ItemBuilder b, I18n.TextRef chance)
        : base(d, b.Factory, 37, Accepts, null, new[] { modules }, true) => this.chance = chance;
    private static bool Accepts(IGameItem i, int index) => index switch
    {
        0 => i.TryGet<IItemPower>(out _),
        36 => i.Definition.Id.Equals(note),
        _ => i.TryGet<IMachineModule>(out _) || i.TryGet<IAlarmTransmitter>(out _)
    };
    public bool IsSocketSlot(int index) => !modules.ContainsIndex(index);
    protected override bool CanExport(int index, string side) => base.CanExport(index, side) && (!modules.ContainsIndex(index) || CanRemoveInstalledModule(index));
    protected override bool IsBatterySocket(int index) => index == 0;
    public void Recharge(int amount) => PowerCharging.ChargeBattery(GetSlot(0).Item, amount);
    public int PowerDraw => ReadSettings().Cost;
    private (int Cost, int Chance, bool Transmits) ReadSettings()
    {
        ModuleStats stats = default;
        bool transmits = false;
        foreach (var p in Slots.Contents)
        {
            if (!modules.ContainsIndex(p.MainIndex)) continue;
            if (p.Item.TryGet<IMachineModule>(out var generic)) stats += generic.Contribution;
            if (p.Item.TryGet<IAlarmTransmitter>(out var transmitter))
            {
                transmits = true;
                if (generic == null) stats += transmitter.Contribution;
            }
        }
        return ((int)Math.Clamp(4L - 4L * stats.Efficiency / 100, 0, int.MaxValue), (int)Math.Clamp(50L + stats.Performance, 0, int.MaxValue), transmits);
    }
    private bool Armed => GetSlot(0).Item?.TryGet<IItemPower>(out var power) == true && power.CanSupply(ReadSettings().Cost);
    public void ProcessEarly(ItemProcessTrigger trigger)
    {
        var shop = ChargingEquipment.ShopOf(Owner);
        if (trigger != ItemProcessTrigger.Overnight || shop == null) return;
        var services = shop.Get<ShopNightServices>();
        var settings = ReadSettings();
        if (settings.Transmits ? !services.CanArmAlarmSlot : (!services.CanArmAlarm || !services.NeedsBurglaryWatch)) return;
        if (GetSlot(0).Item?.TryGet<IItemPower>(out var source) == true && source.TrySupply(settings.Cost))
            shop.Get<AlarmWatch>().ArmAlarm(this, settings.Chance);
        else shop.Get<ShopNightServices>().AddNightReportLine(shop.Texts.Bind(Owner.Definition.Id, "no_power"), settings.Cost);
        ModuleAffixes.AfterRun(Slots, modules);
    }
    internal void Transmit(ShopSession shop)
    {
        var notified = new HashSet<ResourceId>();
        foreach (var p in Slots.Contents)
            if (modules.ContainsIndex(p.MainIndex) && p.Item.TryGet<IAlarmTransmitter>(out var transmitter) && notified.Add(transmitter.Faction))
                shop.Player.Get<PlayerReputation>().ForFaction(transmitter.Faction).Change(1);
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output) => output.Add(new ItemInfoEntry(chance.Format(ReadSettings().Chance)));
    internal static void Register(ItemWriter w)
    {
        AlarmTransmitter.Register(w);
        var id = StockItem.Item("security_alarm");
        var chance = w.Texts.Bind(id, "chance");
        var idle = StockItem.Art("security_alarm"); var armed = StockItem.Art("security_alarm/armed");
        var def = new WorkstationDefinition(id, ShapeGrid.Rectangle(3, 3), (b, d) =>
        {
            var machine = new SecurityAlarm(d, b, chance);
            machine.BindModuleBay(b, modules);
            b.Add<IEarlyItemProcessor>(machine); b.Add<IMachinePowerDraw>(machine); b.Add<IItemMachine>(machine); b.Add<IWorkstationAccess>(machine);
            b.Add<ISocketStorage>(machine); b.Add<IItemContents>(machine); b.Add<IRechargeableMachine>(machine);
            b.Add<IItemSpriteVariant>(new FarmArtwork(_ => machine.Armed ? armed : idle));
            var panel = FarmPanel.Create(() => machine.Slots, () => machine,
                new FarmPanel.Section(FarmPanel.Socket(0), "power", FarmPanel.Battery, FarmPanel.Power, MachineSectionTypes.Power),
                new FarmPanel.Section(modules, "modules", sectionType: MachineSectionTypes.Modules),
                new FarmPanel.Section(FarmPanel.Socket(36), "note", FarmPanel.Note, FarmPanel.NoteIcon, MachineSectionTypes.Manual));
            b.Add<IItemInventoryPanel>(panel);
            b.Add<IMachineSectionLayout>(panel);
        })
        { DefaultName = "Security alarm", DefaultUnitValue = 150 };
        idle.Bind(def);
        foreach (var kind in new[] { "machine", "container", "standard_machine" }) def.AddCategory(w.Categories.Get(StockItem.Category(kind)));
        w.Register(def); w.SetWindowBuilder(id, ItemInventoryWindow.FromItem);
    }
}

public sealed class AlarmWatch : ProbablyOverhaul.Components.IComponent
{
    internal static void Configure(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.NightServices, writer =>
        writer.OnShopCreated(shop =>
        {
            shop.Set(new AlarmWatch());
            shop.Events.Subscribe<StartingShopNight>(_ => shop.Get<AlarmWatch>().armedAlarm = null);
        }));

    internal SecurityAlarm armedAlarm;
    internal int preventionRate { get; set; }
    internal void ArmAlarm(SecurityAlarm machine, int chance)
    {
        if (armedAlarm != null) return;
        armedAlarm = machine; preventionRate = chance;
    }
}
