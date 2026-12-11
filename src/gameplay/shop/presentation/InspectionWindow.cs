using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Content;
using System;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public class InspectionArtwork
{
    public struct Layer
    {
        public Sprite Sprite;
        public Rect Bounds;
        public Color Tint;
        public Action<RectTransform,string> DrawContent;
        public void Draw(RectTransform parent,string text = null)
        {
            if (DrawContent != null) { DrawContent(parent,text); return; }
            if (Sprite == null) return;
            WindowUI.Image(WindowUI.Box(parent, Sprite.name, Bounds.x,Bounds.y,Bounds.width,Bounds.height),Sprite,Tint).raycastTarget = false;
        }
    }
    public Layer Paper, Lens, Mask, Backing, Close;
    public ShopPanelArtwork Confrontation, EstimateForm;
    public readonly System.Collections.Generic.List<int> EstimateSteps = new();
    public Action<Transform> ArrangeEstimate;
    public readonly System.Collections.Generic.Dictionary<Resources.ResourceId,(Layer Small,Layer Large)> Evidence = new();
    public Vector2 Size;
}

/// <summary>Hosts one item's inspection drawing and any controls supplied by its inspection view.</summary>
public class InspectionWindow : IWindow, IWindowFocus, IPositionedWindow
{
    internal static readonly Resources.ResourceId Exposed = new("ps","sound","inspection/exposed"), Rejected = new("ps","sound","inspection/rejected");
    private readonly Items.IGameItem target;
    private readonly string title;
    private TMPro.TMP_InputField estimateField;
    private Shop.IAppraisalValue estimateValue;
    private bool observingTarget;
    private Action targetChanged;

    public InspectionWindow(Items.IGameItem target)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        title = target.DisplayName;
    }
    public Items.IGameItem Target => target;
    public RectTransform Surface { get; private set; }
    public void Mount(WindowHost host)
    {
        var scene = (UnityShopScene)host.Scene;
        var art = scene.ViewResources.Inspection ?? throw new InvalidOperationException("Missing inspection artwork.");
        Surface = WindowUI.Box(scene.WindowRoot,title,0,0,art.Size.x,art.Size.y);
        Surface.anchorMin = Surface.anchorMax = Surface.pivot = new Vector2(.5f,.5f);
        WindowInput.Bind(Surface,this);
        WindowUI.Image(Surface,art.Paper.Sprite,art.Paper.Tint).raycastTarget = true;
        Surface.gameObject.AddComponent<ShopPaperDrag>().Focus = () => host.Focus(this);
        Surface.gameObject.AddComponent<PaperWindowLayout>().Bind(Surface,scene.WindowRoot,1920);
        var drawing = Shop.ItemInspection.Compose(target);
        void Draw(RectTransform parent, bool magnified)
        {
            foreach (var layer in drawing)
            {
                if (layer.Artwork is { } key)
                {
                    if (scene.Session.Catalog.Results.Get(BuiltInFlows.InspectionGraphics).TryGetValue(key,out var registered))
                        registered.Draw(parent,magnified,layer.Text);
                    else if (art.Evidence.TryGetValue(key,out var pair))
                        (magnified ? pair.Large : pair.Small).Draw(parent,layer.Text);
                }
                else
                {
                    new InspectionArtwork.Layer { Sprite=magnified ? layer.Enlarged : layer.Normal,
                        Bounds=magnified ? layer.EnlargedBounds : layer.Bounds, Tint=layer.Tint }.Draw(parent);
                }
            }
        }
        Draw(Surface,false);
        if (art.Lens.Sprite != null)
        {
            Rect bounds = art.Lens.Bounds;
            var lens = WindowUI.Box(Surface,"Lens",bounds.x,bounds.y,bounds.width,bounds.height);
            WindowUI.Image(lens,art.Lens.Sprite,art.Lens.Tint).raycastTarget = true;
            Rect aperture = art.Mask.Bounds;
            var mask = WindowUI.Box(lens,"Glass aperture",aperture.x-bounds.x,aperture.y-bounds.y,aperture.width,aperture.height);
            WindowUI.Image(mask,art.Mask.Sprite,Color.white).raycastTarget = false;
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var detail = WindowUI.Box(mask,"Enlarged detail",0,0,art.Size.x,art.Size.y);
            art.Backing.Draw(detail);
            Draw(detail,true);
            lens.gameObject.AddComponent<InspectionLensDrag>().Bind(Surface,lens,mask,detail);
        }
        if (target != null && art.EstimateForm != null && VisitTradeStock.Contains(scene.Session.CurrentVisit, target) &&
            scene.Session.CurrentVisit?.TryGet<Shop.IAppraisalClient>(out _) == true && target.TryGet<Shop.IAppraisalValue>(out var value))
            MountEstimate(art,scene,host,value);
        MountItemControls(host);
        Rect closeBounds = art.Close.Bounds;
        var close = WindowUI.Box(Surface,"Close",closeBounds.x,closeBounds.y,closeBounds.width,closeBounds.height);
        WindowUI.Button(WindowUI.Image(close,art.Close.Sprite,Color.white), () => host.Close(this));
    }
    private void MountEstimate(InspectionArtwork art,UnityShopScene scene,WindowHost host,Shop.IAppraisalValue value)
    {
        var form=art.EstimateForm;
        var parts=form.Build(Surface);
        RectTransform Part(string key) => form.Slot(parts,key);
        art.ArrangeEstimate?.Invoke(Part("controls"));
        var text=Part("value").GetComponent<TMPro.TextMeshProUGUI>();
        var field=Part("field").gameObject.AddComponent<TMPro.TMP_InputField>();
        field.textViewport=Part("viewport"); field.textComponent=text;
        if (form.Slots.ContainsKey("placeholder")) field.placeholder=Part("placeholder").GetComponent<TMPro.TMP_Text>();
        field.targetGraphic=Part("field").GetComponent<Image>();
        field.targetGraphic.raycastTarget=true; field.contentType=TMPro.TMP_InputField.ContentType.IntegerNumber;
        estimateField = field;
        estimateValue = value;
        if (!observingTarget)
        {
            targetChanged = scene.CoalesceUi(OnTargetChanged);
            target.Components.InformationChanged += targetChanged;
            observingTarget = true;
        }
        field.text=value.Estimate.ToString();
        field.onValueChanged.AddListener(s=> { if(int.TryParse(s,out var amount)) value.Estimate=amount; });
        foreach (int step in art.EstimateSteps)
        {
            var button=Part("step"+step);
            WindowUI.Button(button.GetComponent<Image>(),()=> {
                if (TryStepEstimate(field.text,step,out var next)) field.text=next.ToString();
            });
        }
        WindowUI.Button(Part("submit").GetComponent<Image>(),()=> {
            if (!int.TryParse(field.text,out var offered) || !scene.Session.Get<ShopAppraisal>().TrySubmitEstimate(target,offered)) return;
            if (target.Lifecycle == Items.ItemLifecycle.Destroyed)
                scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopWindows.CashRegister);
            host.Close(this);
        });
    }

    internal static bool TryStepEstimate(string displayed, int step, out int next)
    {
        if (!int.TryParse(displayed,out next)) return false;
        next = (int)Math.Clamp((long)next + step, int.MinValue, int.MaxValue);
        return true;
    }

    protected virtual void MountItemControls(WindowHost host)
    {
        var scene = (UnityShopScene)host.Scene;
        var art = scene.ViewResources.Inspection.Confrontation;
        if (art == null || !target.TryGet<Gameplay.IItemAppraisal>(out var evidence) || !evidence.MayChallenge(scene.Session)) return;
        var parts = art.Build(Surface);
        var shop = scene.Session;
        string T(string key) => shop.Text("UI",key);
        var reasons = evidence.Options;
        art.Slot(parts,"title").GetComponent<TMPro.TMP_Text>().text = T("ui_inspection_panel_title");
        var panel = parts[0];
        var submit = art.Slot(parts,"submit");
        var group = panel.gameObject.AddComponent<ToggleGroup>();
        group.allowSwitchOff = true;
        var nativeRows = new System.Collections.Generic.List<Toggle>();
        while (art.Slots.ContainsKey("choice"+nativeRows.Count))
        {
            int index = nativeRows.Count;
            var row = art.Slot(parts,"choice"+index);
            var toggle = row.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = art.Slot(parts,"face"+index).GetComponent<Image>();
            toggle.graphic = art.Slot(parts,"check"+index).GetComponent<Image>();
            toggle.targetGraphic.raycastTarget = true;
            toggle.SetIsOnWithoutNotify(false);
            toggle.group = group;
            nativeRows.Add(toggle);
        }
        var toggles = new Toggle[reasons.Count];
        int extra = Math.Max(0,reasons.Count-nativeRows.Count);
        if (extra > 0)
        {
            var template = nativeRows[nativeRows.Count-1];
            var last = (RectTransform)template.transform;
            var step = nativeRows.Count > 1 ? last.position-nativeRows[nativeRows.Count-2].transform.position :
                last.TransformVector(Vector3.down*last.rect.height);
            var title = art.Slot(parts,"title");
            var titlePosition = title.position;
            var submitPosition = submit.position;
            var positions = nativeRows.ConvertAll(row => row.transform.position);
            float growth = Mathf.Abs(panel.InverseTransformVector(step).y)*extra;
            panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,panel.rect.height+growth);
            panel.anchoredPosition += Vector2.down*(growth*(1-panel.pivot.y));
            title.position = titlePosition;
            submit.position = submitPosition+step*extra;
            for (int i=0;i<nativeRows.Count;i++) nativeRows[i].transform.position=positions[i];
            for (int i=0;i<extra;i++)
            {
                var clone = UnityEngine.Object.Instantiate(template,last.parent);
                clone.transform.position=last.position+step*(i+1);
                toggles[nativeRows.Count+i]=clone;
            }
        }
        for (int i=0;i<Math.Max(reasons.Count,nativeRows.Count);i++)
        {
            var toggle = i<nativeRows.Count ? nativeRows[i] : toggles[i];
            toggle.gameObject.SetActive(i<reasons.Count);
            if (i>=reasons.Count) continue;
            toggles[i]=toggle;
            toggle.GetComponentInChildren<TMPro.TMP_Text>(true).text=reasons[i].Label.Resolve(shop.Text);
            toggle.group=group;
            toggle.SetIsOnWithoutNotify(false);
        }
        var face = submit.GetComponent<Image>() ?? WindowUI.Image(submit,null,Color.clear);
        face.raycastTarget = true;
        var submitLabel = submit.GetComponentInChildren<TMPro.TMP_Text>(true);
        if (submitLabel) submitLabel.text = T("ui_inspection_panel_confront_button");
        WindowUI.Button(submit,face,() =>
        {
            for (int i = toggles.Length - 1; i >= 0; i--)
                if (toggles[i].isOn)
                {
                    var result = evidence.Challenge(shop, reasons[i]);
                    if (result != Gameplay.AppraisalResult.Unavailable)
                    {
                        if (result != Gameplay.AppraisalResult.Denied)
                            scene.Audio.Channel<Audio.EffectsChannel>().Play(result == Gameplay.AppraisalResult.Confirmed ? Exposed : Rejected);
                        host.Close(this);
                    }
                    break;
                }
        });
    }
    private void OnTargetChanged() => Invalidate();

    public void Invalidate()
    {
        if (estimateField == null || estimateValue == null || Surface == null) return;
        string expected = estimateValue.Estimate.ToString();
        if (!string.Equals(estimateField.text, expected, StringComparison.Ordinal))
            estimateField.SetTextWithoutNotify(expected);
    }

    public void BringToFront() => Surface.SetAsLastSibling();
    public void Unmount()
    {
        if (observingTarget)
        {
            target.Components.InformationChanged -= targetChanged;
            targetChanged = null;
            observingTarget = false;
        }
        estimateField = null;
        estimateValue = null;
        if (Surface != null) UnityEngine.Object.Destroy(Surface.gameObject);
    }
}

internal sealed class InspectionLensDrag : MonoBehaviour, IBeginDragHandler, IDragHandler
{
    private RectTransform panel, lens, mask, detail;
    private Vector2 offset, initial;
    internal void Bind(RectTransform panel, RectTransform lens, RectTransform mask, RectTransform detail)
    { this.panel = panel; this.lens = lens; this.mask = mask; this.detail = detail; initial = lens.anchoredPosition; Align(); }
    public void OnBeginDrag(PointerEventData ev)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(panel,ev.position,ev.pressEventCamera,out var p);
        offset = lens.anchoredPosition - (p - new Vector2(panel.rect.xMin,panel.rect.yMax));
    }
    public void OnDrag(PointerEventData ev)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(panel,ev.position,ev.pressEventCamera,out var p)) return;
        var pos = p - new Vector2(panel.rect.xMin,panel.rect.yMax) + offset;
        lens.anchoredPosition = new Vector2(Mathf.Clamp(pos.x,0,panel.rect.width-lens.rect.width),Mathf.Clamp(pos.y,lens.rect.height-panel.rect.height,0));
        Align();
    }
    private void Align() => detail.anchoredPosition = -initial - mask.anchoredPosition - (lens.anchoredPosition - initial)*2;
}
