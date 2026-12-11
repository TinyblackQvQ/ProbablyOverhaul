using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.I18n;

namespace ProbablyOverhaul.Shop;

internal sealed class NightDebris : ItemComponent, IDebrisPile, IShopFixture, IItemStateComponent, IItemInfoProvider
{
    internal bool RequiresCrew { get; }
    private readonly TextRef progress, fixedHint;
    private int nights;
    public bool CanRelocate => false;
    private NightDebris(bool crew, TextRef progress, TextRef fixedHint)
    { RequiresCrew = crew; this.progress = progress; this.fixedHint = fixedHint; }

    internal static void Register(ItemWriter w)
    {
        var service = ShopNightServices.Service("debris_removal");
        void Define(string id, bool crew, int width, string mask)
        {
            var key = StockItem.Item(id);
            var footprint = new ShapeGrid(width, mask.Length / width, mask.Select(c => (byte)(c - '0')).ToArray());
            var progress = w.Texts.Bind(service, "progress");
            var fixedHint = w.Texts.Bind(service, "fixed");
            var definition = new ItemDefinition(key, b =>
            {
                b.Add<IItemShape>(new ItemShape(footprint));
                b.Add<ShopSpriteReference>(StockItem.Art(id));
                var pile = new NightDebris(crew, progress, fixedHint);
                b.Add<IDebrisPile>(pile); b.Add<IShopFixture>(pile); b.Add<NightDebris>(pile);
            })
            { DefaultName = "Debris pile" };
            definition.AddCategory(w.Categories.Get(StockItem.Category("protected_property")));
            w.Register(definition);
        }
        Define("debris_pile1", false, 5, "011111111111111");
        Define("debris_pile3", true, 6, "011110011111111111111111");
    }

    internal void ClearNight(ShopSession shop)
    {
        var context = new ItemLootContext(shop.ItemFactory, GameplayRandom.Current, shop.Day, shop.Get<RunOpening>().SkipIntro,
            shop.Player.Get<PlayerProperties>().Get(ShopPlayerProperties.Luck));
        void Roll(bool nonJunk, int count)
        {
            var table = shop.Catalog.Results.Get(ShopLoot.Tables)[nonJunk ? DumpingGroundLoot.NonJunk : DumpingGroundLoot.Key];
            for (int i = 0; i < count; i++)
                if (table.Roll(context) is { } item) shop.RestoreItem(item);
        }
        if (!RequiresCrew) shop.RestoreItem(shop.ItemFactory.Create(StockItem.Item("scrap_metal")));
        Roll(false, RequiresCrew ? 5 : 1);
        nights++;
        var service = ShopNightServices.Service("debris_removal");
        shop.Get<ShopNightServices>().AddNightReportLine(shop.Texts.Bind(service, RequiresCrew ? "crew" : "rest"), nights, 10);
        if (nights == 10)
        {
            Owner.Destroy(); Roll(false, 5); Roll(true, 5);
            shop.Get<ShopNightServices>().AddNightReportLine(shop.Texts.Bind(service, "cleared"));
        }
        else MarkDataChanged();
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter writer)
    {
        writer.Add(new ItemInfoEntry(nights + "/10", progress.Value));
        writer.Add(new ItemInfoEntry(fixedHint.Value));
    }
    public string StateKey => "ps::component/night_debris";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["nights"] = nights };
    public void ReadData(JObject data, int version)
    {
        nights = (int)data["nights"];
        if ((uint)nights >= 10) throw new ArgumentException("Invalid debris progress.");
    }
}

internal static class HoarderOpening
{
    internal static void PlaceHoarderPiles(this ShopSession shop)
    {
        var piles = new[] { "debris_pile1", "debris_pile2", "debris_pile3" }.Select(id => shop.ItemFactory.Create(StockItem.Item(id))).ToArray();
        int last = shop.Storage.Width - piles[2].Shape.Grid.Width;
        int firstWidth = piles[0].Shape.Grid.Width;
        var positions = new[] { 0, firstWidth + Math.Max(0, (last - firstWidth - piles[1].Shape.Grid.Width) / 2), last };
        for (int i = 0; i < piles.Length; i++)
        {
            var item = piles[i];
            if (!shop.Storage.Place(item, positions[i], shop.Storage.Height - item.Shape.Grid.Height)) shop.RestoreItem(item, ShopArea.Storage);
        }
    }
}
