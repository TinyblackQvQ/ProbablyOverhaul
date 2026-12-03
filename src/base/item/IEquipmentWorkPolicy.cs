using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>A holder may limit work on its direct item or on equipment inside that item.
/// A removal identifies the exact installed part through <c>removing</c>.</summary>
public interface IEquipmentWorkPolicy
{
    bool AllowsEquipmentWork(IGameItem heldItem, IGameItem equipment, IGameItem supply, IGameItem removing);
}
