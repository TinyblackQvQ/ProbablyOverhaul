using ProbablyOverhaul.Players;
using ProbablyOverhaul.Shop;
using System;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

internal sealed class NightServiceWindow : IWindow, IWindowFocus, Runtime.IUpdatable
{
    private readonly UnityShopScene scene;
    private readonly Action rest;
    private TradeTabletWidgets frame;
    private WindowHost host;
    private long shownBalance, shownQuoteRevision;
    internal NightServiceWindow(UnityShopScene scene, Action rest) { this.scene = scene; this.rest = rest; }
    public void Mount(WindowHost host)
    {
        this.host = host;
        frame = scene.ViewResources.TradeTablet.Build(scene.WindowRoot);
        var rect = frame.Root;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f,.5f);
        var paper = rect.gameObject.AddComponent<PaperWindowLayout>();
        paper.Bind(rect,scene.WindowRoot,1920);
        WindowInput.BindSurface(rect,this);
        frame.BindDrag(() => host.Focus(this));
        WindowControls.Bind(frame.closeButton, () => { scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.PanelBack); host.Close(this); });
        int zoom = 0;
        WindowControls.Bind(frame.resizeButton, () => { zoom = (zoom + 1) % 3; paper.SetZoom(zoom == 0 ? 1 : zoom == 1 ? .5f : .75f); });
        frame.clientSubtitle.gameObject.SetActive(false); frame.bargainButton.gameObject.SetActive(false);
        frame.confirmRoot.SetActive(false); frame.Root.gameObject.SetActive(true);
        Draw();
    }
    private void Draw()
    {
        var shop = scene.Session;
        string T(string key) => shop.Text("UI",key);
        frame.clientName.text = T("ui_end_day");
        frame.sectionHeader.text = T("ui_endofday_info");
        foreach (var group in new[] { frame.content, frame.footer, frame.buttonHost }) TradeTabletWidgets.Clear(group);
        shownBalance = shop.Player.Get<IPlayerWallet>().Balance;
        shownQuoteRevision = shop.Get<ShopNightServices>().NightServiceQuoteRevision;
        var quotes = shop.Get<ShopNightServices>().QuoteNightServices(true, out decimal total);
        foreach (var quote in quotes)
        {
            var service = quote.Service;
            frame.ServiceRow(service.Name.Resolve(shop.Text), frame.Credits(quote.Cost), quote.Selected, service.Mandatory ? null : () =>
            {
                if (shop.Get<ShopNightServices>().SelectNightService(service, !quote.Selected))
                {
                    scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.PanelButton);
                    Draw();
                }
            });
            service.DescribeBill.Value(shop, quote.Paid, (label, value) => frame.Detail(label.Resolve(shop.Text), value));
        }
        frame.Footer(0,T("ui_nego_your_funds"),frame.Credits(shop.Player.Get<IPlayerWallet>().Balance));
        frame.Footer(35,T("ui_nego_total"),frame.Credits((long)Math.Min(total,long.MaxValue)),total > shop.Player.Get<IPlayerWallet>().Balance ? frame.Red : null);
        frame.ActionButton(frame.buttonHost,153,T("ui_end_day"),() => { scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.PanelBack); host.Close(this); rest(); },shop.CanEndDay && total <= shop.Player.Get<IPlayerWallet>().Balance);
        frame.Layout(true);
    }
    public void OnUpdate(double seconds)
    {
        if (shownBalance != scene.Session.Player.Get<IPlayerWallet>().Balance || shownQuoteRevision != scene.Session.Get<ShopNightServices>().NightServiceQuoteRevision) Draw();
    }
    public void BringToFront() => frame.Root.SetAsLastSibling();
    public void Unmount() { frame.Root.gameObject.SetActive(false); UnityEngine.Object.Destroy(frame.Root.gameObject); }
}
