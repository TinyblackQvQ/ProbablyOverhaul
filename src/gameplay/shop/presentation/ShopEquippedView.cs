using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public sealed partial class UnityShopScene
{
    private CanvasGroup shopSurface;
    private ShopAimInput aimInput;
    private ShopNightTransition aimTransition;
    private bool aimPresented;

    private void RefreshEquippedView()
    {
        if (aimPresented == shop.Get<CounterSecuritySession>().IsAiming || visuals.ShowEquippedView == null) return;
        if (!aimTransition) aimTransition = pointerLayer.gameObject.AddComponent<ShopNightTransition>();
        if (!aimTransition.IsPlaying) aimTransition.Play(pointerLayer, ApplyEquippedView, .1f);
    }

    private void ApplyEquippedView()
    {
        bool equipped = shop.Get<CounterSecuritySession>().IsAiming;
        if (aimPresented == equipped) return;
        aimPresented = equipped;
        if (equipped)
        {
            ClearQuickTool();
            CancelSelection();
            HideItemHover();
            counterConversation.Draw(false);
            visuals.Actor?.ArriveAtCounter();
            if (!aimInput)
            {
                var hit = WindowUI.Stretch(pointerLayer, "Equipped sidearm");
                var canvas = hit.gameObject.AddComponent<Canvas>();
                canvas.overrideSorting = true;
                canvas.sortingOrder = short.MaxValue - 1;
                hit.gameObject.AddComponent<GraphicRaycaster>();
                var surface = hit.gameObject.AddComponent<Image>();
                surface.color = Color.clear;
                aimInput = hit.gameObject.AddComponent<ShopAimInput>();
                aimInput.Scene = this;
            }
        }
        counterConversation.EquippedLayer(equipped ? pointerLayer : null);
        shopSurface ??= root.gameObject.AddComponent<CanvasGroup>();
        shopSurface.alpha = equipped ? 0 : 1;
        shopSurface.blocksRaycasts = shopSurface.interactable = !equipped;
        aimInput.gameObject.SetActive(equipped);
        visuals.ShowEquippedView(equipped);
        PlayItemEffect(equipped ? ShopSounds.DrawSidearm : ShopSounds.Holster);
    }

    internal void EquippedInput(bool holster)
    {
        if (!shop.Get<CounterSecuritySession>().IsAiming || !aimPresented) return;
        if (CounterAct(holster ? CounterAction.Holster : CounterAction.Shoot) && !holster)
            PlayItemEffect(ShopSounds.CounterShot);
    }
}

internal sealed class ShopAimInput : MonoBehaviour, IPointerDownHandler
{
    internal UnityShopScene Scene;
    public void OnPointerDown(PointerEventData data)
    {
        if (data.button == PointerEventData.InputButton.Left || data.button == PointerEventData.InputButton.Right)
            Scene.EquippedInput(data.button == PointerEventData.InputButton.Right);
    }
}
