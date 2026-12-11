using System;
using System.Collections.Generic;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Story;

namespace ProbablyOverhaul.Shop;

/// <summary>Notify once per visit when the food actually left on the ground reaches Serpico's target.</summary>
internal sealed class SerpicoFoodNotice : IDisposable
{
    private readonly ShopSession shop;
    private readonly ShopTravel travel;
    private readonly DialogueText message;
    private readonly List<ItemComponents> watched = new();
    private readonly Action changed;
    private readonly Action<ItemComponents> observe;
    private ShopGrid ground;
    private IDisposable pending;

    internal SerpicoFoodNotice(ShopSession shop, DialogueText message)
    {
        this.shop = shop;
        travel = shop.Get<ShopTravel>();
        this.message = message;
        changed = Changed;
        observe = Observe;
        travel.DestinationChanged += SetDestination;
        SetDestination();
    }

    private void SetDestination()
    {
        StopWatching();
        if (travel.CurrentDestination?.Id.Equals(OutingEvents.Dump) != true ||
            !DumpingGroundActivity.FoodWindowOpen(shop, shop.Player.Get<StoryFlags>()) ||
            (bool?)shop.Player.Get<PlayerOuting>().VisitData["serpicoFoodNotified"] == true) return;
        ground = travel.OutingGround;
        ground.LayoutChanged += changed;
        Changed();
    }

    private void Changed() => pending ??= shop.Player.Runtime?.NextFrame(Check);

    private void Check()
    {
        pending = null;
        UnsubscribeItems();
        long calories = DumpingGroundActivity.FoodOnGround(ground, observe);
        if (calories + shop.Player.Get<StoryFlags>().Get<int>("serpico.foodKcal") < 2000) return;
        shop.Player.Get<PlayerOuting>().VisitData["serpicoFoodNotified"] = true;
        StopWatching();
        shop.Announce(message);
    }

    private void Observe(ItemComponents item)
    {
        watched.Add(item);
        item.InformationChanged += changed;
    }

    private void UnsubscribeItems()
    {
        foreach (var item in watched) item.InformationChanged -= changed;
        watched.Clear();
    }

    private void StopWatching()
    {
        pending?.Dispose();
        pending = null;
        if (ground != null) ground.LayoutChanged -= changed;
        ground = null;
        UnsubscribeItems();
    }

    public void Dispose()
    {
        travel.DestinationChanged -= SetDestination;
        StopWatching();
    }
}
