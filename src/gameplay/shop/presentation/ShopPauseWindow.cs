using System;
using System.Collections.Generic;
using ProbablyOverhaul.Scenes;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal enum PauseAction { Resume, Menu, Exit, Hints, Options }
internal sealed class PauseLayout
{
    internal GameObject Panel;
    internal readonly List<(Button Button, PauseAction Action)> Buttons = new();
    internal readonly List<GameObject> VisibleChildren = new();
    internal Action ToggleHints, OpenSettings;
    internal Func<bool> CloseSettings;
}
internal sealed class ShopPauseWindow : IWindow, IWindowFocus
{
    private readonly WindowPanel panel;
    private readonly PauseLayout layout;
    private readonly UnityShopScene scene;
    private readonly Action leave;
    private RectTransform saveButton;
    internal ShopPauseWindow(PauseLayout layout, UnityShopScene scene, Action leave)
    { this.layout = layout; this.scene = scene; this.leave = leave; panel = new WindowPanel(layout.Panel); }
    public void Mount(WindowHost host)
    {
        panel.Mount(scene.WindowRoot, this);
        foreach (var child in layout.VisibleChildren) child.SetActive(true);
        foreach (var key in layout.Buttons)
        {
            WindowControls.Bind(key.Button, () => {
                host.Close(this);
                switch (key.Action)
                {
                    case PauseAction.Menu: leave(); break;
                    case PauseAction.Exit: Application.Quit(); break;
                    case PauseAction.Hints: layout.ToggleHints?.Invoke(); break;
                    case PauseAction.Options: layout.OpenSettings?.Invoke(); break;
                }
            });
            if (key.Action == PauseAction.Resume) EventSystem.current?.SetSelectedGameObject(key.Button.gameObject);
        }
        var art = scene.ViewResources;
        saveButton = Presentation.WindowUI.Box(scene.WindowRoot,"Save game",0,0,112,22);
        saveButton.anchorMin = saveButton.anchorMax = saveButton.pivot = Vector2.zero;
        saveButton.anchoredPosition = new Vector2(10,10);
        Presentation.WindowUI.Button(Presentation.WindowUI.Image(saveButton,art.ButtonNormal,Color.white),() => { host.Close(this); scene.Save(); });
        var label = Presentation.WindowUI.Label(Presentation.WindowUI.Stretch(saveButton,"Caption"),art.Font,12,TMPro.TextAlignmentOptions.Center);
        label.text = art.Ui("save")+" (F5)"; label.color = art.ButtonTextColor; label.raycastTarget = false;
        scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopWindows.PauseSound);
    }
    public void BringToFront() { panel.Focus(); if (saveButton) saveButton.SetAsLastSibling(); }
    public void Unmount()
    {
        foreach (var key in layout.Buttons) key.Button.onClick.RemoveAllListeners();
        if (saveButton) { saveButton.gameObject.SetActive(false); UnityEngine.Object.Destroy(saveButton.gameObject); }
        panel.Unmount(); scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopWindows.PauseSound);
    }
}
