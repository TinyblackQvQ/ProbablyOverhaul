using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Gameplay;

public interface IItemHandlingSound : IItemComponent
{
    ResourceId PickUp { get; }
    ResourceId PutDown { get; }
}

/// <summary>A fixed pair of handling sounds shared by items with the same material.</summary>
public sealed class ItemHandlingSound : IItemHandlingSound, ISharableComponent
{
    public ResourceId PickUp { get; }
    public ResourceId PutDown { get; }
    public ItemHandlingSound(ResourceId pickUp, ResourceId putDown) { PickUp = pickUp; PutDown = putDown; }
}

/// <summary>Sound slots for interactions with this item. Empty slots are silent.</summary>
public interface IItemInteractionSounds : IItemComponent
{
    ResourceId? Open { get; }
    ResourceId? Close { get; }
    ResourceId? Select { get; }
    ResourceId? Activate { get; }
    ResourceId? Target { get; }
    ResourceId? Toggle { get; }
    ResourceId? Examine { get; }
}

public readonly struct ItemSound
{
    public ResourceId Clip { get; }
    public ItemSound(ResourceId clip) => Clip = clip;
    public static void Play(IGameItem item, ResourceId clip) => item.Runtime?.Events.Publish(new ItemSound(clip));
}
