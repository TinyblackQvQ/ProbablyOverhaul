using ProbablyOverhaul.Players;
using ProbablyOverhaul.Content;
using System;
using System.Collections.Generic;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class CommissaryWindow : IWindow, Runtime.IUpdatable
{
    private readonly UnityShopScene scene;
    private RectTransform frame;
    private TMP_Text balance;
    private int shownBalance, shownRevision;
    private readonly List<(CommissaryProduct Product, TMP_Text Stock, Button Buy)> rows = new();
    internal CommissaryWindow(UnityShopScene scene) { this.scene = scene; }
    public void Mount(WindowHost host)
    {
        var shop = scene.Session;
        var art = scene.ViewResources;
        var body = WindowUI.Box(scene.TravelLayer, "Commissary", 0, 0, 320, 64 + shop.Catalog.Results.Get(BuiltInFlows.CommissaryProducts).Count * 24);
        TMP_Text Label(RectTransform slot, string text)
        {
            var label = WindowUI.Label(slot, art.Font, 13, TextAlignmentOptions.Center);
            label.color = art.TextColor; label.raycastTarget = false; label.text = text;
            return label;
        }
        Button Button(string name, int x, int y, int width, string title, Action click)
        {
            var slot = WindowUI.Box(body, name, x, y, width, 22);
            var control = WindowUI.Button(WindowUI.Image(slot, art.ButtonNormal, Color.white), click);
            Label(WindowUI.Stretch(slot, "Caption"), title).color = art.ButtonTextColor;
            return control;
        }
        balance = Label(WindowUI.Box(body, "Balance", 0, 0, 320, 24), "");
        int y = 24;
        foreach (var p in shop.Catalog.Results.Get(BuiltInFlows.CommissaryProducts).Values)
        {
            var name = p.Name.Resolve(shop.Text);
            Label(WindowUI.Box(body, name, 0, y, 140, 22), name);
            var stock = Label(WindowUI.Box(body, "Stock", 140, y, 82, 22), "");
            var buy = Button(name, 224, y, 95, new Dialogue.DialogueText("Mechanic", "mech_commissary_token", p.Price).Resolve(shop.Text),
                () => { if (shop.Get<CommissaryInventory>().TryBuyProvision(p)) Refresh(); });
            rows.Add((p, stock, buy));
            y += 24;
        }
        Button("Redeem", 0, y, 155, shop.Texts.Bind(ShopWindows.Commissary,"redeem_stamps").Value, () => { shop.Get<CommissaryInventory>().RedeemCommissaryStamps(); Refresh(); });
        Button("Return", 165, y, 155, shop.Text("UI", "afterhour_return_action"), scene.RequestReturn);
        frame = new ShopFloatingWindow(scene.TravelLayer, body, art, shop.Get<ShopTravel>().CurrentDestination.Title.Resolve(shop.Text), null, fixedWindow:true).Root;
        frame.anchorMin = frame.anchorMax = frame.pivot = Vector2.one;
        frame.anchoredPosition = Vector2.zero; frame.gameObject.SetActive(true);
        WindowInput.Bind(frame, this);
        scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.PanelButton);
        Refresh();
    }
    private void Refresh()
    {
        var shop = scene.Session;
        shownBalance = shop.Player.Get<PlayerProperties>().Get(CommissaryStock.Credit);
        shownRevision = shop.Get<CommissaryInventory>().ProvisionRevision;
        balance.text = new Dialogue.DialogueText("Mechanic", "mech_commissary_token", shownBalance).Resolve(shop.Text);
        foreach (var row in rows)
        {
            row.Stock.text = new Dialogue.DialogueText("Mechanic", "mech_commissary_in_stock", shop.Get<CommissaryInventory>().CommissaryQuantity(row.Product)).Resolve(shop.Text);
            row.Buy.interactable = shop.Get<CommissaryInventory>().CanBuyProvision(row.Product);
        }
    }
    public void OnUpdate(double seconds)
    {
        var shop = scene.Session;
        if (shownRevision != shop.Get<CommissaryInventory>().ProvisionRevision || shownBalance != shop.Player.Get<PlayerProperties>().Get(CommissaryStock.Credit)) Refresh();
    }
    public void Unmount()
    {
        rows.Clear();
        if (!frame) return;
        scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.PanelBack);
        UnityEngine.Object.Destroy(frame.gameObject);
    }
}
