using ProbablyOverhaul.Unity.Visuals;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public class ShopHoverOutline : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private Outline outline;
    private Selectable control;
    private ShopSpriteHighlight sprites;

    internal static Outline Attach(Graphic graphic)
    {
        var edge = graphic.gameObject.AddComponent<Outline>();
        edge.effectColor = new Color32(225, 209, 156, 255);
        edge.effectDistance = new Vector2(1, -1);
        edge.enabled = false;
        return edge;
    }

    internal static void Bind(Selectable control, ShopSpriteHighlight sprites = null)
    {
        var hover = control.gameObject.AddComponent<ShopHoverOutline>();
        hover.control = control;
        hover.sprites = sprites;
        if (sprites == null) hover.outline = Attach(control.targetGraphic);
    }

    public void OnPointerEnter(PointerEventData data)
    {
        if (!control.IsInteractable()) return;
        if (sprites != null) sprites.Show(control.image);
        else outline.enabled = true;
    }
    public void OnPointerExit(PointerEventData data) => Clear();
    private void OnDisable() => Clear();
    private void Clear()
    {
        if (outline != null) outline.enabled = false;
        else if (control != null) sprites?.Hide(control.image);
    }
}

/// <summary>One tinted silhouette behind the hovered sprite. It never participates in hit testing.</summary>
public class ShopSpriteHighlight
{
    private readonly RectTransform root;
    private readonly Material silhouette;
    private Image rim;
    private Image target;

    public ShopSpriteHighlight(RectTransform root, Material silhouette)
    {
        this.root = root;
        this.silhouette = silhouette;
    }

    private void CreateRim()
    {
        rim = new GameObject("Hovered sprite outline", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        rim.transform.SetParent(root, false);
        rim.raycastTarget = false;
        rim.material = silhouette;
        ShopHoverOutline.Attach(rim).enabled = true;
        rim.gameObject.SetActive(false);
    }

    public void Show(Image image)
    {
        if (image == null || (target == image && rim != null)) return;
        if (rim == null) CreateRim();
        target = image;
        var rect = rim.rectTransform;
        rect.SetParent(image.transform.parent, false);
        rect.SetAsLastSibling();
        rect.SetSiblingIndex(image.transform.GetSiblingIndex());
        rect.anchorMin = image.rectTransform.anchorMin;
        rect.anchorMax = image.rectTransform.anchorMax;
        rect.pivot = image.rectTransform.pivot;
        rim.preserveAspect = image.preserveAspect;
        Sync();
        rim.gameObject.SetActive(true);
    }

    public void Sync()
    {
        if (rim == null) { target = null; return; }
        if (!IsTargetVisible(target))
        {
            if (rim.gameObject.activeSelf) { target = null; rim.gameObject.SetActive(false); }
            if (target == null && root != null && rim.transform.parent != root &&
                root.gameObject.activeInHierarchy && (rim.transform.parent == null || rim.transform.parent.gameObject.activeInHierarchy))
                rim.transform.SetParent(root, false);
            return;
        }
        var rect = rim.rectTransform;
        var source = target.rectTransform;
        if (rect.localRotation != source.localRotation) rect.localRotation = source.localRotation;
        if (rect.localScale != source.localScale) rect.localScale = source.localScale;
        if (rim.sprite != target.sprite) rim.sprite = target.sprite;
        if (rect.anchoredPosition != target.rectTransform.anchoredPosition) rect.anchoredPosition = target.rectTransform.anchoredPosition;
        if (rect.sizeDelta != target.rectTransform.sizeDelta) rect.sizeDelta = target.rectTransform.sizeDelta;
    }

    private static bool IsTargetVisible(Image image) =>
        image != null && image.gameObject.activeInHierarchy &&
        (image.enabled || (image.sprite != null && image.GetComponentInChildren<ItemRenderView>(false) != null));

    public void Hide(Image image)
    {
        if (image == null || image != target) return;
        target = null;
        if (rim == null) return;
        rim.gameObject.SetActive(false);
        if (root != null && root.gameObject.activeInHierarchy &&
            (rim.transform.parent == null || rim.transform.parent.gameObject.activeInHierarchy))
            rim.transform.SetParent(root, false);
    }
}
