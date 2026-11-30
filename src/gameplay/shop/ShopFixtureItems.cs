using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

public interface IMusicCassette : IItemComponent { Resources.ResourceId Track { get; } }
public interface IShopSign : IItemComponent { ItemCategoryDefinition Advertises { get; } }

internal sealed class MusicCassette : IMusicCassette, ISharableComponent
{
    public Resources.ResourceId Track { get; }
    internal MusicCassette(string track) => Track = new Resources.ResourceId("ps", "sound", track);
}
internal sealed class ShopSign : IShopSign, ISharableComponent
{
    public ItemCategoryDefinition Advertises { get; }
    internal ShopSign(ItemCategoryDefinition category) => Advertises = category;
}
