using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Shop;

/// <summary>Raised once when generating regular visitors. Effects bind for the lifetime of their owner.</summary>
public sealed class RegularVisitorAttendance
{
    public Player Player { get; }
    public int Count { get; set; }
    public int OutingPenalty { get; set; }
    internal RegularVisitorAttendance(Player player, int count, int outingPenalty)
    {
        Player = player;
        player.Get<PlayerProperties>().TryGet(ShopPlayerProperties.VisitorAdjustment, out int adjustment);
        player.Get<PlayerProperties>().TryGet(ShopPlayerProperties.WaiveOutingPenalty, out bool waived);
        Count = (int)System.Math.Clamp((long)count + adjustment, int.MinValue, int.MaxValue);
        OutingPenalty = waived ? 0 : outingPenalty;
    }
}
