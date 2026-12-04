using System.Collections.Generic;
using ProbablyOverhaul.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public sealed partial class UnityShopScene
{
    private Image holdFill;
    private RectTransform holdRing;
    private SceneControl holdOwner;
    private Sprite holdSprite;
    private readonly Dictionary<SceneControlInput, SceneControl> registeredControls = new();

    /// <summary>Bind a world or UI scene control. Press duration and feedback are owned by the scene.</summary>
    public SceneControlInput RegisterControl(GameObject target, SceneControl control)
    {
        var input = SceneControlInput.Bind(target, control, progress => ShowControlHold(control, progress));
        registeredControls[input] = control;
        return input;
    }

    private void ShowControlHold(SceneControl owner, float? progress)
    {
        if (!progress.HasValue)
        {
            if (holdOwner == owner && holdRing) { holdRing.gameObject.SetActive(false); holdOwner = null; }
            return;
        }
        if (!pointerLayer) return;
        if (!holdRing)
        {
            // REV13's cursor draws a 64px antialiased annulus in a 40-unit rect.
            const int size = 64;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float radius = new Vector2(x - 31.5f, y - 31.5f).magnitude;
                    float coverage = Mathf.Clamp01(Mathf.Min(31 - radius, radius - 31 * .62f));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255 * coverage));
                }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            holdSprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f);
            var background = WindowUI.Image(pointerLayer, "Hold progress");
            holdRing = background.rectTransform;
            holdRing.anchorMin = holdRing.anchorMax = pointerLayer.pivot;
            holdRing.pivot = Vector2.one * .5f;
            background.sprite = holdSprite;
            background.color = visuals.HoldBackground;
            background.raycastTarget = false;
            holdFill = WindowUI.Image(WindowUI.Stretch(holdRing, "Fill"), holdSprite, new Color32(225,209,156,255));
            holdFill.raycastTarget = false;
            holdFill.type = Image.Type.Filled;
            holdFill.fillMethod = Image.FillMethod.Radial360;
            holdFill.fillOrigin = 2;
        }
        if (holdOwner != owner || !holdRing.gameObject.activeSelf)
        {
            holdOwner = owner;
            holdRing.gameObject.SetActive(true);
            holdRing.SetAsLastSibling();
        }
        // REV13's cursor overlay matches screen width at 1920. Our pointer canvas also carries
        // inventory windows and follows the independently adjustable inventory pixel scale.
        float diameter = 40f * (Screen.width / 1920f) / pointerCanvas.rootCanvas.scaleFactor;
        if (holdRing.sizeDelta.x != diameter) holdRing.sizeDelta = Vector2.one * diameter;
        holdFill.fillAmount = progress.Value;
        var input = UnityEngine.EventSystems.EventSystem.current?.currentInputModule?.input;
        holdRing.anchoredPosition = PointerPoint(input ? input.mousePosition : (Vector2)Input.mousePosition);
    }

    private void ReleaseControlHold()
    {
        foreach (var entry in registeredControls)
            if (entry.Key) entry.Key.Unbind(entry.Value);
        registeredControls.Clear();
        if (holdSprite) { Object.Destroy(holdSprite.texture); Object.Destroy(holdSprite); }
        holdOwner = null;
    }
}
