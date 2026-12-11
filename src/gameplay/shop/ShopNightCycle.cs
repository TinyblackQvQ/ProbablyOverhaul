using System;

namespace ProbablyOverhaul.Shop;

public sealed class ShopNightCycle : IShopNightCycle
{
    private readonly ShopSession shop;

    public ShopNightCycle(ShopSession shop) => this.shop = shop ?? throw new ArgumentNullException(nameof(shop));

    public void ProcessNight()
    {
        var phases = shop.Get<ShopNightPhases>();
        shop.Events.Publish(new StartingShopNight(shop));
        phases.RunPhase(NightPhase.Early);
        phases.AdvanceTemperature(360);
        shop.Events.Publish(new CompletedNightPhase(shop, NightPhase.Early));
        phases.RunPhase(NightPhase.Normal);
        shop.Events.Publish(new CompletedNightPhase(shop, NightPhase.Normal));
        phases.RunPhase(NightPhase.Late);
        shop.Events.Publish(new CompletedNightPhase(shop, NightPhase.Late));
    }
}
