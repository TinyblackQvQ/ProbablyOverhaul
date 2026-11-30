using System.Linq;
using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>Reveal one authored branch of the suspended inventory scene without starting its other screens.</summary>
internal static class VanillaShopSurface
{
    internal static void Reveal(GameObject surface)
    {
        var parent = surface.transform.parent;
        if (parent != null && !parent.gameObject.activeInHierarchy)
        {
            if (!parent.gameObject.activeSelf)
                foreach (Transform sibling in parent)
                    if (sibling != surface.transform) sibling.gameObject.SetActive(false);
            Reveal(parent.gameObject);
        }
        surface.SetActive(true);
    }

    internal static ConfirmationLayout Confirmation(GameObject panel) => panel == null ? null : new ConfirmationLayout {
        Panel = panel,
        Buttons = panel.GetComponentsInChildren<Button>(true).Select(button => (button,
            Enumerable.Range(0, button.onClick.GetPersistentEventCount()).Any(i => button.onClick.GetPersistentMethodName(i) == nameof(StoreShutterButton.EndAndClose)))).ToArray()
    };
}
