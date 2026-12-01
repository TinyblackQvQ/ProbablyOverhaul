using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Agriculture;

public interface IGeneScanner : IItemComponent
{
    bool Enabled { get; }
    void SetEnabled(bool enabled);
}

/// <summary>Other items can supply the same scanner effect to their owner.</summary>
public sealed class GeneScanner : ItemComponent, IGeneScanner, IItemContextActions, IItemStateComponent
{
    public static readonly HeldItemEffect Readout = new();
    public bool Enabled => Readout.IsActive(Owner);
    public void SetEnabled(bool enabled) => Readout.SetActive(Owner, enabled);
    internal static void Register(ItemWriter writer)
    {
        const string atlas = "Items/items_amenities";
        var on = new ShopSpriteReference(atlas, "genetic_scanner_on");
        var off = new ShopSpriteReference(atlas, "genetic_scanner");
        StockItem.Define(writer, "gene_scanner", "Gene Scanner", 500, atlas, "genetic_scanner", 2, 3, b =>
        {
            var scanner = new GeneScanner();
            b.Add<IGeneScanner>(scanner);
            b.Add<IItemContextActions>(scanner);
            var art = new FarmArtwork(_ => scanner.Enabled ? on : off);
            b.Add<IItemSpriteVariant>(art);
        }, "tool", "protected_property");
    }
    public void GetActions(IGameItem item, Player player, ICollection<ItemContextAction> actions)
    {
        bool Owned() => player.HeldItems.Contains(item);
        actions.Add(new ItemContextAction(ItemActionText.Toggle,
            () => { if (Owned()) SetEnabled(!Enabled); }, Owned));
    }
    public string StateKey => "ps::component/gene_scanner";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["enabled"] = Enabled };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["enabled"]?.Type != JTokenType.Boolean) throw new ArgumentException("Invalid scanner switch.");
        SetEnabled((bool)data["enabled"]);
    }
}
