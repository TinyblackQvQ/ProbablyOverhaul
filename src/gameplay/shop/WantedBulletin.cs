using ProbablyOverhaul.Content;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>The entries this particular document presents, in reading order.</summary>
public interface IWantedBulletin : IItemComponent
{
    IReadOnlyList<WantedNotice> Read(ShopSession shop);
}

/// <summary>A document with an explicitly authored list of notice IDs.</summary>
public sealed class WantedBulletin : ISharableComponent, IWantedBulletin
{
    private readonly ResourceId[] entries;
    public WantedBulletin(params ResourceId[] entries)
    {
        if (entries == null) throw new ArgumentNullException(nameof(entries));
        this.entries = (ResourceId[])entries.Clone();
        foreach (var id in this.entries)
            if (id.Kind != "wanted_notice") throw new ArgumentException("Expected a wanted notice ID.",nameof(entries));
    }

    public IReadOnlyList<WantedNotice> Read(ShopSession shop)
    {
        var selected = new WantedNotice[entries.Length];
        for (int i = 0; i < entries.Length; i++) selected[i] = shop.Catalog.Results.Get(BuiltInFlows.WantedNotices)[entries[i]];
        return selected;
    }

    public static ItemWindowContent Open(IGameItem item) => item.TryGet<IWantedBulletin>(out var bulletin)
        ? new ItemHostedWindow(new Unity.WantedBulletinWindow(item.DisplayName,bulletin)) : null;
}
