using System;

namespace ProbablyOverhaul.Items;

public readonly struct SlotPutRequest
{
    public IGameItem Item { get; }
    public int Index { get; }
    public int? Rotation { get; }
    /// <summary>Projected footprint for read-only previews, including a pending mirror. Commit validates the actual item.</summary>
    public ShapeGrid PreviewFootprint { get; }
    public bool AllowReplacement { get; }
    public SlotPutRequest(IGameItem item, int index, int? rotation = null, bool allowReplacement = true, ShapeGrid previewFootprint = null)
    { Item = item ?? throw new ArgumentNullException(nameof(item)); Index = index; Rotation = rotation; AllowReplacement = allowReplacement; PreviewFootprint = previewFootprint; }
}

public enum SlotPutStatus { Rejected, Accepted, InsufficientSpace }

public readonly struct SlotPutResult
{
    public SlotPutStatus Status { get; }
    public bool Accepted => Status == SlotPutStatus.Accepted;
    public string Reason { get; }
    /// <summary>Predicted occupant in a preview, actual detached item after a successful commit.</summary>
    public IGameItem ReturnedItem { get; }
    private SlotPutResult(SlotPutStatus status, string reason, IGameItem returned)
    { Status = status; Reason = reason; ReturnedItem = returned; }
    public static SlotPutResult Accept(IGameItem returned = null) => new(SlotPutStatus.Accepted, null, returned);
    public static SlotPutResult Reject(string reason) => new(SlotPutStatus.Rejected, reason, null);
    public static SlotPutResult InsufficientSpace(string reason = "no_space") => new(SlotPutStatus.InsufficientSpace, reason, null);
}

/// <summary>Optional contract of a registered storage implementation. Preview is read-only.
/// Vacating describes a local item its holder plans to remove, e.g. when checking a return position.
/// TryPut receives a detached item and rechecks current state. When AllowReplacement is false an occupied slot must reject insertion. On rejection custody stays with the caller.</summary>
public interface IItemPutReceiver : IItemStorageAccess
{
    SlotPutResult PreviewPut(SlotPutRequest request, IGameItem vacating = null);
    SlotPutResult TryPut(SlotPutRequest request);
}
