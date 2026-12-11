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

public class ReputationRow
{
    public Transform transform;
    public GameObject gameObject => transform.gameObject;
    public TMP_Text reputationTitle, reputationNumber, reputationStatus;
    public Image Positive, Negative;
}
public class ReputationLayout
{
    public GameObject uiPanel;
    public GameObject[] SampleRows;
    public RectTransform RowContainer;
    public ScrollRect RowScroll;
    public TMP_Text perkTitle, perkdescription, perkFlavorText, perkStatus, perkProgress;
    public Sprite spriteStar, spriteHappy, spriteSmile, spriteSad, spriteAngry, spriteSkull;
    public Func<ReputationRow> Row;
    public Func<Transform, (RectTransform Root, Image Icon)> Marker;
    public Button[] Close;
    public Func<string, string> Quote;
}

public class ShopReputationWindow : IWindow, IWindowFocus
{
    public static readonly Color DefaultTitleColor = new(0.16f, 0.16f, 0.16f, 1f);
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
            if (!faction.Visible.Value(shop)) continue;
            var standing = shop.Player.Get<PlayerReputation>().ForFaction(faction.Id);
            var row = art.Row();
            rows.Add(row.gameObject);
            row.reputationTitle.text = faction.Name.Resolve(shop.Text);
            row.reputationTitle.color = ResolveTitleColor(faction.TitleColor);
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
        RefreshRowScroll();
    }

    private void RefreshRowScroll()
    {
        var scroll = art.RowScroll;
        var container = art.RowContainer;
        if (scroll == null || container == null || scroll.viewport == null) return;
        LayoutRebuilder.ForceRebuildLayoutImmediate(container);
        float viewportWidth = scroll.viewport.rect.width;
        float preferred = MeasureRowWidth(container);
        float targetWidth = Math.Max(viewportWidth, preferred);
        container.sizeDelta = new Vector2(targetWidth, container.sizeDelta.y);
        container.anchoredPosition = Vector2.zero;
        scroll.StopMovement();
        scroll.horizontal = preferred > viewportWidth + 0.5f;
        scroll.horizontalNormalizedPosition = 0f;
        LayoutRebuilder.ForceRebuildLayoutImmediate(container);
    }

    private static float MeasureRowWidth(RectTransform container)
    {
        float preferred = LayoutUtility.GetPreferredWidth(container);
        if (container.TryGetComponent<HorizontalLayoutGroup>(out var group))
        {
            float sum = group.padding.left + group.padding.right;
            int visible = 0;
            for (int i = 0; i < container.childCount; i++)
            {
                if (container.GetChild(i) is not RectTransform child || !child.gameObject.activeSelf) continue;
                float width = LayoutUtility.GetPreferredWidth(child);
                if (width <= 0.5f) width = child.rect.width;
                sum += width;
                visible++;
            }
            if (visible > 1) sum += group.spacing * (visible - 1);
            preferred = Math.Max(preferred, sum);
        }
        return preferred;
    }

    /// <summary>Parses a faction hex color (with or without leading '#'), falling back to dark ink when missing or malformed.</summary>
    public static Color ResolveTitleColor(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return DefaultTitleColor;
        string trimmed = raw.Trim();
        if (trimmed[0] == '#') trimmed = trimmed.Substring(1);
        if (trimmed.Length is 3 or 4)
        {
            if (!TryHexNibble(trimmed[0], out int r) || !TryHexNibble(trimmed[1], out int g) || !TryHexNibble(trimmed[2], out int b))
                return DefaultTitleColor;
            int a = 15;
            if (trimmed.Length == 4 && !TryHexNibble(trimmed[3], out a)) return DefaultTitleColor;
            return new Color((r * 17) / 255f, (g * 17) / 255f, (b * 17) / 255f, (a * 17) / 255f);
        }
        if (trimmed.Length is 6 or 8)
        {
            if (!TryHexByte(trimmed, 0, out int r) || !TryHexByte(trimmed, 2, out int g) || !TryHexByte(trimmed, 4, out int b))
                return DefaultTitleColor;
            int a = 255;
            if (trimmed.Length == 8 && !TryHexByte(trimmed, 6, out a)) return DefaultTitleColor;
            return new Color(r / 255f, g / 255f, b / 255f, a / 255f);
        }
        return DefaultTitleColor;
    }

    private static bool TryHexNibble(char c, out int value)
    {
        if (c is >= '0' and <= '9') { value = c - '0'; return true; }
        if (c is >= 'a' and <= 'f') { value = 10 + (c - 'a'); return true; }
        if (c is >= 'A' and <= 'F') { value = 10 + (c - 'A'); return true; }
        value = 0;
        return false;
    }

    private static bool TryHexByte(string text, int offset, out int value)
    {
        if (TryHexNibble(text[offset], out int hi) && TryHexNibble(text[offset + 1], out int lo))
        {
            value = (hi << 4) | lo;
            return true;
        }
        value = 0;
        return false;
    }

    private static float BarHeight(int amount) => .655f * amount;
    private static readonly string[] Positive = { "neutral", "known", "established", "recognized", "dependable", "recommended", "trusted", "highly_rated", "renowned", "esteemed", "prestigious" };
    private static readonly string[] Negative = { "neutral", "inconsistent", "disfavored", "unreliable", "shady", "dubious", "questionable", "notorious", "disreputable", "avoided", "boycotted" };
    internal static string Status(int value) => "rep_" + (value <= -150 ? "blacklisted" : value < 0 ?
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
