using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using UnityEngine;

namespace ProbablyOverhaul.Shop;

public enum ShopInputKind
{
    KeyDown,
    KeyUp,
    PointerDown,
    PointerUp,
    Scroll
}

/// <summary>Universal input event dispatched synchronously through <see cref="ShopSession.Events"/> before internal shop handling.</summary>
public class ShopInputEvent
{
    public ShopSession Shop { get; }
    public ShopInputKind Kind { get; private set; }
    public KeyCode Key { get; private set; }
    public int PointerButton { get; private set; } = -1;
    public float ScrollDelta { get; private set; }
    public float ScreenX { get; private set; }
    public float ScreenY { get; private set; }
    public ItemInfoModifiers Modifiers { get; private set; }
    public IGameItem HoveredItem { get; private set; }
    public ResourceId? HoveredControlId { get; private set; }
    public bool TextInputActive { get; private set; }
    public bool Consumed { get; private set; }

    public ShopInputEvent(ShopSession shop) => Shop = shop ?? throw new ArgumentNullException(nameof(shop));

    public void Consume() => Consumed = true;

    public void Reset(
        KeyCode key,
        ItemInfoModifiers modifiers = ItemInfoModifiers.None,
        IGameItem hoveredItem = null,
        bool textInputActive = false,
        ResourceId? hoveredControlId = null,
        float screenX = 0f,
        float screenY = 0f)
    {
        bool isMouse = key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6;
        Reset(
            isMouse ? ShopInputKind.PointerDown : ShopInputKind.KeyDown,
            key,
            isMouse ? key - KeyCode.Mouse0 : -1,
            0f,
            screenX,
            screenY,
            modifiers,
            hoveredItem,
            hoveredControlId,
            textInputActive);
    }

    public void Reset(
        ShopInputKind kind,
        KeyCode key = KeyCode.None,
        int pointerButton = -1,
        float scrollDelta = 0f,
        float screenX = 0f,
        float screenY = 0f,
        ItemInfoModifiers modifiers = ItemInfoModifiers.None,
        IGameItem hoveredItem = null,
        ResourceId? hoveredControlId = null,
        bool textInputActive = false)
    {
        Kind = kind;
        Key = key;
        PointerButton = pointerButton;
        ScrollDelta = scrollDelta;
        ScreenX = screenX;
        ScreenY = screenY;
        Modifiers = modifiers;
        HoveredItem = hoveredItem;
        HoveredControlId = hoveredControlId;
        TextInputActive = textInputActive;
        Consumed = false;
    }
}
