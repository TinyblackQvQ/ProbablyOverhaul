using ProbablyOverhaul.Items;
using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Perks;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;

namespace ProbablyOverhaul.Content;

/// <summary>The published catalogs needed to construct and restore a run and its hosts.</summary>
public interface IRunContent
{
    IItemFactory ItemFactory { get; }
    PerkRegistry Perks { get; }
    NewGameCatalog NewGame { get; }
    CategoryRegistry Categories { get; }
    ShopCatalog Shop { get; }
    StoryCatalog Stories { get; }
    SceneRegistry Scenes { get; }
}
