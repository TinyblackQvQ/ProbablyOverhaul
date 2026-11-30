using System;
using ProbablyOverhaul.Components;

namespace ProbablyOverhaul.Shop;

/// <summary>Artwork for one visitor. Supply an atlas for a custom sprite, or a key in the shop portrait collection.</summary>
public interface ICustomerPortrait : IComponent
{
    ShopSpriteReference Art { get; }
}

public sealed class CustomerPortrait : ICustomerPortrait
{
    public ShopSpriteReference Art { get; }
    public CustomerPortrait(ProbablyOverhaul.Resources.ResourceId sprite) => Art = new ShopSpriteReference(sprite);
    public CustomerPortrait(string spriteName, string atlas = null)
    {
        if (string.IsNullOrWhiteSpace(spriteName)) throw new ArgumentException("A portrait needs a sprite name.", nameof(spriteName));
        Art = new ShopSpriteReference(atlas, spriteName);
    }
}
