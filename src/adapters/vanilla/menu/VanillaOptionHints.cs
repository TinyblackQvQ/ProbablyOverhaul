using ProbablyOverhaul.Presentation;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;

namespace ProbablyOverhaul.Adapters.Vanilla;

public static class VanillaOptionHints
{
    internal static VanillaSettingsBridge ActiveBridge { get; set; }

    public static void Open(GameOptionUIManager options)
    {
        if (options == null) return;
        options.OpenUI();
        var window = CustomUIManager.Instance?.GetWindow("game_options");
        if (window?.Rect == null) return;
        // Native shop scripts are disabled when the framework hosts the scene, so poll keybind capture on the open window itself.
        var poller = window.Rect.GetComponent<OptionKeyCapturePoller>() ?? window.Rect.gameObject.AddComponent<OptionKeyCapturePoller>();
        poller.Options = options;
        var font = ResolveActiveFont();
        ActiveBridge?.PopulateExtraInputs(window, font);
        StyleWindowText(window, font);
    }

    internal static void RefreshOpenModConfigWindows()
    {
        var bridge = ActiveBridge;
        var ui = CustomUIManager.Instance;
        if (bridge == null || ui == null) return;
        var ids = bridge.BridgedModIds;
        if (ids.Count == 0) return;

        TMP_FontAsset font = null;
        for (int i = 0; i < ids.Count; i++)
        {
            string key = ModConfigWindow.WINDOW_ID_PREFIX + ids[i];
            var window = ui.GetWindow(key);
            if (!bridge.BindWindow(ids[i], window)) continue;
            font ??= ResolveActiveFont();
            StyleWindowText(window, font);
        }
    }

    private static TMP_FontAsset ResolveActiveFont() =>
        FontLoader.Instance != null && LocalizationSettings.SelectedLocale != null
            ? FontLoader.Instance.GetFontByRole(FontLoader.FontRole.Noto_Sans, LocalizationSettings.SelectedLocale)
            : null;

    private static void StyleWindowText(CustomUIWindow window, TMP_FontAsset font)
    {
        if (window?.ContentRoot == null) return;
        foreach (var label in window.ContentRoot.GetComponentsInChildren<TMP_Text>(true))
        {
            if (font != null) label.font = font;
            if (!(label.text?.Contains("<link=\"") ?? false)) continue;
            if (label.TryGetComponent<TMPIconHover>(out var old)) old.enabled = false;
            if (window.Rect != null)
                TextLinkHint.Bind(label, window.Rect, Resolve, null, VanillaTooltipPlacement.Control);
        }
    }

    private static string Resolve(string key) => TMPIconHover.CustomLinks.TryGetValue(key, out var read) ? read?.Invoke() : null;

    private sealed class OptionKeyCapturePoller : MonoBehaviour
    {
        internal GameOptionUIManager Options;
        private void Update() => Options?.PollKeyCapture();
    }
}
