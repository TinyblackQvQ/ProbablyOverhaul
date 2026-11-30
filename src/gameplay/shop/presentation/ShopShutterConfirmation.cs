using System;
using ProbablyOverhaul.Scenes;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class ConfirmationLayout
{
    internal GameObject Panel;
    internal (Button Button, bool Accept)[] Buttons;
}

internal sealed class ShopShutterConfirmation : IWindow, IWindowFocus
{
    private readonly ConfirmationLayout view;
    private readonly WindowPanel panel;
    private readonly RectTransform layer;
    private readonly Action confirm;
    internal ShopShutterConfirmation(ConfirmationLayout view, RectTransform layer, Action confirm)
    { this.view = view; this.layer = layer; this.confirm = confirm; panel = new WindowPanel(view.Panel); }
    public void Mount(WindowHost host)
    {
        panel.Mount(layer, this);
        foreach (var entry in view.Buttons)
            WindowControls.Bind(entry.Button, () => { host.Close(this); if (entry.Accept) confirm(); });
    }
    public void BringToFront() => panel.Focus();
    public void Unmount()
    {
        foreach (var entry in view.Buttons) entry.Button.onClick.RemoveAllListeners();
        panel.Unmount();
    }
}
