using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

/// <summary>Optional admission policy for placement previews before an item leaves its holder.</summary>
public interface IStorageInputFilter
{
    bool AcceptsInput(IGameItem item);
}
