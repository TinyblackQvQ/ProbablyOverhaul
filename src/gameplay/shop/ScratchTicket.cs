using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Shop;

public interface IScratchTicket : IItemComponent { void Generate(Random random, int luck); }

internal sealed class ScratchTicket : ItemComponent,IScratchTicket,IItemWindow,IItemUnitValue,IItemStateComponent,IItemWindowHint
{
    private readonly I18n.TextRef openHint,redeemHint;
    internal ScratchTicket(I18n.TextRef openHint,I18n.TextRef redeemHint) { this.openHint=openHint; this.redeemHint=redeemHint; }
    public ItemInfoEntry Hint => mask==7 && UnitValue>0 && Owner.Components.Possession?.Owner is Player ?
        new ItemInfoEntry(redeemHint.Value,null,Presentation.ItemHintStyle.Reward) : new ItemInfoEntry(openHint.Value,null,Presentation.ItemHintStyle.Action);
    private int[] symbols;
    private int mask, luck;
    public bool Revealed(int spot) => (mask & (1 << spot)) != 0;
    public int Symbol(int spot) => symbols[spot];
    private bool started;
    internal void StartScratching(Player player)
    {
        if (started || !player.HeldItems.Contains(Owner)) return;
        int next=checked(player.Get<PlayerProperties>().Get(WeeklyLotteryContent.Scratchers)+1);
        player.Get<PlayerProperties>().Set(WeeklyLotteryContent.Scratchers,next);
        started=true; MarkDataChanged();
    }
    public void Generate(Random random,int luck)
    {
        if (mask != 0) return;
        this.luck = luck;
        int Roll(int favoured)
        {
            double roll = random.NextDouble(), other = random.NextDouble();
            if (roll < Math.Clamp(.2*(1+luck/100d),0,1)) return favoured;
            int symbol = 1+(int)(4*other);
            return symbol >= favoured ? symbol+1 : symbol;
        }
        int one = Roll(1), two = Roll(one);
        symbols = new[] { one,two,Roll(one == 1 || two == 1 ? 1 : two) };
    }
    internal void Open(Player player)
    {
        int current = player.Get<PlayerProperties>().Get(ShopPlayerProperties.Luck);
        if (symbols == null || current > luck) Generate(GameplayRandom.Current,current);
    }
    internal void Reveal(int spot,Player player)
    {
        if ((uint)spot > 2 || Revealed(spot) || !player.HeldItems.Contains(Owner)) return;
        StartScratching(player);
        mask |= 1 << spot;
        if (mask == 7)
        {
            var properties = player.Get<PlayerProperties>();
            properties.Set(WeeklyLotteryContent.FinishedScratchers, checked(properties.Get(WeeklyLotteryContent.FinishedScratchers) + 1));
            properties.Set(WeeklyLotteryContent.ScratcherWinnings, checked(properties.Get(WeeklyLotteryContent.ScratcherWinnings) + UnitValue));
        }
        MarkDataChanged();
    }
    public long UnitValue
    {
        get
        {
            if (!started) return 20;
            for (int i=0;i<3;i++)
            {
                if (!Revealed(i)) continue;
                int matches = 0;
                for (int j=0;j<3;j++) if (Revealed(j) && symbols[i] == symbols[j]) matches++;
                if (matches == 3) return symbols[i] == 1 ? 350 : 75;
                if (matches == 2) return symbols[i] == 1 ? 30 : 10;
            }
            return 0;
        }
    }
    internal bool Redeem(Player player)
    {
        if (mask != 7 || UnitValue <= 0 || Owner?.Lifecycle != ItemLifecycle.Alive || !player.HeldItems.Contains(Owner)) return false;
        var amount = UnitValue;
        if (player.Get<IPlayerWallet>().Balance > long.MaxValue-amount) return false;
        Owner.Destroy(); player.Get<IPlayerWallet>().Add(amount); return true;
    }
    public ItemWindowContent Build(IGameItem item) => new ItemHostedWindow(new Unity.ScratchTicketWindow(this));
    public string StateKey => "ps::component/scratcher";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["symbols"] = symbols == null ? null : new JArray(symbols),
        ["mask"] = mask,["luck"] = luck,["started"] = started };
    public void ReadData(JObject data,int version)
    {
        var values = data["symbols"] is JArray row ? row.ToObject<int[]>() : null;
        int seen = data.Value<int>("mask");
        if (version != 1 || (uint)seen > 7 || values == null && seen != 0 ||
            values != null && (values.Length != 3 || Array.Exists(values,v => v < 1 || v > 5)))
            throw new ArgumentException("Invalid scratch ticket.");
        symbols = values; started=data.Value<bool>("started"); mask = seen; luck = data.Value<int>("luck"); MarkDataChanged();
    }
}
