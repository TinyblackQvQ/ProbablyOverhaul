using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Upgrades;

namespace ProbablyOverhaul.Shop;

/// <summary>Bonus chance to draw a second independent item on a successful search while carried.</summary>
public interface IScavengingScanner : IItemComponent
{
    int ExtraDropPercent { get; }
}

internal sealed class ScavengingScannerDefinition : ItemDefinition, IDeclaresSharedComponents
{
    internal static readonly ResourceId UpgradeId = ResourceId.Parse("ps::upgrade/scavenging_scanner");
    private static readonly ShopSpriteReference Art = new("Items/items_amenities", "metal_scanner");
    private static readonly ShapeGrid Shape = ShapeGrid.Rectangle(4, 3);
    private readonly TextRef upgradeText, chanceText;

    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, writer => writer.Register(new ScavengingScannerDefinition(writer)));
        plan.OnPostRegister(BuiltInFlows.OutsideDestinations, writer =>
        {
            if (!writer.TryGet(OutingEvents.Dump, out var route) || route is not Scavenging.IScavengingToolDrops dump) return;
            writer.Edit(dump.ToolDrops).RegAfter((ref FunctionCall<Scavenging.SearchFind, ValueTuple> call) =>
            {
                var find = call.Arguments;
                foreach (var item in find.Shop.Get<ShopTravel>().OutingItems())
                {
                    if (!item.TryGet<IScavengingScanner>(out var scanner)) continue;
                    int chance = scanner.ExtraDropPercent;
                    if (chance <= 0) continue;
                    if (find.Random.NextDouble() * 100 < chance) find.RollItem();
                    break;
                }
            }, 400);
        });
    }

    internal ScavengingScannerDefinition(ItemWriter writer) : base(StockItem.Item("metal_scanner"))
    {
        DefaultName = "Metal Scanner";
        DefaultUnitValue = 250;
        AddCategory(writer.Categories.Get(StockItem.Category("tool")));
        AddCategory(writer.Categories.Get(StockItem.Category("protected_property")));
        var texts = writer.Texts.ForSource(Id.Source);
        upgradeText = texts.Bind(Id, "upgrade_hint", "Upgrade with electronic components.");
        chanceText = texts.Bind(Id, "extra_drop_chance", "Extra loot chance: {0}%");
    }

    public void DeclareComponents(SharedItemComponents components)
    {
        var upgrade = new UpgradeDefinition(UpgradeId, (rule, scanner, materials) =>
            materials?.Length == 1 && rule.Matches(materials[0]) && scanner.Get<ScavengingScanner>().Upgrade(materials[0]),
            scanner => scanner.Get<IScavengingScanner>().ExtraDropPercent < 100);
        upgrade.UseItems.Add(StockItem.Item("common_electronic"));
        components.Add<IUpgradable>(new Upgradable(components, upgrade));
    }

    protected override void AssembleComponents(ItemBuilder builder)
    {
        var scanner = new ScavengingScanner(upgradeText, chanceText);
        builder.Add<IItemShape>(new ItemShape(Shape));
        builder.Add<ShopSpriteReference>(Art);
        builder.Add<ScavengingScanner>(scanner);
        builder.Add<IScavengingScanner>(scanner);
        builder.Add<IItemDropTarget>(scanner);
        builder.Add<IItemUnitValue>(scanner);
    }
}

internal sealed class ScavengingScanner : ItemComponent, IScavengingScanner, IItemUnitValue, IItemStateComponent,
    IItemDropTarget, IItemInfoProvider
{
    public ItemDropHandlers OnDropItem { get; }
    private readonly TextRef hint, chance;
    private int upgrades;
    private string lastTemplate;
    private ItemInfoEntry reading;
    public int ExtraDropPercent => 15 + 5 * upgrades;
    public long UnitValue => checked(Owner.Definition.DefaultUnitValue + 15L * upgrades);
    internal ScavengingScanner(TextRef hint, TextRef chance)
    {
        this.hint = hint;
        this.chance = chance;
        OnDropItem = new ItemDropHandlers(this, TryDrop, AcceptsDrop);
    }

    public bool AcceptsDrop(IGameItem item)
    {
        return upgrades < 17 && Owner.Get<IUpgradable>().CanUpgrade(Owner,ScavengingScannerDefinition.UpgradeId,item);
    }

    public bool TryDrop(IGameItem item) =>
        Owner.Get<IUpgradable>().TryUpgrade(Owner, ScavengingScannerDefinition.UpgradeId, new[] { item });

    internal bool Upgrade(IGameItem material)
    {
        if (upgrades >= 17 || material == Owner || material?.Lifecycle != ItemLifecycle.Alive) return false;
        upgrades++;
        lastTemplate = null;
        MarkDataChanged();
        UpgradeMaterial.Consume(material);
        ItemSound.Play(Owner,GameAudio.Ratchet);
        return true;
    }

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (upgrades < 17) output.Add(new ItemInfoEntry(hint.Value));
        var template = chance.Value;
        if (!ReferenceEquals(template, lastTemplate))
        {
            reading = new ItemInfoEntry(chance.Format(ExtraDropPercent));
            lastTemplate = template;
        }
        output.Add(reading);
    }

    public string StateKey => "ps::component/scavenging_scanner";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["upgrades"] = upgrades };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["upgrades"]?.Type != JTokenType.Integer || data.Value<long>("upgrades") is < 0 or > 17)
            throw new ArgumentException("Invalid scanner upgrade count.");
        upgrades = data.Value<int>("upgrades");
        lastTemplate = null;
        MarkDataChanged();
    }
}
