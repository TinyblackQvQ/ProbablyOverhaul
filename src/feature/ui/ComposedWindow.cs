using System;
using ProbablyOverhaul.Presentation;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

/// <summary>A declarative Unity window for scene registrations. Each opening builds a fresh subtree.</summary>
public class ComposedWindow : UnityWindow, IPositionedWindow
{
    public RectTransform Surface { get; private set; }
    private readonly WindowElement content;
    private readonly TMP_FontAsset font;
    private WindowLifetime lifetime;
    private readonly WindowControlSkin skin;
    private readonly Func<string,string,string> translate;
    private readonly WindowChanges languageChanged;
    private readonly Func<bool> canInteract;

    public ComposedWindow(WindowElement content, TMP_FontAsset font = null, WindowControlSkin skin = null,
        Func<string,string,string> translate = null, WindowChanges languageChanged = null, Func<bool> canInteract = null)
    {
        this.content = content ?? throw new ArgumentNullException(nameof(content));
        this.font = font;
        this.skin = skin;
        this.translate = translate;
        this.languageChanged = languageChanged;
        this.canInteract = canInteract;
    }

    protected override void Build(RectTransform root)
    {
        lifetime = new WindowLifetime(skin, canInteract, translate, languageChanged, Host != null ? Host.Coalesce : null);
        var surface = new GameObject("Window input surface", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        surface.color = Color.clear;
        surface.canvasRenderer.cullTransparentMesh = false;
        var rect = Surface = surface.rectTransform;
        rect.SetParent(root, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = rect.sizeDelta = Vector2.zero;
        var mount = new UnityWindowMount(rect, "Window content", font, lifetime, size => rect.sizeDelta = size);
        content(mount);
    }

    protected override void OnClose() => lifetime?.Dispose();
}
