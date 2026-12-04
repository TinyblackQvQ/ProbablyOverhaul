using UnityEngine;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaTooltipPlacement
{
    internal static Vector2 Control(Vector2 screenSize) => LetterboxManager.DockRoot
        ? UIHelper.GetTooltipPositionScreenBounds(screenSize.x, screenSize.y)
        : UIHelper.GetTooltipPosition(screenSize.x, screenSize.y);
}
