using System;
using TMPro;
using UnityEngine;

namespace ProbablyOverhaul.Presentation;

/// <summary>A live declaration on a scene or overlay. Dispose when replacing it or unmounting the scene.</summary>
public sealed class MountedElement : IDisposable
{
    private readonly WindowLifetime lifetime;
    public RectTransform Root { get; }
    private bool closed;
    internal MountedElement(RectTransform parent, WindowElement content, TMP_FontAsset font, WindowControlSkin skin,
        Func<string,string,string> translate, WindowChanges languageChanged, Func<bool> canInteract)
    {
        if (parent == null) throw new ArgumentNullException(nameof(parent));
        if (content == null) throw new ArgumentNullException(nameof(content));
        lifetime = new WindowLifetime(skin, canInteract, translate, languageChanged);
        var mount = new UnityWindowMount(parent,"UI content",font,lifetime,null);
        Root = mount.Root;
        try { content(mount); }
        catch { Dispose(); throw; }
    }
    public void Dispose()
    {
        if (closed) return;
        closed = true;
        try { lifetime.Dispose(); }
        finally
        {
            if (Root != null) { Root.gameObject.SetActive(false); UnityEngine.Object.Destroy(Root.gameObject); }
        }
    }
}

public static partial class WindowUI
{
    public static MountedElement Mount(RectTransform parent, WindowElement content, TMP_FontAsset font = null, WindowControlSkin skin = null,
        Func<string,string,string> translate = null, WindowChanges languageChanged = null, Func<bool> canInteract = null) =>
        new(parent, content, font, skin, translate, languageChanged, canInteract);

    public static WindowElement Button(WindowElement face, Action onClick, Sprite background = null)
    {
        if (face == null || onClick == null) throw new ArgumentNullException(face == null ? nameof(face) : nameof(onClick));
        return mount =>
        {
            var image = Image(mount.Root,background,background != null ? Color.white : Color.clear);
            BindInput(mount, image, onClick);
            var body = mount.Child("Button content",mount.SetSize);
            face(body); mount.SetSize(body.Size);
        };
    }
}
