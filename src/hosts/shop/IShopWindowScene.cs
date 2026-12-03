using ProbablyOverhaul.Scenes;

namespace ProbablyOverhaul.Shop;

/// <summary>A mounted shop scene provides its live session and registered window host to extensions.</summary>
public interface IShopWindowScene : IWindowScene
{
    ShopSession Session { get; }
}
