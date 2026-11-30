using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

/// <summary>Opens the item's current title and text in the shop document reader.</summary>
public sealed class ReadableDocument : ISharableComponent
{
    public static readonly ReadableDocument Note = new(Gameplay.StockItem.Document("note"));
    public ResourceId PageSet { get; }
    public System.Func<IGameItem,(string Body,string Signature)> ReadText { get; }
    public System.Func<IGameItem,string> ReadTitle { get; }
    public ReadableDocument(ResourceId pageSet, System.Func<IGameItem,(string Body,string Signature)> readText = null,
        System.Func<IGameItem,string> readTitle = null)
    {
        if (pageSet.Kind != "document") throw new System.ArgumentException("Expected a document resource.", nameof(pageSet));
        PageSet = pageSet;
        ReadText = readText;
        ReadTitle = readTitle;
    }
}
