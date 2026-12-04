using ProbablyOverhaul.Presentation;
using TMPro;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaOptionHints
{
    internal static void Open(GameOptionUIManager options)
    {
        if (options == null) return;
        options.OpenUI();
        var window = CustomUIManager.Instance?.GetWindow("game_options");
        if (window?.Rect == null) return;
        foreach (var label in window.ContentRoot.GetComponentsInChildren<TMP_Text>(true))
        {
            if (!(label.text?.Contains("<link=\"gameopt:") ?? false)) continue;
            if (label.TryGetComponent<TMPIconHover>(out var old)) old.enabled = false;
            TextLinkHint.Bind(label, window.Rect, Resolve, null, VanillaTooltipPlacement.Control);
        }
    }
    private static string Resolve(string key) => TMPIconHover.CustomLinks.TryGetValue(key, out var read) ? read?.Invoke() : null;
}
