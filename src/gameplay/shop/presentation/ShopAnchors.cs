using System;
using ProbablyOverhaul.Resources;
using UnityEngine;

namespace ProbablyOverhaul.Presentation;

/// <summary>Canonical resource IDs for addressable anchors and render layers inside the shop scene.</summary>
public static class ShopAnchors
{
    public static ResourceId Anchor(string source, string name) => new(source, "anchor", name);
    private static ResourceId Id(string name) => Anchor(ResourceId.VanillaSource, name);

    public static readonly ResourceId StoreGlass = Id("store_glass");
    public static readonly ResourceId ShutterFrame = Id("shutter_frame");
    public static readonly ResourceId ShutterBlocker = Id("shutter_blocker");
    public static readonly ResourceId ShutterMask = Id("shutter_mask");
    public static readonly ResourceId ShutterButton = Id("shutter_button");
    public static readonly ResourceId FrontCounter = Id("front_counter");
    public static readonly ResourceId BackCounter = Id("back_counter");
    public static readonly ResourceId Storage = Id("storage");
    public static readonly ResourceId DisplayCase = Id("display_case");
    public static readonly ResourceId HiddenStash = Id("hidden_stash");
    public static readonly ResourceId WindowRoot = Id("window_root");
    public static readonly ResourceId OverlayCanvas = Id("overlay_canvas");
    public static readonly ResourceId PointerLayer = Id("pointer_layer");
    public static readonly ResourceId VisitorActor = Id("visitor_actor");
    public static readonly ResourceId DialogueLayer = Id("dialogue_layer");
    public static readonly ResourceId VendingMachine = Id("vending_machine");
    public static readonly ResourceId VendingFountain = Id("vending_fountain");
}

/// <summary>Live scene transform and sorting context published for an addressable shop anchor.</summary>
public class SceneAnchorEntry
{
    public ResourceId Id { get; }
    public Transform Transform { get; set; }
    public GameObject GameObject => Transform != null ? Transform.gameObject : null;
    public RectTransform Rect => Transform as RectTransform;
    public SpriteRenderer SpriteRenderer { get; set; }
    public Renderer Renderer { get; set; }
    public Canvas Canvas { get; set; }
    public Camera Camera { get; set; }
    /// <summary>Optional authored world-space resting position before scene animations move <see cref="Transform"/> (e.g., closed shutter glass).</summary>
    public Vector3? RestPosition { get; set; }

    public int SortingLayerID =>
        Renderer != null ? Renderer.sortingLayerID :
        SpriteRenderer != null ? SpriteRenderer.sortingLayerID :
        Canvas != null ? Canvas.sortingLayerID : 0;

    public int SortingOrder =>
        Renderer != null ? Renderer.sortingOrder :
        SpriteRenderer != null ? SpriteRenderer.sortingOrder :
        Canvas != null ? Canvas.sortingOrder : 0;

    public int GameObjectLayer => Transform != null ? Transform.gameObject.layer : 0;

    public SceneAnchorEntry(ResourceId id, Transform transform = null)
    {
        if (id.Kind != "anchor" || string.IsNullOrEmpty(id.Id))
            throw new ArgumentException("Expected an anchor resource ID.", nameof(id));
        Id = id;
        Transform = transform;
    }
}
