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
        player.Properties.TryGet(ShopPlayerProperties.VisitorAdjustment, out int adjustment);
        player.Properties.TryGet(ShopPlayerProperties.WaiveOutingPenalty, out bool waived);
        Count = (int)System.Math.Clamp((long)count + adjustment, int.MinValue, int.MaxValue);
        OutingPenalty = waived ? 0 : outingPenalty;
    }
}

internal static class VisitorAttendanceRules
{
    internal static int RegularVisitorCount(this ShopSession shop, int baseCount)
    {
        var request = new RegularVisitorAttendance(shop.Player, baseCount, shop.WentOutLastNight ? 1 : 0);
        shop.Runtime?.Events.Publish(request);
        return (int)System.Math.Clamp((long)request.Count - request.OutingPenalty, 0, 6);
    }
}
