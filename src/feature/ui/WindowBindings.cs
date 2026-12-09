using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProbablyOverhaul.Presentation;

/// <summary>Register an invalidation callback for this opening. The registration owns its matching OnClose cleanup.</summary>
public delegate void WindowChanges(WindowMount mount, Action invalidate);

public class WindowValue<T>
{
    public Func<T> Read { get; }
    public WindowChanges Changes { get; }
    public WindowValue(Func<T> read, WindowChanges changes = null)
    {
        Read = read ?? throw new ArgumentNullException(nameof(read));
        Changes = changes;
    }
    public static implicit operator WindowValue<T>(T constant) => new(() => constant);

    public void Watch(WindowMount mount, Action<T> display)
    {
        bool drawn = false;
        T previous = default;
        void Refresh()
        {
            var next = Read();
            if (drawn && EqualityComparer<T>.Default.Equals(next, previous)) return;
            previous = next;
            drawn = true;
            display(next);
        }
        Changes?.Invoke(mount, mount.Coalesce(Refresh));
        Refresh();
    }
}

public class WindowCaption
{
    private readonly Func<WindowMount, string> read;
    private readonly WindowChanges changes;
    public WindowCaption(Func<WindowMount, string> read, WindowChanges changes = null)
    {
        this.read = read ?? throw new ArgumentNullException(nameof(read));
        this.changes = changes;
    }
    public static implicit operator WindowCaption(string value) => new(_ => value);
    public static WindowCaption Localized(string key, string table = "Mechanic") =>
        new(mount => mount.Translate(table, key));
    public void Watch(WindowMount mount, Action<string> show)
    {
        void Refresh() => show(read(mount));
        var queued = mount.Coalesce(Refresh);
        mount.Lifetime.LanguageChanged?.Invoke(mount, queued);
        changes?.Invoke(mount, queued);
        Refresh();
    }
}

/// <summary>Artwork for one window tree. Hosts may provide sprites from their own atlas.</summary>
public class WindowControlSkin
{
    public Action ClickSound { get; set; }
    public Sprite Button, ButtonHover, ButtonPressed, RadioOn, RadioOff, RadioOnHover, RadioOffHover, RadioPressed;
    public Sprite Track, Thumb, ThumbHover, ProgressFrame, Tab;
    public Sprite IndicatorFrame, IndicatorOn, IndicatorOff;
    public Color BodyText = new Color32(196,196,176,255), ButtonText = new Color32(41,35,52,255);
    public Color TrackColor = new Color32(41,34,52,255), FillColor = new Color32(121,116,110,255);
    public Color ProgressColor = new Color32(156,219,115,255);
}
