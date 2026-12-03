using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using System;

namespace ProbablyOverhaul.Shop;

/// <summary>A changing base sprite can also implement IRenderState to refresh currently displayed icons.</summary>
public interface IItemSpriteVariant : IItemComponent { ShopSpriteReference Art { get; } }

/// <summary>A shared art reference resolved by the shop host when the definition first appears.</summary>
public sealed class ShopSpriteReference : ISharableComponent
{
    public ResourceId Id { get; }
    public ShopSpriteReference(ResourceId id) => Id = id.Kind == "sprite" ? id : throw new ArgumentException("Expected a sprite ID.", nameof(id));
    internal ShopSpriteReference(string atlas, string spriteName) : this(new ResourceId("ps", "sprite", (atlas ?? "portraits") + "/" + spriteName)) { }
    public void Bind(ItemDefinition definition) => definition.Extend(builder => builder.Add<ShopSpriteReference>(this));
}
