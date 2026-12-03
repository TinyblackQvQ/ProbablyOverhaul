using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

public interface IExpandableStorageBay : IItemStorageAccess
{
    int CurrentPage { get; }
    SlotGrid PageRegion(int index);
    int PageCount { get; }
    int MaximumPages { get; }
    string PageName(int index);
    void RenamePage(int index,string name);
    bool TryExpand(IGameItem kit);
}
