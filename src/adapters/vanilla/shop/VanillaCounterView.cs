using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProbablyOverhaul.Adapters.Vanilla;

// Both counter close-ups use the same authored camera and inventory canvas.
internal sealed class VanillaCounterView
{
    private readonly StoreUIManager art;
    private readonly ShopViewResources visuals;
    private readonly Camera camera;
    private readonly Physics2DRaycaster worldInput;
    private readonly GameObject[] layers;
    private readonly bool[] wasVisible;
    private CounterViewMode current;
    private bool wasRaycasting, zoomed;
    private float baseSize;
    private Vector3 basePosition, pan;

    internal VanillaCounterView(StoreUIManager art, ShopViewResources visuals, GameObject cash, GameObject day)
    {
        this.art = art;
        this.visuals = visuals;
        camera = art.shootingCamera.GetComponent<Camera>();
        worldInput = camera.GetComponent<Physics2DRaycaster>();
        layers = new[] { art.inventoryCanvas, art.worldInteractCanvas, UIFamilyLayer.RaisedCanvas?.gameObject,
            cash, day, art.paperUICanvasObject };
        wasVisible = new bool[layers.Length];
    }

    internal void Show(CounterViewMode next)
    {
        if (next == current) return;
        bool entering = next != CounterViewMode.Shop;
        var mode = entering ? next : current;
        var overlay = (visuals.OverlayCanvas ?? visuals.Canvas).transform;
        for (int i = 0; i < layers.Length; i++)
        {
            var layer = layers[i];
            if (!layer || overlay.IsChildOf(layer.transform) ||
                layer == art.paperUICanvasObject && mode == CounterViewMode.Viewport) continue;
            if (entering) wasVisible[i] = layer.activeSelf;
            layer.SetActive(!entering && wasVisible[i]);
        }
        if (worldInput)
        {
            if (entering) wasRaycasting = worldInput.enabled;
            worldInput.enabled = !entering && wasRaycasting;
        }
        art.mainCamera.SetActive(!entering);
        art.shootingCamera.SetActive(entering);
        if (mode == CounterViewMode.Armed)
        {
            art.arm.SetActive(entering);
            visuals.ShotView?.Reset();
            if (entering) VanillaShopSurface.Reveal(art.shootingUI);
            else art.shootingUI.SetActive(false);
        }
        else
        {
            art.magnifyingScreen.SetActive(entering);
            art.magnifyingScreenCollapsed.SetActive(!entering);
            if (entering)
            {
                baseSize = LetterboxManager.GetIntendedOrthographicSize(camera);
                basePosition = camera.transform.position;
                zoomed = false;
                pan = Vector3.zero;
                VanillaShopSurface.Reveal(art.zoomUI);
            }
            else
            {
                LetterboxManager.SetIntendedOrthographicSize(camera, baseSize);
                camera.transform.position = basePosition;
                art.zoomUI.SetActive(false);
            }
        }
        current = next;
    }

    internal void ToggleZoom()
    {
        zoomed = !zoomed;
        LetterboxManager.SetIntendedOrthographicSize(camera, zoomed ? baseSize / art.magnifyZoomFactor : baseSize);
    }

    internal void UpdateCamera()
    {
        float x = Mathf.Clamp((Input.mousePosition.x - LetterboxManager.GameAreaX) / Mathf.Max(1, LetterboxManager.GameAreaWidth) * 2 - 1, -1, 1);
        float y = Mathf.Clamp((Input.mousePosition.y - LetterboxManager.GameAreaY) / Mathf.Max(1, LetterboxManager.GameAreaHeight) * 2 - 1, -1, 1);
        float scale = camera.orthographicSize * art.magnifyPanFactor;
        pan = Vector3.Lerp(pan, new Vector3(x * camera.aspect, y, 0) * scale, 1 - Mathf.Exp(-art.magnifyPanSmoothing * Time.deltaTime));
        float breath = Time.time * art.magnifyBreathFrequency * 2 * Mathf.PI;
        camera.transform.position = new Vector3(basePosition.x + pan.x + Mathf.Sin(breath * .7f) * art.magnifyBreathAmplitudeX,
            (zoomed ? art.magnifyZoomCameraY : basePosition.y) + pan.y + Mathf.Sin(breath) * art.magnifyBreathAmplitudeY, basePosition.z);
    }
}
