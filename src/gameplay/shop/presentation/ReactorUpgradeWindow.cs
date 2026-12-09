using System;
using System.Collections.Generic;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using ReactorGraph = ProbablyOverhaul.Machines.ReactorUpgradeGraph;

namespace ProbablyOverhaul.Unity;

internal sealed class ReactorUpgradeWindow : IWindow, IWindowFocus, IPositionedWindow, ILanguageRoot
{
    private const float NodeWidth = 178f;
    private const float NodeHeight = 112f;
    private const float GapX = 28f;
    private const float GapY = 16f;
    private const float LineThickness = 4f;
    private const float LockedAlpha = 0.6f;

    private static readonly Color CardBg = new(0.92f, 0.88f, 0.78f, 0.96f);
    private static readonly Color CardBorder = new(0.42f, 0.36f, 0.28f, 1f);
    private static readonly Color BarTrack = new(0.28f, 0.25f, 0.20f, 0.35f);
    private static readonly Color BarFill = new(0.32f, 0.66f, 0.36f, 1f);
    private static readonly Color LinkOff = new(0.45f, 0.40f, 0.32f, 0.65f);
    private static readonly Color LinkOn = new(0.32f, 0.66f, 0.36f, 1f);

    private sealed class NodeView
    {
        internal ReactorUpgradeNode Node;
        internal CanvasGroup Group;
        internal TMP_Text Name;
        internal TMP_Text Progress;
        internal Image Fill;
        internal Button UpgradeButton;
        internal TMP_Text ButtonLabel;
    }

    private sealed class LinkView
    {
        internal ReactorUpgradeNode From;
        internal readonly List<Image> Segments = new();
    }

    private readonly IGameItem owner;
    private readonly ILocalReactor model;
    private readonly IReadOnlyDictionary<string, TextRef> labels;
    private readonly List<NodeView> nodeViews = new();
    private readonly List<LinkView> linkViews = new();
    private UnityShopScene scene;
    private PaperFormControls art;
    private TMP_Text title, pointsLabel, energyLabel;
    private IDisposable language;
    private Action infoListener;

    public RectTransform Surface { get; private set; }

    private ReactorUpgradeWindow(IGameItem item, IReadOnlyDictionary<string, TextRef> labels)
    {
        owner = item;
        model = item.Get<ILocalReactor>();
        this.labels = labels;
    }

    internal static ItemWindowBuilder Bind(IReadOnlyDictionary<string, TextRef> labels) =>
        item => new ItemHostedWindow(new ReactorUpgradeWindow(item, labels)) { OpenBesideItem = false };

    public void Mount(WindowHost host)
    {
        scene = (UnityShopScene)host.Scene;
        var previous = scene.ReactorEditor;
        Vector2? position = previous?.Surface.anchoredPosition;
        if (previous != null) host.Close(previous);
        scene.ReactorEditor = this;
        art = scene.PaperForm;

        var graphSize = ComputeGraphSize();
        var form = art.Create(host, this, new Vector2(graphSize.x + 56f, graphSize.y + 150f));
        Surface = form.Surface;
        if (position.HasValue) Surface.anchoredPosition = position.Value;
        title = form.Title;

        pointsLabel = art.AddLabel(form.Body);
        energyLabel = art.AddLabel(form.Body);

        var graph = CreateGraphArea(form.Body, graphSize);
        BuildLinks(graph);
        BuildNodes(graph);

        infoListener = scene.CoalesceUi(() => { if (Surface != null) Refresh(); });
        owner.Components.InformationChanged += infoListener;
        language = scene.Session.Texts.MountRoot(this);
        if (owner.TryGet<IItemInteractionSounds>(out var sounds)) Play(sounds.Open);
    }

    private static Vector2 CellPosition(int cx, int cy) =>
        new(cx * (NodeWidth + GapX), cy * (NodeHeight + GapY));

    private static Vector2 CellCenter(int cx, int cy) =>
        CellPosition(cx, cy) + new Vector2(NodeWidth * 0.5f, NodeHeight * 0.5f);

    private static Vector2 ComputeGraphSize()
    {
        int cols = 1, rows = 1;
        foreach (var node in ReactorGraph.Nodes)
        {
            cols = Math.Max(cols, node.CellX + 1);
            rows = Math.Max(rows, node.CellY + 1);
        }
        return new Vector2(cols * NodeWidth + (cols - 1) * GapX, rows * NodeHeight + (rows - 1) * GapY);
    }

    private static void PlaceTopLeft(RectTransform rect, Vector2 topLeft, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(topLeft.x, -topLeft.y);
        rect.sizeDelta = size;
    }

    private static RectTransform CreateGraphArea(RectTransform parent, Vector2 size)
    {
        var rect = new GameObject("ReactorGraph", typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        var layout = rect.gameObject.AddComponent<LayoutElement>();
        layout.minWidth = layout.preferredWidth = size.x;
        layout.minHeight = layout.preferredHeight = size.y;
        layout.flexibleWidth = layout.flexibleHeight = 0f;
        return rect;
    }

    private void BuildLinks(RectTransform graph)
    {
        foreach (var target in ReactorGraph.Nodes)
        {
            for (int i = 0; i < target.ConnectedFrom.Count; i++)
            {
                var source = ReactorGraph.Find(target.ConnectedFrom[i]);
                if (source == null) continue;
                var link = new LinkView { From = source };
                var a = CellCenter(source.CellX, source.CellY);
                var b = CellCenter(target.CellX, target.CellY);
                var elbow = new Vector2(b.x, a.y);
                var fromRect = new Rect(CellPosition(source.CellX, source.CellY), new Vector2(NodeWidth, NodeHeight));
                var toRect = new Rect(CellPosition(target.CellX, target.CellY), new Vector2(NodeWidth, NodeHeight));
                AddTrimmedSegment(link, graph, a, elbow, fromRect, toRect);
                AddTrimmedSegment(link, graph, elbow, b, fromRect, toRect);
                linkViews.Add(link);
            }
        }
    }

    private static void AddTrimmedSegment(LinkView link, RectTransform graph, Vector2 a, Vector2 b, Rect fromRect, Rect toRect)
    {
        if (a == b) return;
        if (!TrimToEdge(ref a, b, fromRect) || !TrimToEdge(ref a, b, toRect) ||
            !TrimToEdge(ref b, a, fromRect) || !TrimToEdge(ref b, a, toRect)) return;
        var img = new GameObject("Link", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        img.raycastTarget = false;
        img.rectTransform.SetParent(graph, false);
        var min = Vector2.Min(a, b);
        var delta = Vector2.Max(a, b) - min;
        float half = LineThickness * 0.5f;
        PlaceTopLeft(img.rectTransform, new Vector2(min.x - half, min.y - half),
            new Vector2(Math.Max(LineThickness, delta.x + LineThickness), Math.Max(LineThickness, delta.y + LineThickness)));
        link.Segments.Add(img);
    }

    private static bool TrimToEdge(ref Vector2 end, Vector2 other, Rect card)
    {
        if (!card.Contains(end)) return true;
        if (card.Contains(other)) return false;
        const float pad = 2f;
        if (Mathf.Approximately(end.y, other.y))
            end.x = other.x > end.x ? card.xMax + pad : card.xMin - pad;
        else
            end.y = other.y > end.y ? card.yMax + pad : card.yMin - pad;
        return true;
    }

    private void BuildNodes(RectTransform graph)
    {
        foreach (var node in ReactorGraph.Nodes)
        {
            var cardObj = new GameObject("Node_" + node.Id, typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            var cardRect = cardObj.GetComponent<RectTransform>();
            cardRect.SetParent(graph, false);
            PlaceTopLeft(cardRect, CellPosition(node.CellX, node.CellY), new Vector2(NodeWidth, NodeHeight));
            var border = cardObj.GetComponent<Image>();
            border.color = CardBorder;

            var inner = new GameObject("Inner", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            inner.SetParent(cardRect, false);
            inner.anchorMin = Vector2.zero;
            inner.anchorMax = Vector2.one;
            inner.offsetMin = new Vector2(2f, 2f);
            inner.offsetMax = new Vector2(-2f, -2f);
            inner.GetComponent<Image>().color = CardBg;

            var layout = inner.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(6, 6, 4, 4);
            layout.spacing = 3f;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var top = PaperFormControls.Row(inner, "Top", 6, TextAnchor.MiddleLeft);
            PaperFormControls.Size(top).preferredHeight = 36f;

            var iconImg = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            iconImg.rectTransform.SetParent(top, false);
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            var iconLayout = PaperFormControls.Size(iconImg.rectTransform);
            iconLayout.minWidth = iconLayout.preferredWidth = 30f;
            iconLayout.minHeight = iconLayout.preferredHeight = 30f;
            var sprite = ResolveNodeSprite(node);
            iconImg.sprite = sprite;
            iconImg.enabled = sprite != null;

            var nameText = art.AddLabel(top);
            nameText.enableAutoSizing = true;
            nameText.fontSizeMin = 9f;
            nameText.fontSizeMax = 14f;

            var barRoot = new GameObject("Bar", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            barRoot.SetParent(inner, false);
            barRoot.GetComponent<Image>().color = BarTrack;
            PaperFormControls.Size(barRoot).preferredHeight = 10f;

            var fillImg = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            fillImg.rectTransform.SetParent(barRoot, false);
            fillImg.rectTransform.anchorMin = Vector2.zero;
            fillImg.rectTransform.anchorMax = new Vector2(0f, 1f);
            fillImg.rectTransform.offsetMin = fillImg.rectTransform.offsetMax = Vector2.zero;
            fillImg.color = BarFill;
            fillImg.raycastTarget = false;

            var bottom = PaperFormControls.Row(inner, "Bottom", 4, TextAnchor.MiddleCenter);
            PaperFormControls.Size(bottom).preferredHeight = 30f;
            var progressText = art.AddLabel(bottom);
            PaperFormControls.Space(bottom);
            var captured = node;
            var button = art.AddButton(bottom, "+", () =>
            {
                if (model.TrySpendPoint(captured.Id)) Refresh();
            }, out var btnLabel);
            btnLabel.enableAutoSizing = true;
            btnLabel.fontSizeMin = 9f;
            btnLabel.fontSizeMax = 13f;
            var btnLayout = PaperFormControls.Size((RectTransform)button.transform);
            btnLayout.preferredWidth = 64f;
            btnLayout.preferredHeight = 26f;

            var hover = cardObj.AddComponent<ShopControlHover>();
            hover.Enter = () => scene.SetControlHint(TooltipFor(captured));
            hover.Exit = () => scene.SetControlHint(null);

            nodeViews.Add(new NodeView
            {
                Node = node,
                Group = cardObj.GetComponent<CanvasGroup>(),
                Name = nameText,
                Progress = progressText,
                Fill = fillImg,
                UpgradeButton = button,
                ButtonLabel = btnLabel
            });
        }
    }

    private Sprite ResolveNodeSprite(ReactorUpgradeNode node)
    {
        if (string.IsNullOrEmpty(node.IconAtlas) || string.IsNullOrEmpty(node.IconSprite)) return null;
        return scene.SceneVisuals.Assets?.GetSprite(new ShopSpriteReference(node.IconAtlas, node.IconSprite).Id);
    }

    private string NodeName(ReactorUpgradeNode node)
    {
        var label = labels[node.NameField];
        return string.IsNullOrEmpty(node.RankLabel) ? label.Value : label.Format(node.RankLabel);
    }

    private string TooltipFor(ReactorUpgradeNode node)
    {
        string desc = node.Effect switch
        {
            ReactorUpgradeEffect.Charge => labels["node_charge_desc"].Format(node.AmountPerLevel),
            ReactorUpgradeEffect.JunkLoss => labels["node_junk_desc"].Format(node.AmountPerLevel),
            ReactorUpgradeEffect.PowerOutput => labels["node_power_desc"].Format(100),
            ReactorUpgradeEffect.Generation => labels["node_generation_desc"].Format(node.AmountPerLevel),
            _ => labels["node_integrity_desc"].Format(node.AmountPerLevel)
        };
        if (!model.IsNodeAvailable(node.Id))
            desc = desc + "\n" + labels["unlock_rule"].Value;
        return desc;
    }

    private void Refresh()
    {
        if (Surface == null || owner.Lifecycle != ItemLifecycle.Alive) return;
        title.text = owner.DisplayName;
        pointsLabel.text = labels["points"].Format(model.UpgradePoints);
        int gen = model.ProvidesPower ? model.GenerationPerNight : 0;
        energyLabel.text = labels["energy"].Format(model.StoredEnergy, model.MaxStoredEnergy) + "  |  " + labels["generation"].Format(gen);

        foreach (var link in linkViews)
        {
            bool lit = model.GetNodeLevel(link.From.Id) >= link.From.MaxLevel;
            var color = lit ? LinkOn : LinkOff;
            foreach (var seg in link.Segments) seg.color = color;
        }
        foreach (var view in nodeViews)
        {
            int lv = model.GetNodeLevel(view.Node.Id);
            int max = view.Node.MaxLevel;
            bool unlocked = model.IsNodeAvailable(view.Node.Id);
            bool full = lv >= max;
            view.Name.text = NodeName(view.Node);
            view.Progress.text = lv + "/" + max;
            view.Fill.rectTransform.anchorMax = new Vector2(max > 0 ? (float)lv / max : 0f, 1f);
            view.Group.alpha = unlocked || lv > 0 ? 1f : LockedAlpha;
            view.UpgradeButton.interactable = model.CanSpendPoint(view.Node.Id);
            view.ButtonLabel.text = full ? "MAX" : "+1";
        }
    }

    void ILanguageRoot.OnLanguageChanged(LanguageChange _)
    {
        PaperFormControls.RefreshFont(art.Frame, "title", title);
        PaperFormControls.RefreshFont(art.Label, "text", pointsLabel);
        PaperFormControls.RefreshFont(art.Label, "text", energyLabel);
        foreach (var view in nodeViews)
        {
            PaperFormControls.RefreshFont(art.Label, "text", view.Name);
            PaperFormControls.RefreshFont(art.Label, "text", view.Progress);
            PaperFormControls.RefreshFont(art.Button, "text", view.ButtonLabel);
        }
        Refresh();
    }

    private void Play(ResourceId? sound)
    {
        if (sound.HasValue) scene.Audio.Channel<EffectsChannel>().Play(sound.Value);
    }

    public void BringToFront() => Surface.SetAsLastSibling();

    public void Unmount()
    {
        if (scene != null && scene.ReactorEditor == this) scene.ReactorEditor = null;
        if (infoListener != null && owner?.Components != null) owner.Components.InformationChanged -= infoListener;
        infoListener = null;
        var root = Surface;
        Surface = null;
        language?.Dispose();
        if (scene != null)
        {
            scene.SetControlHint(null);
            if (owner.Lifecycle == ItemLifecycle.Alive && owner.TryGet<IItemInteractionSounds>(out var sounds))
                Play(sounds.Close);
        }
        if (root) { root.gameObject.SetActive(false); Object.Destroy(root.gameObject); }
    }
}

public partial class UnityShopScene
{
    internal ReactorUpgradeWindow ReactorEditor { get; set; }
    internal ShopViewResources SceneVisuals => visuals;
}
