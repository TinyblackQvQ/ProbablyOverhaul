using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity.Visuals;

namespace ProbablyOverhaul.Agriculture;

internal sealed class FarmArtwork : ItemComponent, IItemSpriteVariant, IRenderState
{
    private readonly Func<IGameItem, ShopSpriteReference> select;
    internal FarmArtwork(Func<IGameItem, ShopSpriteReference> select) { this.select = select; }
    public ShopSpriteReference Art { get; private set; }
    public event Action Changed;
    protected override void OnCreated()
    {
        Owner.Components.InformationChanged += Refresh;
        Refresh();
    }
    protected override void OnDestroyed() { if (Owner != null) Owner.Components.InformationChanged -= Refresh; }
    private void Refresh()
    {
        var next = select(Owner);
        if (next == Art) return;
        Art = next;
        Changed?.Invoke();
    }
    internal static void Stock(ItemDefinition item, string name, int price, string atlas, string sprite)
    {
        item.DefaultName = name;
        item.DefaultUnitValue = price;
        new ShopSpriteReference(atlas, sprite).Bind(item);
    }
}
