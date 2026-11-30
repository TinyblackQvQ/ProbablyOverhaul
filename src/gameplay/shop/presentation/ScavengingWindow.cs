using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class ScavengingWindow : IWindow, Runtime.IUpdatable
{
    private readonly UnityShopScene scene;
    private readonly ShopPanelArtwork artwork;
    private RectTransform[] parts;
    private Button search;
    private readonly List<ItemComponents> containers = new();
    private bool dirty;
    private Shop.ShopGrid ground;
    private int wounds;
    private void Dirty() => dirty = true;
    internal ScavengingWindow(UnityShopScene scene,ShopPanelArtwork artwork) { this.scene = scene; this.artwork = artwork; }
    public void Mount(WindowHost host)
    {
        parts = artwork.Build(scene.TravelLayer);
        var panel = parts[0];
        panel.gameObject.AddComponent<PaperWindowLayout>().Bind(panel,scene.TravelLayer,1920);
        WindowInput.Bind(panel,this);
        if (panel.TryGetComponent<Image>(out var plate)) plate.raycastTarget = true;
        panel.gameObject.AddComponent<ShopPaperDrag>();
        Button Bind(string slot,System.Action action) =>
            WindowUI.Button(artwork.Slot(parts,slot).GetComponent<Image>(),action);
        search = Bind("search",() => { scene.Session.TryDoOutingActivity(); Refresh(); });
        Bind("return",scene.RequestReturn);
        ground = scene.Session.OutingGround;
        ground.LayoutChanged += Dirty;
        scene.Session.Player.Carry.Changed += Dirty;
        Refresh();
    }
    public void OnUpdate(double seconds)
    {
        if (dirty || wounds != scene.Session.Player.WoundState) Refresh();
    }
    private void Refresh()
    {
        dirty = false;
        wounds = scene.Session.Player.WoundState;
        foreach (var old in containers) old.InformationChanged -= Dirty;
        containers.Clear();
        foreach (var item in scene.Session.OutingItems())
            if (item.Components.Contents != null) { containers.Add(item.Components); item.Components.InformationChanged += Dirty; }
        var activity = scene.Session.CurrentDestination.Activity;
        using var lines = activity.Describe(scene.Session).GetEnumerator();
        foreach (string key in new[] { "attempts","minor","major" })
            artwork.Slot(parts,key).GetComponent<TMP_Text>().text = lines.MoveNext() ? lines.Current.Resolve(scene.Session.Text) : "";
        search.interactable = activity.Available(scene.Session);
    }
    public void Unmount()
    {
        if (parts == null) return;
        ground.LayoutChanged -= Dirty;
        scene.Session.Player.Carry.Changed -= Dirty;
        foreach (var old in containers) old.InformationChanged -= Dirty;
        containers.Clear();
        parts[0].gameObject.SetActive(false);
        Object.Destroy(parts[0].gameObject); parts = null;
    }
}
