using System.Collections.Generic;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

using ProbablyOverhaul.Scenes;
using TMPro;
using System;

namespace ProbablyOverhaul.Unity;

internal sealed class ReputationRow
{
    internal Transform transform;
    internal GameObject gameObject => transform.gameObject;
    internal TMP_Text reputationTitle, reputationNumber, reputationStatus;
    internal Image Positive, Negative;
}
internal sealed class ReputationLayout
{
    internal GameObject uiPanel;
    internal GameObject[] SampleRows;
    internal TMP_Text perkTitle, perkdescription, perkFlavorText, perkStatus, perkProgress;
    internal Sprite spriteStar, spriteHappy, spriteSmile, spriteSad, spriteAngry, spriteSkull;
    internal Func<ReputationRow> Row;
    internal Func<Transform, (RectTransform Root, Image Icon)> Marker;
    internal Button[] Close;
    internal Func<string, string> Quote;
}

internal sealed class ShopReputationWindow : IWindow, IWindowFocus
{
    private readonly ReputationLayout art;
    private readonly RectTransform layer;
    private readonly ShopSession shop;
    private readonly WindowPanel panel;
    private Audio.EffectsChannel effects;
    private readonly List<(ReputationStanding Standing, Action<ReputationStanding, double, double> Update)> bindings = new();
    private readonly List<GameObject> rows = new();
    internal ShopReputationWindow(ReputationLayout art, RectTransform layer, ShopSession shop)
    {
        this.art = art; this.layer = layer; this.shop = shop;
        panel = new WindowPanel(art.uiPanel);
    }
    public void Mount(WindowHost host)
    {
        foreach (var close in art.Close)
        {
            close.onClick = new Button.ButtonClickedEvent(); close.onClick.AddListener(() => host.Close(this));
        }
        panel.Mount(layer, this);
        effects = ((UnityShopScene)host.Scene).Audio.Channel<Audio.EffectsChannel>();
        effects.Play(ShopSounds.PanelButton);
        foreach (var sample in art.SampleRows) sample.SetActive(false);
        art.perkTitle.text = art.perkdescription.text = art.perkFlavorText.text = "";
        art.perkStatus.text = art.perkProgress.text = "";
        foreach (var faction in shop.Catalog.Factions)
        {
            if (faction.Visible?.Invoke(shop) == false) continue;
            var standing = shop.Player.Reputation.ForFaction(faction.Id);
            var row = art.Row();
            rows.Add(row.gameObject);
            row.reputationTitle.text = faction.Name.Resolve(shop.Text);
            if (ColorUtility.TryParseHtmlString("#" + faction.TitleColor, out var color)) row.reputationTitle.color = color;
            void Update(ReputationStanding _, double previous, double value)
            {
                row.reputationNumber.text = value.ToString("F2") + "/200";
                row.reputationStatus.text = shop.Text("Mechanic", Status((int)value));
                int amount = (int)value;
                row.Positive.gameObject.SetActive(amount > 0); row.Negative.gameObject.SetActive(amount <= 0);
                (amount > 0 ? row.Positive : row.Negative).rectTransform.sizeDelta = new Vector2(24, BarHeight(Math.Abs(amount)));
            }
            Update(standing, standing.Amount, standing.Amount);
            standing.Changed += Update;
            bindings.Add((standing, Update));
            foreach (var rank in faction.Ranks)
            {
                var marker = art.Marker(row.transform);
                int at = rank.Threshold;
                marker.Icon.sprite = at >= 100 ? art.spriteStar : at >= 50 ? art.spriteHappy : at >= 0 ? art.spriteSmile :
                    at >= -50 ? art.spriteSad : at > -100 ? art.spriteAngry : art.spriteSkull;
                marker.Root.anchoredPosition = new Vector2(-19, BarHeight(at));
                var hint = marker.Root.gameObject.AddComponent<ReputationRankHint>();
                hint.Show = () =>
                {
                    art.perkTitle.text = rank.Name.Value + " " + shop.Text("UI", rank.Active(standing.Amount) ? "ui_rep_active" : "ui_rep_inactive") + " " + at + "/200";
                    art.perkdescription.text = rank.Description;
                    art.perkFlavorText.text = art.Quote(rank.Flavor.Value);
                    art.perkStatus.text = art.perkProgress.text = "";
                };
            }
        }
    }
    private static float BarHeight(int amount) => .655f * amount;
    private static readonly string[] Positive = { "neutral", "known", "established", "recognized", "dependable", "recommended", "trusted", "highly_rated", "renowned", "esteemed", "prestigious" };
    private static readonly string[] Negative = { "neutral", "inconsistent", "disfavored", "unreliable", "shady", "dubious", "questionable", "notorious", "disreputable", "avoided", "boycotted" };
    private static string Status(int value) => "rep_" + (value <= -150 ? "blacklisted" : value < 0 ?
        Negative[Math.Min(10, -value / 10)] : Positive[Math.Min(10, value / 10)]);
    public void BringToFront() => panel.Focus();
    public void Unmount()
    {
        effects?.Play(ShopSounds.PanelButton);
        effects = null;
        foreach (var close in art.Close) close.onClick.RemoveAllListeners();
        foreach (var b in bindings) b.Standing.Changed -= b.Update;
        bindings.Clear();
        foreach (var obj in rows) { obj.SetActive(false); UnityEngine.Object.Destroy(obj); }
        rows.Clear();
        panel.Unmount();
        foreach (var sample in art.SampleRows) sample.SetActive(true);
    }
}
internal sealed class ReputationRankHint : MonoBehaviour, IPointerEnterHandler
{
    internal Action Show;
    public void OnPointerEnter(PointerEventData data) => Show();
}
