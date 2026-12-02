using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Story.Content;

internal sealed class GeorgioGoods : ItemComponent, IItemFlavorText, IOptionalItemStateComponent
{
    private readonly IItemFlavorText ordinaryFlavor;
    private readonly TextRef storyFlavor;
    private bool disguised;

    private GeorgioGoods(IItemFlavorText ordinaryFlavor, TextRef storyFlavor)
    {
        this.ordinaryFlavor = ordinaryFlavor;
        this.storyFlavor = storyFlavor;
    }

    internal static void Register(ItemWriter writer, string stock, ResourceId visit, bool hasFlavor)
    {
        var definition = writer.Items.Get(StockItem.Item(stock));
        var name = writer.Texts.Bind(visit, "offer_name");
        var flavor = hasFlavor ? writer.Texts.Bind(visit, "offer_flavor") : null;
        var originalName = definition.NameSource;
        var originalDescription = definition.DescriptionSource;
        definition.NameSource = item => item.Get<GeorgioGoods>().disguised ? name.Value : originalName(item);
        definition.DescriptionSource = item => item.Get<GeorgioGoods>().disguised ? string.Empty : originalDescription(item);
        definition.Extend(b =>
        {
            b.TryGet<IItemFlavorText>(out var originalFlavor);
            b.Remove<IItemFlavorText>();
            var goods = new GeorgioGoods(originalFlavor, flavor);
            b.Add<GeorgioGoods>(goods);
            b.Add<IItemFlavorText>(goods);
        });
    }

    public string Text => disguised ? storyFlavor?.Value : ordinaryFlavor?.Text;
    internal void Disguise() => SetDisguised(true);
    private void SetDisguised(bool value)
    {
        if (disguised == value) return;
        disguised = value;
        MarkDataChanged();
    }

    private static readonly ResourceId State = new("ps", "component", "georgio_goods");
    public string StateKey => State.FullId;
    public int SchemaVersion => 1;
    public bool HasStoredState => disguised;
    public JObject SaveData() => new() { ["disguised"] = disguised };
    public void ResetState() => SetDisguised(false);
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["disguised"]?.Type != JTokenType.Boolean)
            throw new ArgumentException("Invalid Georgio merchandise.");
        SetDisguised((bool)data["disguised"]);
    }
}
