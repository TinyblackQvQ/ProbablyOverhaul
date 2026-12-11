using ProbablyOverhaul.Shop;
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
    private Scavenging.ScavengingRisk rules;
    private Scavenging.ScavengingConditions site;
    private void SiteChanged<T>(T before, T after) => Dirty();
    private long languageRevision;
    private bool dirty;
    private Scavenging.IScavengingInjuries injuries;
    private void WoundChanged(Scavenging.WoundCondition before, Scavenging.WoundCondition after) => Dirty();
    private void Dirty() => dirty = true;
    internal ScavengingWindow(UnityShopScene scene,ShopPanelArtwork artwork) { this.scene = scene; this.artwork = artwork; }
    public void Mount(WindowHost host)
    {
        parts = artwork.Build(scene.TravelLayer);
        var panel = parts[0];
        panel.gameObject.AddComponent<PaperWindowLayout>().Bind(panel,scene.TravelLayer,1920);
        WindowInput.BindSurface(panel,this);
        panel.gameObject.AddComponent<ShopPaperDrag>();
        Button Bind(string slot,System.Action action) =>
            WindowUI.Button(artwork.Slot(parts,slot).GetComponent<Image>(),action);
        search = Bind("search",() => { scene.Session.Get<ShopTravel>().TryDoOutingActivity(); Refresh(); });
        Bind("return",scene.RequestReturn);
        rules = scene.Session.Player.Get<Scavenging.ScavengingRisk>();
        rules.Changed += Dirty;
        site = scene.Session.Get<Scavenging.ScavengingConditions>();
        site.ExtraAttempts.Changed += SiteChanged;
        site.RiskMultiplier.Changed += SiteChanged;
        if (scene.Session.Player.TryGet(out injuries)) injuries.Wound.Changed += WoundChanged;
        Refresh();
    }
    public void OnUpdate(double seconds)
    {
        if (dirty || languageRevision != scene.Session.Texts.Revision) Refresh();
    }
    private void Refresh()
    {
        dirty = false;
        languageRevision = scene.Session.Texts.Revision;
        var activity = scene.Session.Get<ShopTravel>().CurrentDestination.Activity;
        using var lines = activity.Describe(scene.Session).GetEnumerator();
        foreach (string key in new[] { "attempts","minor","major" })
            artwork.Slot(parts,key).GetComponent<TMP_Text>().text = lines.MoveNext() ? lines.Current.Resolve(scene.Session.Text) : "";
        search.interactable = activity.Available(scene.Session);
    }
    public void Unmount()
    {
        if (parts == null) return;
        if (rules != null) rules.Changed -= Dirty;
        if (site != null)
        {
            site.ExtraAttempts.Changed -= SiteChanged;
            site.RiskMultiplier.Changed -= SiteChanged;
        }
        if (injuries != null) injuries.Wound.Changed -= WoundChanged;
        parts[0].gameObject.SetActive(false);
        Object.Destroy(parts[0].gameObject); parts = null;
    }
}
