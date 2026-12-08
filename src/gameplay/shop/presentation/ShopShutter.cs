using System;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Resources;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

/// <summary>Connects the authored button, mask and sounds to the active shop session.</summary>
public class ShopShutter : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerUpHandler
{
    public bool IsOpen => open;
    public event Action<bool> Shown;
    public event Action ClosedAnimationCompleted;
    private const float Travel = 241f;
    private const float Duration = 2.75f;
    private SpriteRenderer buttonRenderer;
    private Sprite normal, hover, pressed;
    internal static readonly ResourceId Click = new("ps","sound","shutter/click"), Open = new("ps","sound","shutter/open"),
        Close = new("ps","sound","shutter/close"), Finished = new("ps","sound","shutter/closed");
    private EffectsChannel playback;
    private RectTransform mask;
    private Transform blocker;
    private Vector3 closedPosition, start, target;
    private Action toggle, onClosed;
    private float elapsed;
    private bool open, hovering;

    internal void Initialize(ShutterLayout layout, EffectsChannel sound)
    {
        playback = sound;
        buttonRenderer = layout.Button; normal = layout.Normal; hover = layout.Hover; pressed = layout.Pressed;
        blocker = layout.Blocker; mask = layout.Mask;
        closedPosition = blocker.localPosition;
        if (mask.TryGetComponent<Image>(out var maskImage)) maskImage.raycastTarget = false;
        if (blocker.TryGetComponent<Image>(out var image)) image.raycastTarget = false;
        SetSprite(normal);
        enabled = false;
    }

    internal void Bind(RectTransform frontCounter, Action onToggle, Action onClosed)
    {
        // Draw the shutter after the entire front counter, including the items it owns.
        mask.SetParent(frontCounter.parent, false);
        mask.anchoredPosition = new Vector2(0f, mask.anchoredPosition.y);
        mask.SetSiblingIndex(frontCounter.GetSiblingIndex() + 1);
        toggle = onToggle;
        this.onClosed = onClosed;
        enabled = true;
    }

    internal void Show(bool isOpen, bool animate)
    {
        open = isOpen;
        target = closedPosition + (open ? Vector3.up * Travel : Vector3.zero);
        if (!animate)
        {
            blocker.localPosition = target;
            elapsed = Duration;
            mask.gameObject.SetActive(!open);
            Shown?.Invoke(open);
            return;
        }
        playback.Play(Click);
        playback.Play(open ? Open : Close);
        mask.gameObject.SetActive(true);
        start = blocker.localPosition;
        elapsed = 0;
        Shown?.Invoke(open);
    }

    private void Update()
    {
        if (elapsed >= Duration) return;
        elapsed = Mathf.Min(elapsed + Time.deltaTime, Duration);
        blocker.localPosition = Vector3.Lerp(start, target, elapsed / Duration);
        if (elapsed < Duration) return;
        if (open) mask.gameObject.SetActive(false);
        else
        {
            playback.Play(Finished);
            onClosed?.Invoke();
            ClosedAnimationCompleted?.Invoke();
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && elapsed >= Duration) toggle?.Invoke();
    }

    public void OnPointerEnter(PointerEventData eventData) { hovering = true; SetSprite(hover); }
    public void OnPointerExit(PointerEventData eventData) { hovering = false; SetSprite(normal); }
    public void OnPointerDown(PointerEventData eventData) => SetSprite(pressed);
    public void OnPointerUp(PointerEventData eventData) => SetSprite(hovering ? hover : normal);

    private void SetSprite(Sprite sprite)
    {
        if (buttonRenderer != null && sprite != null) buttonRenderer.sprite = sprite;
    }
}

public class ShutterLayout
{
    public GameObject Control;
    public Transform Blocker;
    public RectTransform Mask;
    public SpriteRenderer Button;
    public Sprite Normal, Hover, Pressed;
    public Transform ShutterFrame;
    public SpriteRenderer StoreGlass;
}
