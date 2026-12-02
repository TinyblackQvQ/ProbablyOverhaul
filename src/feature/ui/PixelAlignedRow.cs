using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Presentation;

// Keep small pixel-art icons on integral layout coordinates when a centered row has odd-width children.
internal sealed class PixelAlignedRow : HorizontalLayoutGroup
{
    public override void SetLayoutHorizontal()
    {
        base.SetLayoutHorizontal();
        Snap(0);
    }

    public override void SetLayoutVertical()
    {
        base.SetLayoutVertical();
        Snap(1);
    }

    private void Snap(int axis)
    {
        foreach (var child in rectChildren)
        {
            var position = child.anchoredPosition;
            var size = child.sizeDelta;
            position[axis] = Mathf.Round(position[axis]);
            size[axis] = Mathf.Round(size[axis]);
            child.anchoredPosition = position;
            child.sizeDelta = size;
        }
    }
}
