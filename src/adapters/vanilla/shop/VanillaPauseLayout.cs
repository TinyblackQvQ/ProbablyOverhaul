using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

public static class VanillaPauseLayout
{
    public static PauseLayout Read(EscapeUIManager source, StoreUIManager store)
    {
        var result = new PauseLayout { Panel = source.menuPanel,
            ToggleHints = () => { var hints = store.controlHintOverlay; if (hints.activeInHierarchy) hints.SetActive(false); else VanillaShopSurface.Reveal(hints); },
            OpenSettings = () => VanillaOptionHints.Open(store.gameOptionUIManager),
            CloseSettings = () =>
            {
                if (!store.gameOptionUIManager.IsOpen) return false;
                if (KeyBindHelper.SuppressHotkeys) { store.gameOptionUIManager.PollKeyCapture(); return true; }
                store.gameOptionUIManager.CloseUI();
                return true;
            }
        };
        foreach (Transform child in source.menuPanel.transform)
            if (child.GetComponent<StoreUI>() != null) result.VisibleChildren.Add(child.gameObject);
        foreach (var button in source.menuPanel.GetComponentsInChildren<Button>(true))
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            {
                if (button.onClick.GetPersistentTarget(i) != source) continue;
                PauseAction? action = button.onClick.GetPersistentMethodName(i) switch {
                    nameof(source.OnResume) => PauseAction.Resume, nameof(source.OnMainMenu) => PauseAction.Menu,
                    nameof(source.OnExit) or nameof(source.OnPlaytestExitClicked) => PauseAction.Exit,
                    nameof(source.OnOverlay) => PauseAction.Hints, nameof(source.OnOption) => PauseAction.Options,
                    // Only replace actions that operate on the framework's session or windows.
                    _ => null
                };
                if (action.HasValue) { result.Buttons.Add((button, action.Value)); break; }
            }
        source.menuPanel.SetActive(false);
        return result;
    }
}
