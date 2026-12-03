using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

public enum NightPhase { Early, Normal, Late }
public readonly struct StartingShopNight
{
    public ShopSession Shop { get; }
    internal StartingShopNight(ShopSession shop) => Shop = shop;
}
public readonly struct CompletedNightPhase
{
    public ShopSession Shop { get; }
    public NightPhase Phase { get; }
    internal CompletedNightPhase(ShopSession shop, NightPhase phase) { Shop = shop; Phase = phase; }
}

/// <summary>Frozen per catalog. Each phase receives the items owned at the start of that phase.</summary>
public sealed class ShopNightSchedule
{
    public HandlerSlot<Action<ShopSession, IReadOnlyList<IGameItem>>> Early { get; }
    public HandlerSlot<Action<ShopSession, IReadOnlyList<IGameItem>>> Normal { get; }
    public HandlerSlot<Action<ShopSession, IReadOnlyList<IGameItem>>> Late { get; }
    public HandlerSlot<Action<ShopSession, IGameItem>> NormalItem { get; }

    internal ShopNightSchedule(FunctionWriter writer)
    {
        Early = writer.DeclareFunction<Action<ShopSession, IReadOnlyList<IGameItem>>>(static (_, items) =>
        {
            NightItemProcessing.RunBeforePower(items);
            NightItemProcessing.RunEarly(items);
        }, nameof(Early));
        NormalItem = writer.DeclareFunction<Action<ShopSession, IGameItem>>(
            static (_, item) => NightItemProcessing.ProcessNormalItem(item), nameof(NormalItem));
        Normal = writer.DeclareFunction<Action<ShopSession, IReadOnlyList<IGameItem>>>((shop, items) =>
        {
            var process = NormalItem.Value;
            for (int i = 0; i < items.Count; i++) process(shop, items[i]);
        }, nameof(Normal));
        Late = writer.DeclareFunction<Action<ShopSession, IReadOnlyList<IGameItem>>>(
            static (_, items) => NightItemProcessing.RunLate(items), nameof(Late));
    }
}
