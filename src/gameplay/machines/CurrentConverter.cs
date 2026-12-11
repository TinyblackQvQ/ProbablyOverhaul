using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Machines;

/// <summary>A metered grid connection. Machines draw from IItemPower like any other source.</summary>
public interface ICurrentConverter : IItemPower
{
    bool Enabled { get; }
    decimal UnitRate { get; }
    long MeteredUnits { get; }
    int EfficiencyUpgrades { get; }
    void SetEnabled(bool enabled);
    bool TryUpgradeEfficiency(IGameItem material);
}

internal sealed class CurrentConverterDefinition : ItemDefinition, IDeclaresSharedComponents
{
    internal static readonly ResourceId Efficiency = new("ps", "upgrade", "converter_efficiency");
    private static readonly ShopSpriteReference On = new("Items/items_tool2", "current_converter"), Off = new("Items/items_tool2", "current_converter_off");
    private readonly TextRef on, off, rate, meter, upgrade, upgradeHeader, electronics, suspended, connected, nightlyCost;
    internal CurrentConverterDefinition(ItemWriter w) : base(StockItem.Item("current_converter"), ShapeGrid.Rectangle(1, 2))
    {
        DefaultName = "Current Converter";
        DefaultUnitValue = 300;
        foreach (var id in new[] { "tool", "power_source", "protected_property" }) AddCategory(w.Categories.Get(StockItem.Category(id)));
        var texts = w.Texts.ForSource(Id.Source);
        on = texts.Bind(Id, "status_on", "Converter on");
        off = texts.Bind(Id, "status_off", "Converter off");
        rate = texts.Bind(Id, "rate", "Rate: {0:0.000} credits/kJ");
        suspended = texts.Bind(Id, "suspended", "Supply suspended until the outstanding electricity bill is paid.");
        meter = texts.Bind(Id, "meter", "This billing period: {0} kJ");
        connected = texts.Bind(Id, "connected", "Connected to: {0} ({1} kJ)");
        nightlyCost = texts.Bind(Id, "nightly_cost", "Nightly cost: {0} credits");
        upgradeHeader = texts.Bind(Id, "upgrade_header", "Upgrades");
        electronics = texts.Bind(StockItem.Item("common_electronic"), "name", "Common Electronics");
        upgrade = texts.Bind(Id, "efficiency", "Efficiency ({0}): {1}/{2}");
    }

    public void DeclareComponents(SharedItemComponents components)
    {
        var efficiency = new UpgradeDefinition(Efficiency, (rule, item, materials) => materials?.Length == 1 &&
            rule.Matches(materials[0]) && item.Get<ICurrentConverter>().TryUpgradeEfficiency(materials[0]),
            item => item.Get<ICurrentConverter>().EfficiencyUpgrades < 5);
        efficiency.UseItems.Add(StockItem.Item("common_electronic"));
        components.Add<IUpgradable>(new Upgradable(components, efficiency));
        components.Add<IItemHandlingSound>(ChargingEquipment.Handling);
    }

    protected override void AssembleComponents(ItemBuilder b)
    {
        var converter = new CurrentConverter(on, off, rate, meter, upgrade, upgradeHeader, electronics, suspended, connected, nightlyCost);
        b.Add<IItemPower>(converter);
        b.Add<ICurrentConverter>(converter);
        b.Add<IPlayerItemUse>(converter);
        b.Add<IItemDropTarget>(converter);
        ShabbyItemCondition.AttachTo(b, () => converter.UnitValue);
        b.Add<IItemSpriteVariant>(new FarmArtwork(_ => converter.Enabled ? On : Off));
    }
}

internal sealed class CurrentConverter : ItemComponent, ICurrentConverter, IReservableItemPower, IPlayerItemUse, IItemDropTarget,
    IItemStateComponent, IItemInfoProvider, IItemUnitValue
{
    private static readonly ResourceId Click = new("ps", "sound", "click_vintage");
    private readonly TextRef on, off, rate, meter, upgrade, upgradeHeader, electronics, suspended, connected, nightlyCost;
    private long period, units, extraValue;
    private bool upgrading, reserving;
    public ItemDropHandlers OnDropItem { get; }
    public bool Enabled { get; private set; } = true;
    public int EfficiencyUpgrades { get; private set; }
    public long UnitValue => Owner.Definition.DefaultUnitValue + extraValue;
    private IShopElectricityAccount Account =>
        !OutingStashScope.IsPowerSuppressed(Owner) && ChargingEquipment.ShopOf(Owner)?.TryGet<IShopElectricityAccount>(out var account) == true ? account : null;
    public long MeteredUnits => Account is { } account && period != account.BillingDay ? 0 : units;
    public decimal UnitRate => RateFor(Account);
    private decimal RateFor(IShopElectricityAccount account) => (1.5m - EfficiencyUpgrades * .1m) * (account?.RateMultiplier.Value ?? 1m);
    internal CurrentConverter(TextRef on, TextRef off, TextRef rate, TextRef meter, TextRef upgrade, TextRef upgradeHeader, TextRef electronics, TextRef suspended, TextRef connected, TextRef nightlyCost)
    {
        this.on = on; this.off = off; this.rate = rate; this.meter = meter; this.upgrade = upgrade; this.suspended = suspended;
        this.upgradeHeader = upgradeHeader; this.electronics = electronics; this.connected = connected; this.nightlyCost = nightlyCost;
        OnDropItem = new ItemDropHandlers(this, Drop, AcceptsUpgrade);
    }

    public int Available
    {
        get
        {
            var account = Account;
            if (reserving || !Enabled || account == null) return 0;
            long today = account.BillingDay;
            long used = period == today ? units : 0;
            long byPeriod = Math.Max(0, long.MaxValue - used);
            return (int)Math.Min(byPeriod, account.MaxRecordableUnits(UnitRate));
        }
    }

    public bool CanSupply(int amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        var account = Account;
        return !reserving && Enabled && account != null && (period != account.BillingDay || units <= long.MaxValue - amount) &&
            account.CanRecord(amount, UnitRate);
    }
    public bool TrySupply(int amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        var account = Account;
        if (reserving || !Enabled || account == null) return false;
        if (amount > 0 && account is IReservableElectricityAccount)
        {
            using var reservation = ReserveUpTo(amount);
            if (reservation?.Amount == amount)
            {
                reservation.Commit();
                return true;
            }
        }
        long today = account.BillingDay;
        long used = period == today ? units : 0;
        if (used > long.MaxValue - amount || !account.TryRecord(amount, UnitRate)) return false;
        if (amount == 0) return true;
        period = today; units = used + amount;
        MarkDataChanged();
        return true;
    }
    public int TrySupplyUpTo(int maxAmount)
    {
        if (maxAmount < 0) throw new ArgumentOutOfRangeException(nameof(maxAmount));
        int draw = Math.Min(Available, maxAmount);
        return draw > 0 && TrySupply(draw) ? draw : 0;
    }
    public PowerReservation ReserveUpTo(int maximum)
    {
        if (maximum < 0) throw new ArgumentOutOfRangeException(nameof(maximum));
        if (reserving || !Enabled || Account is not IReservableElectricityAccount bill) return null;
        long today = bill.BillingDay, used = period == today ? units : 0;
        var entry = bill.ReserveUpTo((int)Math.Min(maximum, long.MaxValue - used), UnitRate);
        if (entry == null) return null;
        reserving = true;
        Action billChanged = null;
        return new PowerReservation(entry.Amount, commit =>
        {
            billChanged = entry.Resolve(commit);
            reserving = false;
            if (commit) { period = today; units = used + entry.Amount; }
        }, () =>
        {
            try { billChanged?.Invoke(); }
            catch (Exception accountError)
            {
                try { MarkDataChanged(); }
                catch (Exception meterError) { throw new AggregateException(accountError, meterError); }
                throw;
            }
            MarkDataChanged();
        });
    }
    public void SetEnabled(bool enabled)
    {
        if (Owner?.Lifecycle != ItemLifecycle.Alive) throw new InvalidOperationException("The converter is unavailable.");
        Owner.Runtime?.RequireMainThread();
        if (Enabled == enabled) return;
        Enabled = enabled; MarkDataChanged();
    }
    public DialogueText ActionName { get; } = ItemActionText.Toggle;
    public bool CanUse(Player player) => player != null && ReferenceEquals(Owner?.Components.Possession, player.HeldItems);
    public bool TryUse(Player player)
    {
        if (!CanUse(player)) return false;
        SetEnabled(!Enabled);
        ItemSound.Play(Owner, Click);
        return true;
    }
    private bool AcceptsUpgrade(IGameItem material)
    {
        return !upgrading && EfficiencyUpgrades < 5 &&
            Owner.Get<IUpgradable>().CanUpgrade(Owner,CurrentConverterDefinition.Efficiency,material);
    }
    private bool Drop(IGameItem material) => AcceptsUpgrade(material) &&
        Owner.Get<IUpgradable>().TryUpgrade(Owner, CurrentConverterDefinition.Efficiency, new[] { material });
    public bool TryUpgradeEfficiency(IGameItem material)
    {
        Owner.Runtime?.RequireMainThread();
        if (!AcceptsUpgrade(material)) return false;
        long value = checked(extraValue + material.UnitValue);
        _ = checked(Owner.Definition.DefaultUnitValue + value);
        upgrading = true;
        try
        {
            EfficiencyUpgrades++;
            extraValue = value;
            UpgradeMaterial.Consume(material);
            ItemSound.Play(Owner, GameAudio.Ratchet);
            return true;
        }
        finally { upgrading = false; MarkDataChanged(); }
    }

    private (decimal rate, long units, int tier, long language)? lastReading;
    private ItemInfoEntry rateLine, meterLine, upgradeLine;
    private int hostId = -1, hostVersion = -1, cellVersion = -1, hostReadAt, displayedDraw = -1;
    private decimal displayedRate = -1m;
    private string hostName;
    private ItemInfoEntry connectedLine, costLine;
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        var key = (UnitRate, MeteredUnits, EfficiencyUpgrades, rate.Revision);
        if (lastReading != key)
        {
            rateLine = new ItemInfoEntry(rate.Format(key.Item1));
            meterLine = new ItemInfoEntry(meter.Format(key.Item2));
            upgradeLine = new ItemInfoEntry(upgrade.Format(electronics.Value, key.Item3, 5), upgradeHeader.Value);
            if (lastReading?.language != key.Item4) connectedLine = default;
            lastReading = key;
        }
        output.Add(new ItemInfoEntry((Enabled ? on : off).Value));
        if (Account?.Suspended == true) output.Add(new ItemInfoEntry(suspended.Value));
        output.Add(rateLine);
        var holder = Owner.ImmediateHolder();
        var host = (holder as IItemOwnedComponent)?.Owner ?? holder as IGameItem;
        if (host?.TryGet<IMachinePowerDraw>(out var machine) == true)
        {
            int now = Environment.TickCount;
            int version = host.Components.InformationVersion;
            int itemVersion = Owner.Components.InformationVersion;
            if (connectedLine.Text == null || hostId != host.InstanceId || hostVersion != version || cellVersion != itemVersion ||
                displayedRate != key.Item1 || unchecked((uint)(now - hostReadAt)) >= 1000)
            {
                int draw = machine.PowerDraw;
                string name = host.DisplayName;
                if (connectedLine.Text == null || displayedDraw != draw || hostName != name || displayedRate != key.Item1)
                {
                    connectedLine = new ItemInfoEntry(connected.Format(name, draw));
                    long estimatedCost;
                    if (draw <= 0 || key.Item1 <= 0m) estimatedCost = 0L;
                    else if (key.Item1 > long.MaxValue / (decimal)draw) estimatedCost = long.MaxValue;
                    else
                    {
                        decimal ceiled = Math.Ceiling(draw * key.Item1);
                        estimatedCost = ceiled >= long.MaxValue ? long.MaxValue : (long)ceiled;
                    }
                    costLine = new ItemInfoEntry(nightlyCost.Format(estimatedCost));
                }
                displayedDraw = draw;
                displayedRate = key.Item1;
                hostName = name;
                hostId = host.InstanceId;
                hostVersion = version;
                cellVersion = itemVersion;
                hostReadAt = now;
            }
            output.Add(connectedLine);
            output.Add(costLine);
        }
        output.Add(meterLine); output.Add(upgradeLine);
    }
    public string StateKey => "ps::component/current_converter";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["enabled"] = Enabled, ["upgrades"] = EfficiencyUpgrades,
        ["addedValue"] = extraValue, ["period"] = period, ["units"] = units };
    public void ReadData(JObject data, int version)
    {
        if (reserving) throw new InvalidOperationException("Cannot restore a converter with an outstanding draw.");
        if (version != 1 || data?["enabled"]?.Type != JTokenType.Boolean || data["upgrades"]?.Type != JTokenType.Integer ||
            data["addedValue"]?.Type != JTokenType.Integer || data["period"]?.Type != JTokenType.Integer || data["units"]?.Type != JTokenType.Integer)
            throw new ArgumentException("Invalid converter state.");
        long tier = (long)data["upgrades"], value = (long)data["addedValue"], savedDay = (long)data["period"], drawn = (long)data["units"];
        if (tier is < 0 or > 5 || value < 0 || value > long.MaxValue - Owner.Definition.DefaultUnitValue || savedDay < 0 || drawn < 0)
            throw new ArgumentException("Invalid converter meter or upgrades.");
        Enabled = (bool)data["enabled"]; EfficiencyUpgrades = (int)tier; extraValue = value; period = savedDay; units = drawn;
        MarkDataChanged();
    }
}
