using System;
using System.Collections.Generic;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Presentation;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

/// <summary>A mounted counter presentation. The visit owns dialogue progression and trade.</summary>
public interface ICounterDialogueView : IDisposable
{
    bool Revealing { get; }
    void Show(DialogueLine line, string customerName, bool visible, bool canTrade, bool showName);
    void AdvanceFromBubble();
    void Invalidate();
}

public sealed class CounterDialogueContext
{
    private readonly List<SceneUIAnchor> anchors = new();
    private Camera projectionCamera;
    private Canvas projectedCanvas;
    private static Camera CanvasCamera(Canvas canvas) => canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
    private static readonly Plane counterPlane = new(Vector3.forward, Vector3.zero);
    public RectTransform Root { get; }
    public Action Next { get; }
    public Action<int> Choose { get; }
    public Action Trade { get; }
    public Func<string,string,string> Translate { get; }
    /// <summary>Make a group follow its marker on the counter plane when the camera changes. The marker must be in the group.</summary>
    public SceneUIAnchor TrackSceneAnchor(RectTransform group, RectTransform marker)
    {
        if (!group || !marker || !marker.IsChildOf(group)) throw new ArgumentException("The marker must belong to its UI group.");
        var anchor = new SceneUIAnchor(group, marker);
        if (projectionCamera) anchor.Capture(projectionCamera, CanvasCamera(projectedCanvas), counterPlane);
        anchors.Add(anchor);
        return anchor;
    }
    public void RemoveSceneAnchor(SceneUIAnchor anchor)
    {
        if (anchors.Remove(anchor) && projectionCamera) anchor.Restore();
    }
    internal void BeginProjection(Camera from, Camera to, Canvas sourceCanvas, Canvas targetCanvas)
    {
        var camera = CanvasCamera(sourceCanvas);
        foreach (var anchor in anchors) anchor.Capture(from, camera, counterPlane);
        projectionCamera = to;
        projectedCanvas = targetCanvas;
    }
    internal void Project()
    {
        var camera = CanvasCamera(projectedCanvas);
        foreach (var anchor in anchors) anchor.Project(projectionCamera, camera);
    }
    internal void EndProjection()
    {
        foreach (var anchor in anchors) anchor.Restore();
        projectionCamera = null;
        projectedCanvas = null;
    }
    internal CounterDialogueContext(RectTransform root, Action next, Action<int> choose, Action trade, Func<string,string,string> translate)
    { Root = root; Next = next; Choose = choose; Trade = trade; Translate = translate; }
}

public sealed partial class UnityShopScene
{
    /// <summary>Call from a registered shop scene extension after mount. The view is released on scene exit.</summary>
    public void ReplaceCounterDialogue(Func<CounterDialogueContext, ICounterDialogueView> build)
    {
        if (build == null) throw new ArgumentNullException(nameof(build));
        if (counterConversation == null) throw new InvalidOperationException("Mount the shop before replacing the counter view.");
        counterConversation.Replace(build);
    }
}
