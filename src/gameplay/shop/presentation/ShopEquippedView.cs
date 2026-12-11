using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public enum CounterViewMode { Shop, Armed, Viewport }

public partial class UnityShopScene
{
    private CanvasGroup shopSurface;
    private RectTransform closeupLayer;
    private ShopNightTransition closeupTransition;
    private CounterViewMode counterMode;
    private ShopVisit inspectedVisit;
    private KeyCode viewportBackKey;
    private System.Action onCollapse;
    private static readonly Resources.ResourceId collapseSound = new("ps","sound","body_collapse_floor");
    private void PlayCollapse() => PlayItemEffect(collapseSound);

    private void OpenCustomerViewport()
    {
        var visit = shop.CurrentVisit;
        if (counterMode == CounterViewMode.Shop && !shop.Get<ShopTravel>().IsOutside && shop.Get<ShopStorefront>().IsShutterOpen && visit != null &&
            !shop.Get<CounterSecuritySession>().IsAiming && visit.Data["arrest.line"] == null && visuals.Arrest?.Busy != true)
            inspectedVisit = visit;
    }

    private CounterViewMode RequestedCounterView()
    {
        if (!shop.Get<ShopTravel>().IsOutside && shop.Get<RunOutcome>().Ending == null && shop.Get<ShopStorefront>().IsShutterOpen)
        {
            if (shop.Get<CounterSecuritySession>().IsAiming)
            {
                inspectedVisit = null;
                return CounterViewMode.Armed;
            }
            if (inspectedVisit != null && inspectedVisit == shop.CurrentVisit && inspectedVisit.Data["arrest.line"] == null)
                return CounterViewMode.Viewport;
        }
        inspectedVisit = null;
        return CounterViewMode.Shop;
    }

    private int? pendingAutoCallDay;
    private float pendingAutoCallDelay;

    private bool UpdateCounterView()
    {
        if (pendingAutoCallDay is int callDay)
        {
            bool counterEmpty = shop.Day == callDay && shop.CurrentVisit == null && shop.Get<ShopStorefront>().IsShutterOpen && !shop.Get<ShopTravel>().IsOutside && shop.Get<RunOutcome>().Ending == null;
            if (!counterEmpty) pendingAutoCallDay = null;
            else if (pendingAutoCallDelay < 0f)
            {
                if (counterMode == CounterViewMode.Shop && CanAdvanceVisit())
                    pendingAutoCallDelay = .5f;
            }
            else
            {
                pendingAutoCallDelay -= Time.deltaTime;
                if (pendingAutoCallDelay <= 0f)
                {
                    pendingAutoCallDay = null;
                    PerformVisitAction(shop.Get<ShopVisitQueue>().TryCallNext);
                }
            }
        }
        if (visuals.ShowCounterView == null) return false;
        var wanted = RequestedCounterView();
        if (counterMode == CounterViewMode.Shop && wanted == counterMode)
            return closeupTransition && closeupTransition.IsPlaying;

        bool fading = closeupTransition && closeupTransition.IsPlaying;
        if (counterMode == CounterViewMode.Armed)
        {
            if (wanted == CounterViewMode.Armed)
            {
                counterConversation.UpdateAimReaction();
                counterConversation.ProjectSceneAnchors();
                if (!fading && MousePressed(1) && CounterAct(CounterAction.Holster) && shop.CurrentVisit == null && shop.Get<ShopVisitQueue>().Count > 0)
                {
                    pendingAutoCallDay = shop.Day;
                    pendingAutoCallDelay = -1f;
                }
            }
            visuals.ShotView?.Update(visuals.Actor, onCollapse ??= PlayCollapse);
            if (visuals.ShotView?.Playing == true) return true;
        }
        else if (counterMode == CounterViewMode.Viewport && wanted == counterMode)
        {
            visuals.UpdateViewportCamera();
            counterConversation.Draw(false);
            counterConversation.ProjectSceneAnchors();
            var key = viewportBackKey;
            if (!fading && (key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6
                ? MousePressed(key - KeyCode.Mouse0) : Input.GetKeyDown(key))) inspectedVisit = null;
        }

        if (!fading && RequestedCounterView() != counterMode)
        {
            closeupTransition ??= pointerLayer.gameObject.AddComponent<ShopNightTransition>();
            closeupTransition.Play(pointerLayer, SwitchCounterView, .1f);
        }
        return true;
    }

    private static bool MousePressed(int button)
    {
        var source = EventSystem.current?.currentInputModule?.inputOverride;
        return source ? source.GetMouseButtonDown(button) : Input.GetMouseButtonDown(button);
    }

    private void SwitchCounterView()
    {
        var wanted = RequestedCounterView();
        if (wanted == counterMode) return;
        var sound = wanted == CounterViewMode.Armed ? ShopSounds.DrawSidearm :
            counterMode == CounterViewMode.Armed ? ShopSounds.Holster : GameAudio.MechanicalClick;
        SetCounterView(wanted);
        PlayItemEffect(sound);
    }

    private void SetCounterView(CounterViewMode mode)
    {
        if (counterMode == mode) return;
        var previous = counterMode;
        if (previous != CounterViewMode.Shop)
        {
            counterConversation.CloseupLayer(null, previous == CounterViewMode.Armed);
            visuals.ShowCounterView(CounterViewMode.Shop);
            closeupLayer.gameObject.SetActive(false);
            shopSurface.alpha = 1;
            shopSurface.blocksRaycasts = shopSurface.interactable = true;
            if (visuals.Actor) visuals.Actor.IdlePaused = false;
        }
        counterMode = mode;
        if (mode == CounterViewMode.Shop) return;

        ClearQuickTool();
        CancelSelection();
        HideItemHover();
        UpdateBellKey(false);
        counterConversation.Draw(false);
        visuals.Actor?.ArriveAtCounter();
        if (!closeupLayer)
        {
            closeupLayer = WindowUI.Stretch(pointerLayer, "Customer close-up");
            var canvas = closeupLayer.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = short.MaxValue - 1;
            closeupLayer.gameObject.AddComponent<GraphicRaycaster>();
            var backdrop = WindowUI.Stretch(closeupLayer, "Counter background");
            var surface = WindowUI.Image(backdrop, null, Color.clear);
            surface.raycastTarget = true;
            surface.canvasRenderer.cullTransparentMesh = false;
            SceneControlInput.Bind(backdrop.gameObject, new SceneControl(PressCounterBackground));
        }
        closeupLayer.gameObject.SetActive(true);
        if (mode == CounterViewMode.Viewport) viewportBackKey = visuals.ViewportBackKey();
        counterConversation.CloseupLayer(closeupLayer, mode == CounterViewMode.Armed);
        shopSurface ??= root.gameObject.AddComponent<CanvasGroup>();
        shopSurface.alpha = 0;
        shopSurface.blocksRaycasts = shopSurface.interactable = false;
        visuals.ShowCounterView(mode);
        counterConversation.ProjectSceneAnchors();
    }

    private void PressCounterBackground()
    {
        if (closeupTransition && closeupTransition.IsPlaying) return;
        if (counterMode == CounterViewMode.Armed)
        {
            if (shop.Get<CounterSecuritySession>().IsAiming) CounterAct(CounterAction.Shoot);
        }
        else if (counterMode == CounterViewMode.Viewport)
        {
            visuals.ToggleViewportZoom();
            PlayItemEffect(GameAudio.MechanicalClick);
        }
    }

    private void OnShotStarted(SecurityOutcome outcome)
    {
        if (counterMode != CounterViewMode.Armed) return;
        counterConversation.EndAimReaction();
        if (outcome != SecurityOutcome.None)
        {
            bool survives = outcome == SecurityOutcome.SurvivedShot;
            if (survives && visuals.Actor) visuals.Actor.IdlePaused = true;
            visuals.ShotView?.Fire(survives);
        }
        PlayItemEffect(ShopSounds.CounterShot);
    }
}
