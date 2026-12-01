using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

internal sealed class PointerDevice : BaseInput
{
    private Vector2 point;
    private int down=-1, up=-1, held=-1;
    private BaseInput original;
    private StandaloneInputModule module;
    private EventSystem events;
    private readonly List<RaycastResult> hits=new();
    internal void Attach()
    {
        events=EventSystem.current; module=events.GetComponent<StandaloneInputModule>();
        original=module.inputOverride; module.inputOverride=this;
        events.SendMessage("OnApplicationFocus",true);
    }
    internal void Detach() { if(module && module.inputOverride==this)module.inputOverride=original; }
    private void Update() { if(events && !events.isFocused)events.SendMessage("OnApplicationFocus",true); }
    public override bool mousePresent=>true;
    public override Vector2 mousePosition=>point;
    public override bool GetMouseButtonDown(int i)=>i==down;
    public override bool GetMouseButtonUp(int i)=>i==up;
    public override bool GetMouseButton(int i)=>i==held;
    public override float GetAxisRaw(string name)=>0;
    public override bool GetButtonDown(string name)=>false;
    internal Vector2 Screen(RectTransform rect,Vector2 local) =>
        RectTransformUtility.WorldToScreenPoint(rect.GetComponentInParent<GraphicRaycaster>().eventCamera,rect.TransformPoint(local));
    private void RequireHit(Component target,Vector2 at)
    {
        hits.Clear();
        events.RaycastAll(new PointerEventData(events){position=at},hits);
        if (hits.Count==0 || !hits[0].gameObject.transform.IsChildOf(target.transform))
            throw new InvalidOperationException($"UI raycast for {target.name} at {at} hit {(hits.Count==0 ? "nothing" : hits[0].gameObject.name)}");
    }
    internal IEnumerator Click(Component target,int button=0)
    {
        Canvas.ForceUpdateCanvases();
        var rect=(RectTransform)target.transform;
        point=Screen(rect,rect.rect.center);
        RequireHit(target,point); yield return null;
        held=down=button; yield return null;
        held=down=-1; up=button; yield return null;
        up=-1; yield return null;
    }
    internal IEnumerator Drag(Component target,Vector2 from,Vector2 to)
    {
        RequireHit(target,from); point=from; yield return null;
        down=held=0; yield return null;
        down=-1; point=Vector2.Lerp(from,to,.6f); yield return null;
        point=to; yield return null;
        held=-1; up=0; yield return null;
        up=-1; yield return null;
    }
}
