using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Shop;

public static class ShopHostProperties
{
    public static readonly PlayerPropertyKey<int> StartingStorageWidth = new("ps::player_property/starting_storage_width");
    public static readonly PlayerPropertyKey<int> OutingRestNights = new("ps::player_property/outing_rest_nights");
}
