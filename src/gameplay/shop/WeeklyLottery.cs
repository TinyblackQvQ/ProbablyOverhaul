using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;

namespace ProbablyOverhaul.Shop;

/// <summary>Optional world calendar service shared by participating stores.</summary>
public interface IWeeklyLotteryCalendar { IWorldLottery Lottery { get; } }

public interface IWorldLottery
{
    long WinningNumbers { get; }
    void Attach(ShopSession shop);
    void Detach(ShopSession shop);
    void Issue(ILotteryTicket ticket, int luck, Random random);
    bool Draw(ShopSession shop);
}

public sealed partial class WorldMarketCalendar : IWeeklyLotteryCalendar
{
    IWorldLottery IWeeklyLotteryCalendar.Lottery => Lottery;
    public WeeklyLottery Lottery { get; } = new();
}

/// <summary>Issues unique six-number entries for the current edition. All stores in the world share one draw.</summary>
public sealed class WeeklyLottery : IWorldLottery
{
    private readonly HashSet<long> issued = new();
    private readonly List<ShopSession> shops = new();
    public int Edition { get; private set; } = 1405;
    public long WinningNumbers { get; private set; }
    private int lastDrawDay;
    public void Attach(ShopSession shop) => shops.Add(shop);
    public void Detach(ShopSession shop) => shops.Remove(shop);

    private const int PossibleEntries = 13983816;
    private const int MaxExtraDraws = 64;
    private const int ScoreComparisonBudget = 65536;
    private long nextUnused = 63;
    private static long Roll(Random random)
    {
        // Floyd's sample without replacement takes six draws even with a deterministic random source.
        long numbers = 0;
        for (int maximum = 43; maximum < 49; maximum++)
        {
            long candidate = 1L << random.Next(maximum + 1);
            numbers |= (numbers & candidate) == 0 ? candidate : 1L << maximum;
        }
        return numbers;
    }
    private long Reserve(Random random)
    {
        if (issued.Count == PossibleEntries) throw new InvalidOperationException("All numbers for this edition have been issued.");
        for (int attempt = 0; attempt < 12; attempt++)
        {
            long candidate = Roll(random);
            if (issued.Add(candidate)) return candidate;
        }
        // Advance through the remaining six-bit combinations once per edition.
        while (!issued.Add(nextUnused))
        {
            long lowest = nextUnused & -nextUnused;
            long carry = nextUnused + lowest;
            nextUnused = carry | ((carry ^ nextUnused) >> 2) / lowest;
        }
        return nextUnused;
    }
    public void Issue(ILotteryTicket ticket, int luck, Random random)
    {
        if (ticket == null || random == null || ticket.Edition != 0) throw new ArgumentException("Expected an unissued ticket and a random source.");
        long numbers = Reserve(random);
        try { ticket.Issue(Edition, numbers, luck); }
        catch { issued.Remove(numbers); throw; }
    }
    public bool Draw(ShopSession closer)
    {
        if (lastDrawDay >= closer.Day || closer.Day % 7 != 5 || !shops.Exists(WeeklyLotteryContent.Unlocked)) return false;
        int luck = int.MinValue;
        var tickets = new List<ILotteryTicket>();
        var seen = new HashSet<IGameItem>(ItemReferenceComparer.Instance);
        foreach (var shop in shops)
        {
            foreach (var item in shop.OwnedItems())
                if (item.TryGet<ILotteryTicket>(out var ticket) && ticket.Edition == Edition && seen.Add(item))
                {
                    tickets.Add(ticket);
                    luck = Math.Max(luck,Math.Max(ticket.IssueLuck,shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.Luck)));
                }
        }
        var random = GameplayRandom.Current;
        var result = Roll(random);
        if (tickets.Count > 0 && tickets.Count <= ScoreComparisonBudget && luck != 0)
        {
            // The base draw always counts. Bound extra comparisons even with modded luck or a full store of tickets.
            long magnitude = Math.Abs((long)luck);
            int limit = Math.Min(MaxExtraDraws, ScoreComparisonBudget / tickets.Count);
            long comparisons = Math.Min(limit, magnitude / 100 + (random.Next(100) < magnitude % 100 ? 1 : 0));
            long Score(long candidate)
            {
                long score = 0;
                foreach (var ticket in tickets) score += Prize(ticket.Numbers,candidate);
                return score;
            }
            long best = Score(result);
            for (long i = 0; i < comparisons && (luck > 0 ? best < 1000000L * tickets.Count : best > 0); i++)
            {
                long candidate = Roll(random), score = Score(candidate);
                if (luck > 0 ? score > best : score < best) { best = score; result = candidate; }
            }
        }
        lastDrawDay = closer.Day;
        WinningNumbers = result;
        foreach (var ticket in tickets) ticket.Settle(result);
        issued.Clear(); nextUnused = 63;
        Edition++; return true;
    }
    internal static int Prize(long numbers, long draw) => Count(numbers & draw) switch
    {
        6 => 1000000, 5 => 100000, 4 => 2500, 3 => 300, 2 => 35, _ => 0
    };
    private static int Count(long bits)
    {
        int result = 0;
        while (bits != 0) { bits &= bits - 1; result++; }
        return result;
    }
    internal static bool Valid(long bits) => bits > 0 && bits < 1L << 49 && Count(bits) == 6;
    public static string Display(long numbers) => string.Join(" ",Enumerable.Range(1,49)
        .Where(n => (numbers & 1L << (n-1)) != 0).Select(n => n.ToString("D2")));
    public JObject Save() => new() { ["edition"] = Edition, ["draw"] = WinningNumbers, ["day"] = lastDrawDay, ["issued"] = new JArray(issued) };
    public void Restore(JObject data)
    {
        if (data == null) return;
        int edition = data.Value<int>("edition"), day = data.Value<int>("day");
        long draw = data.Value<long>("draw");
        if (edition < 1405 || day < 0 || (day == 0 ? draw != 0 : !Valid(draw)) || data["issued"] is not JArray rows)
            throw new ArgumentException("Invalid weekly lottery.");
        var entries = new HashSet<long>();
        foreach (var row in rows)
            if (row.Type != JTokenType.Integer || !Valid((long)row) || !entries.Add((long)row)) throw new ArgumentException("Invalid issued ticket.");
        Edition = edition; WinningNumbers = draw; lastDrawDay = day;
        issued.Clear(); issued.UnionWith(entries); nextUnused = 63;
    }
}

public interface ILotteryTicket : IItemComponent
{
    bool Expired { get; }
    int Edition { get; }
    int IssueLuck { get; }
    long Numbers { get; }
    long Result { get; }
    void Issue(int edition,long numbers,int luck);
    void Settle(long draw);
}

internal sealed class LotteryTicket : ItemComponent, ILotteryTicket, IItemUnitValue, IPlayerItemUse, IItemStateComponent, IItemInfoProvider, IItemSpriteVariant
{
    private readonly TextRef editionText;
    private readonly TextRef redeem;
    private readonly ItemCategoryDefinition category;
    internal LotteryTicket(TextRef editionText,TextRef redeem,ItemCategoryDefinition category)
    { this.editionText=editionText; this.redeem=redeem; this.category=category; }
    public int Edition { get; private set; }
    public int IssueLuck { get; private set; }
    public long Numbers { get; private set; }
    public long Result { get; private set; }
    private string printed, winning;
    private static readonly ShopSpriteReference fresh = StockItem.Art("lottery_ticket"), old = StockItem.Art("lottery_ticket", "expired");
    public ShopSpriteReference Art => Expired ? old : fresh;
    public long UnitValue => Result == 0 ? 25 : Math.Max(1,WeeklyLottery.Prize(Numbers,Result));
    public void Issue(int edition,long numbers,int luck)
    {
        if (Edition != 0 || edition < 1 || !WeeklyLottery.Valid(numbers)) throw new ArgumentException("Invalid ticket issue.");
        Edition = edition; Numbers = numbers; IssueLuck = luck; printed = WeeklyLottery.Display(numbers);
        MarkDataChanged();
    }
    public void Settle(long draw)
    {
        if (Edition == 0 || !WeeklyLottery.Valid(draw) || Result != 0) throw new ArgumentException("Invalid ticket draw.");
        Result = draw; winning = WeeklyLottery.Display(draw);
        if (UnitValue == 1) Owner.Categories.Set(category,false);
        MarkDataChanged();
    }
    public bool Expired => Result != 0 && UnitValue == 1;
    public DialogueText ActionName => redeem;
    public bool CanUse(Player p) => Result != 0 && UnitValue > 1 && p.HeldItems.Contains(Owner) && p.Get<IPlayerWallet>().Balance <= long.MaxValue - UnitValue;
    public bool TryUse(Player p)
    {
        if (!CanUse(p)) return false;
        long prize=UnitValue; Owner.Destroy(); p.Get<IPlayerWallet>().Add(prize); return true;
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (Edition == 0) return;
        output.Add(new ItemInfoEntry(printed,editionText.Format(Edition)));
        if (winning != null) output.Add(new ItemInfoEntry(winning));
        if (Owner.Components.Possession?.Owner is Player player && CanUse(player)) output.Add(new ItemInfoEntry(redeem.Value,null,Presentation.ItemHintStyle.Action));
    }
    public string StateKey => "ps::component/lottery_ticket";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["edition"]=Edition,["numbers"]=Numbers,["luck"]=IssueLuck,["result"]=Result };
    public void ReadData(JObject data,int version)
    {
        if (version!=1) throw new ArgumentException("Invalid ticket version.");
        int edition=data.Value<int>("edition"); long result=data.Value<long>("result"), numbers=data.Value<long>("numbers");
        if (edition==0 && (numbers!=0 || result!=0)) throw new ArgumentException("Invalid unissued ticket.");
        if (edition==0) return;
        Issue(edition,numbers,data.Value<int>("luck"));
        if (result!=0) Settle(result);
    }
}

internal sealed class LiquidLuckDrink : ItemComponent,IPlayerItemUse
{
    private readonly IItemFactory factory;
    internal LiquidLuckDrink(IItemFactory factory) => this.factory=factory;
    public DialogueText ActionName => ItemActionText.Consume;
    public bool CanUse(Player p) => p.HeldItems.Contains(Owner) && p.Get<PlayerProperties>().GetProperty(LotteryLuck.Days).BaseValue <= int.MaxValue-3;
    public bool TryUse(Player p)
    {
        if (!CanUse(p)) return false;
        var bottle = factory.Create(StockItem.Item("mini_bottle"));
        try
        {
            bottle.Shape.Rotation=Owner.Shape.Rotation;
            if (!Owner.TryReplaceWith(bottle))
            {
                var shop=SalvageContent.ShopHolder(Owner)?.Session;
                if (shop==null) return false;
                shop.RestoreItem(bottle);
            }
            Owner.Destroy();
            var days = p.Get<PlayerProperties>().GetProperty(LotteryLuck.Days);
            days.SetBase(checked(days.BaseValue + 3));
            return true;
        }
        finally { if (!bottle.IsHeld()) bottle.Destroy(); }
    }
}
