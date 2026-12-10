using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;

namespace ProbablyOverhaul.Presentation;

public enum ShopTooltipTargetKind
{
    Item,
    Customer,
    Control
}

/// <summary>Top-level tooltip assembly request passed to the registered presenter slot.</summary>
public class ShopTooltipRequest
{
    private readonly Action renderDefault;
    private float? maxWidthOverride;
    private float? fontSizeOverride;
    private float? scaleOverride;

    public ShopTooltipTargetKind Kind { get; }
    public ShopSession Shop { get; }
    public ShopItemTooltip TooltipHost { get; }
    public IGameItem Item { get; }
    public ItemInfoView View { get; }
    public bool Unpaid { get; }
    public ShopVisit Visit { get; }
    public ResourceId? ControlId { get; }
    public string PlainHint { get; set; }
    public ItemInfoModifiers Modifiers { get; }
    public float ScrollDelta { get; }
    public Vector2 ScreenPoint { get; set; }
    public Vector2 PointerOffset { get; set; }
    public bool FollowPointer { get; set; }
    private ItemInfo extra;
    public ItemInfo Extra
    {
        get => extra;
        set { extra = value; PlainHint = null; }
    }
    public int ExtraVersion { get; set; }
    public bool Handled { get; set; }
    internal bool DefaultRendered { get; private set; }

    public float? MaxWidthOverride { get => maxWidthOverride; set => maxWidthOverride = value; }
    public float? FontSizeOverride { get => fontSizeOverride; set => fontSizeOverride = value; }
    public float? ScaleOverride { get => scaleOverride; set => scaleOverride = value; }

    public RectTransform Layer => TooltipHost?.Layer;
    public RectTransform Panel => TooltipHost?.Panel;
    public RectTransform Body => TooltipHost?.Body;
    public Canvas Canvas => TooltipHost?.Canvas;
    public float FontSize => TooltipHost?.Visuals != null && TooltipHost.Visuals.TooltipFontSize > 0f ? TooltipHost.Visuals.TooltipFontSize : 12f;
    public TextMeshProUGUI Label => TooltipHost?.Label;
    internal ShopItemInfoRows Rows => TooltipHost?.Rows;
    internal ShopItemInfoControls Controls => TooltipHost?.Controls;

    public ShopTooltipRequest(
        ShopTooltipTargetKind kind,
        ShopSession shop,
        ShopItemTooltip tooltipHost,
        Action renderDefault = null,
        IGameItem item = null,
        ItemInfoView view = ItemInfoView.Summary,
        bool unpaid = false,
        ShopVisit visit = null,
        ResourceId? controlId = null,
        string plainHint = null,
        ItemInfoModifiers modifiers = ItemInfoModifiers.None,
        float scrollDelta = 0f,
        Vector2 screenPoint = default,
        Vector2 pointerOffset = default,
        bool followPointer = true,
        ItemInfo extra = default,
        int extraVersion = 0)
    {
        Kind = kind;
        Shop = shop;
        TooltipHost = tooltipHost ?? throw new ArgumentNullException(nameof(tooltipHost));
        this.renderDefault = renderDefault;
        Item = item;
        View = view;
        Unpaid = unpaid;
        Visit = visit;
        ControlId = controlId;
        PlainHint = plainHint;
        Modifiers = modifiers;
        ScrollDelta = scrollDelta;
        ScreenPoint = screenPoint;
        PointerOffset = pointerOffset;
        FollowPointer = followPointer;
        this.extra = extra;
        ExtraVersion = extraVersion;
    }

    public void RenderDefault()
    {
        if (TooltipHost != null)
        {
            TooltipHost.MaxWidthOverride = MaxWidthOverride;
            TooltipHost.FontSizeOverride = FontSizeOverride;
            TooltipHost.ScaleOverride = ScaleOverride;
        }
        DefaultRendered = true;
        if (renderDefault != null) renderDefault();
        else TooltipHost.Render(this);
    }
}

/// <summary>Extensible top-level presenter slot for shop tooltips.</summary>
public class TooltipPresenterDefinition : FunctionDefinition
{
    public HandlerSlot<Action<ShopTooltipRequest>> Assemble { get; }

    public TooltipPresenterDefinition(ResourceId id, Action<ShopTooltipRequest> assemble = null) : base(id)
    {
        if (id.Kind != "tooltip_presenter" || string.IsNullOrEmpty(id.Id))
            throw new ArgumentException("Expected a tooltip_presenter resource ID.", nameof(id));
        Assemble = DefineFunction(assemble ?? (static request => request.RenderDefault()), "assemble");
    }
}

public static class ShopTooltipPresenters
{
    public static readonly ResourceId Default = new(ResourceId.VanillaSource, "tooltip_presenter", "default");

    internal static void Configure(RegistrationPlan plan) =>
        plan.OnRegister(BuiltInFlows.TooltipPresenters, w => w.Register(new TooltipPresenterDefinition(Default)));
}
