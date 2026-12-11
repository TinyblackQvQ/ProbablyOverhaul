using System;
using System.Collections;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

internal static class SummaryCapture
{
    internal static IEnumerator Screen(string sample, RectTransform rect)
    {
        yield return null;
        Canvas.ForceUpdateCanvases();
        yield return ViewCapture.Save("summary-" + sample, () => new JObject {
            ["surface"] = ViewCapture.Node(rect),
            ["texts"] = new JArray(rect.GetComponentsInChildren<TMP_Text>().Select(t => ViewCapture.Node(t.rectTransform))),
            ["buttons"] = new JArray(rect.GetComponentsInChildren<Button>().Select(b => ViewCapture.Node((RectTransform)b.transform))),
            ["images"] = new JArray(rect.GetComponentsInChildren<Image>().Select(g => ViewCapture.Node(g.rectTransform)))
        });
    }

    internal static IEnumerator Pages(string source, GameObject root)
    {
        if (!root) throw new InvalidOperationException("Summary was not opened");
        var panel = (RectTransform)root.transform.Find("panel");
        var buttons = panel.GetComponentsInChildren<Button>();
        var pages = panel.GetComponentsInChildren<RectTransform>(true).Where(p => p.name == "page").ToArray();
        if (pages.Length != 6 || buttons.Length < 7) throw new InvalidOperationException("Missing summary pages or controls");
        for (int i = 0; i < pages.Length; i++)
        {
            if (i > 0) buttons[i].onClick.Invoke();
            if (!pages[i].gameObject.activeInHierarchy || pages.Count(p => p.gameObject.activeSelf) != 1 || buttons[i].interactable)
                throw new InvalidOperationException("Tab failed to select page " + i);
            yield return Screen(source + "-" + i, panel);
            if (i == 1 && !pages[i].GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains("4,273")))
                throw new InvalidOperationException("Sales did not reach the money page");
        }
    }
}
