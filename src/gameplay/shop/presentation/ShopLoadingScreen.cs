using ProbablyOverhaul.Presentation;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

/// <summary>Temporary progress display owned by the scene transition.</summary>
internal sealed class ShopLoadingScreen : System.IDisposable
{
    internal const string RootName = "ProbablyOverhaul Shop Loading";
    private GameObject root;
    private readonly TMP_Text stage, percentage;
    private readonly RectTransform fill;
    private string currentStage;
    private int currentPercent = -1;

    internal ShopLoadingScreen(Transform parent, MenuResources resources)
    {
        root = WindowUI.Canvas(parent, RootName);
        root.GetComponent<Canvas>().sortingOrder = 100;
        var backdrop = root.GetComponent<Image>();
        backdrop.sprite = resources.LoadingBackdrop;
        backdrop.color = new Color(0, 0, 0, .78f);
        var column = WindowUI.Column(root.transform, "Progress", 520, 160);
        if (resources.LoadingWindow != null)
        {
            var window = column.gameObject.AddComponent<Image>();
            window.sprite = resources.LoadingWindow;
            window.type = Image.Type.Sliced;
        }
        stage = WindowUI.Text(column, resources.Font, "", 28, 46);
        percentage = WindowUI.Text(column, resources.Font, "", 24, 34);

        var track = WindowUI.Stretch(column, "Progress track");
        track.gameObject.AddComponent<LayoutElement>().preferredHeight = 12;
        var frame = track.gameObject.AddComponent<Image>();
        frame.sprite = resources.LoadingProgressFrame;
        frame.type = Image.Type.Sliced;
        frame.color = frame.sprite != null ? Color.white : new Color(.27f, .29f, .32f);
        fill = WindowUI.Stretch(track, "Progress fill");
        fill.offsetMin = new Vector2(2, 2);
        fill.offsetMax = new Vector2(-2, -2);
        fill.gameObject.AddComponent<Image>().color = resources.LoadingProgressColor;
    }

    internal void Show(string description, int percent)
    {
        if (description != currentStage)
        {
            currentStage = description;
            stage.text = description;
        }
        percent = Mathf.Clamp(percent, 0, 100);
        if (percent == currentPercent) return;
        currentPercent = percent;
        percentage.text = percent + "%";
        fill.gameObject.SetActive(percent != 0);
        fill.anchorMax = new Vector2(percent / 100f, 1);
    }

    public void Dispose()
    {
        if (root == null) return;
        root.SetActive(false);
        UnityEngine.Object.Destroy(root);
        root = null;
    }
}
