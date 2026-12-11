using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Scavenging;

public readonly struct SearchPreview
{
    public bool FreshWound { get; }
    public int Remaining { get; }
    public bool CanSearch => !FreshWound && Remaining > 0;
    public double MinorPercent { get; }
    public double MajorPercent { get; }
    public bool RollMinor { get; }
    public bool RollMajor { get; }

    public SearchPreview(bool freshWound, int remaining, double minorPercent, double majorPercent, bool rollMinor, bool rollMajor)
    {
        FreshWound = freshWound;
        Remaining = Math.Max(0, remaining);
        MinorPercent = minorPercent;
        MajorPercent = majorPercent;
        RollMinor = rollMinor;
        RollMajor = rollMajor;
    }

    internal int RollInjury(Random random) =>
        RollMinor && random.NextDouble() * 100 < MinorPercent ? 2 :
        RollMajor && random.NextDouble() * 100 < MajorPercent ? 5 : 0;
}

/// <summary>One successful search. Use its random stream and delivery operations during this callback.</summary>
public readonly struct SearchFind
{
    public ShopSession Shop { get; }
    public Random Random { get; }
    private readonly Func<ResourceId, bool> drop;
    private readonly Action roll;
    public SearchFind(ShopSession shop, Random random, Func<ResourceId, bool> drop, Action roll)
    {
        Shop = shop ?? throw new ArgumentNullException(nameof(shop));
        Random = random ?? throw new ArgumentNullException(nameof(random));
        this.drop = drop ?? throw new ArgumentNullException(nameof(drop));
        this.roll = roll ?? throw new ArgumentNullException(nameof(roll));
    }
    public bool DropItem(ResourceId id) => drop(id);
    public void RollItem() => roll();
}

public interface IScavengingToolDrops
{
    HandlerSlot<Action<SearchFind>> ToolDrops { get; }
}

public sealed class ScavengingDestination : OutsideDestinationDefinition, IScavengingToolDrops
{
    public HandlerSlot<Func<ShopSession, SearchPreview>> Preview { get; }

    public HandlerSlot<Action<SearchFind>> ToolDrops { get; }

    internal ScavengingDestination(IItemLootTable loot, IItemRegistry items, I18n.TextCatalog texts)
        : base(OutingEvents.Dump, "dumping_ground", static _ => { }, DumpingGroundActivity.RecordDeliveries,
            discovered: static shop => shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.CanScavenge),
            carriedItemsReturned: DumpingGroundActivity.Leave)
    {
        Preview = DefineFunction<Func<ShopSession, SearchPreview>>(DescribeSearch, nameof(Preview));
        ToolDrops = DefineFunction<Action<SearchFind>>(static _ => { }, nameof(ToolDrops));
        Activity = new DumpingGroundActivity(loot, items, texts, this);
    }

    private static SearchPreview DescribeSearch(ShopSession shop)
    {
        var player = shop.Player;
        var rules = player.Get<ScavengingRisk>();
        int personal = rules.AdjustLimit.Value(shop.Day, player.Get<PlayerProperties>().Get(ScavengingRisk.Attempts));
        long used = (long?)player.Get<PlayerOuting>().VisitData["searches"] ?? 0;
        int done = player.Get<PlayerProperties>().Get(ScavengingRisk.Searches);
        bool allowed = player.Get<PlayerProperties>().Get(ShopPlayerProperties.CanScavenge) && rules.CanSearch.Value(personal);
        var site = shop.Get<ScavengingConditions>();
        long available = allowed ? (long)personal + site.ExtraAttempts.Value - used : 0;
        bool canInjure = player.TryGet<IScavengingInjuries>(out var injuries);
        double factor = canInjure ? (double)rules.RiskMultiplier.Value * (double)site.RiskMultiplier.Value : 0;
        return new SearchPreview(canInjure && injuries.Wound.Value.Fresh, (int)Math.Clamp(available, 0, int.MaxValue),
            (5d + used) * factor, (1d + used * .25) * factor, done >= 10, done >= 20);
    }
}
