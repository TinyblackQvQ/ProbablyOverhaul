using System;
using System.Collections;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

internal static class ViewCapture
{
    internal static JObject Node(RectTransform rect)
    {
        var c = rect.GetComponentInParent<Canvas>();
        var camera = c.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.worldCamera;
        var corners = new Vector3[4]; rect.GetWorldCorners(corners);
        Vector2 bottomLeft = RectTransformUtility.WorldToScreenPoint(camera,corners[0]);
        Vector2 topRight = RectTransformUtility.WorldToScreenPoint(camera,corners[2]);
        var entry = new JObject { ["rect"] = new JArray(bottomLeft.x, bottomLeft.y, topRight.x, topRight.y),
            ["visible"] = rect.gameObject.activeInHierarchy };
        if (rect.TryGetComponent<Image>(out var image))
        {
            entry["sprite"] = image.sprite ? image.sprite.name : "";
            entry["imageColor"] = ColorUtility.ToHtmlStringRGBA(image.color);
        }
        if (rect.TryGetComponent<TMP_Text>(out var text))
        {
            entry["text"] = text.text;
            entry["fontSize"] = text.fontSize;
            entry["font"] = text.font.name;
            entry["textColor"] = ColorUtility.ToHtmlStringRGBA(text.color);
        }
        if (rect.TryGetComponent<Selectable>(out var selectable)) entry["interactable"] = selectable.interactable;
        if (rect.TryGetComponent<Toggle>(out var toggle)) entry["allowed"] = toggle.isOn;
        return entry;
    }

    internal static JObject Form(RectTransform rect)
    {
        var scroll = rect.GetComponentInChildren<ScrollRect>();
        return new JObject { ["window"] = Node(rect), ["viewport"] = Node(scroll.viewport),
            ["texts"] = new JArray(rect.GetComponentsInChildren<TMP_Text>().Select(label => Node(label.rectTransform))),
            ["buttons"] = new JArray(rect.GetComponentsInChildren<Button>().Select(button => Node((RectTransform)button.transform))),
            ["toggles"] = new JArray(scroll.content.GetComponentsInChildren<Toggle>().Select(toggle => Node((RectTransform)toggle.transform))) };
    }

    internal static string OutputDirectory(string fallback = null)
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args,"-po-view-output");
        string folder = i >= 0 && i+1 < args.Length ? Path.GetFullPath(args[i+1]) :
            fallback ?? Path.Combine(Application.temporaryCachePath,"ui-views");
        System.IO.Directory.CreateDirectory(folder);
        return folder;
    }

    internal static IEnumerator Save(string name,Func<JObject> capture)
    {
        yield return new WaitForEndOfFrame();
        string folder = OutputDirectory();
        var data = capture();
        data["screen"] = new JArray(Screen.width,Screen.height);
        data["locale"] = LocHelper.GetCurrentLocaleCode();
        File.WriteAllText(Path.Combine(folder,name + ".json"), data.ToString());
        var frame = ScreenCapture.CaptureScreenshotAsTexture();
        try { File.WriteAllBytes(Path.Combine(folder,name + ".png"),frame.EncodeToPNG()); }
        finally { UnityEngine.Object.Destroy(frame); }
    }
}
