using System.Collections;
using System.Linq;
using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

internal sealed partial class InputScenarios
{
    private IEnumerator Wilde()
    {
        var phone=(ShopPhoneWindow)Scene.Windows.Open(ShopWindows.Phone);
        var dial=Scene.ViewResources.Phone;
        foreach (int digit in new[] {8,3,7,6}) yield return pointer.Click(dial.Keys.First(key=>key.Digit==digit).Button);
        phone.OnUpdate(3);
        phone.OnUpdate(6);
        if (!dial.Choices[0].Root.activeInHierarchy)
            yield return pointer.Click(dial.Caller.Root.transform);
        yield return pointer.Click(dial.Choices[0].Root.transform);
        Check(Scene.Windows.TryGetOpen(ShopWindows.Network,out var window) && !Scene.Windows.IsOpen(ShopWindows.Phone),
            "8376 opens the network service from its dialogue choice");

        var panel=((NetworkWindow)window).Surface;
        var scroll=panel.GetComponentInChildren<ScrollRect>();
        var frame=CustomUIManager.Instance.networkUIPrefab.GetComponent<WildNetworkFrame>();
        Canvas.ForceUpdateCanvases();
        var gap=pointer.Screen(scroll.viewport,new Vector2(scroll.viewport.rect.xMax-2,scroll.viewport.rect.center.y));
        pointer.RequireHit(scroll.viewport,gap);
        var panelEdge=pointer.Screen(panel,new Vector2(panel.rect.xMax-4,panel.rect.center.y));
        pointer.RequireHit(panel,panelEdge);

        var slots=scroll.content.GetComponentsInChildren<Button>();
        var shareholder=slots.First(b=>b.name.EndsWith("/brewer_shareholder"));
        var brewer=slots.First(b=>b.name.EndsWith("/brewer"));
        var icon=shareholder.transform.Find("Icon").GetComponent<Image>();
        Check(icon.sprite!=null && icon.sprite==brewer.transform.Find("Icon").GetComponent<Image>().sprite &&
            icon.color.a<1 && shareholder.transform.Find("Inset").GetComponent<Image>().sprite==frame.slotInset,
            "shareholder uses the introduction icon, locked opacity and frame inset");

        var camera=scroll.GetComponentInParent<GraphicRaycaster>().eventCamera;
        var visible=slots.First(b=>
        {
            var rect=(RectTransform)b.transform;
            return RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport,pointer.Screen(rect,rect.rect.center),camera);
        });
        var border=visible.transform.Find("Border").GetComponent<Image>();
        var target=(RectTransform)visible.transform;
        yield return pointer.Move(pointer.Screen(target,target.rect.center));
        Check(border.sprite==frame.slotBorderHover,"hover uses the authored upgrade highlight");
        yield return pointer.Move(panelEdge);
        Check(border.sprite!=frame.slotBorderHover,"leaving an unselected slot clears its highlight");
        yield return pointer.Click(visible);
        yield return pointer.Move(panelEdge);
        Check(border.sprite==frame.slotBorderHover,"selected upgrade stays highlighted away from its card");
        float offset=scroll.content.anchoredPosition.y;
        yield return pointer.Wheel(gap,-3);
        Check(scroll.content.anchoredPosition.y>offset,"wheel over blank network grid space scrolls the viewport");
        yield return Screenshot("wild-network");
        Scene.Windows.Close(ShopWindows.Network);
        yield return null;
    }
}
