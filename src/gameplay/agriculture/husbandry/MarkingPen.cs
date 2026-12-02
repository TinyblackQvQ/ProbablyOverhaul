using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Unity.Visuals;
using UnityEngine;

namespace ProbablyOverhaul.Agriculture;

public interface IMarkingPen : IItemComponent
{
    /// <summary>Null selects the eraser.</summary>
    AnimalInk? Ink { get; }
    void Select(AnimalInk? ink);
}

internal sealed class MarkingPen : ItemComponent, IMarkingPen, IItemTargetTool, IItemInfoProvider, IItemStateComponent
{
    private static readonly ResourceId markSound = new("ps", "sound", "click_vintage");
    private static readonly string[] modes = { "red", "purple", "green", "blue", "orange", "eraser" };
    private static readonly int[] rgb = { 12472652, 10312861, 5538048, 31927, 11362567 };
    private static Color32 ColorOf(AnimalInk ink)
    {
        int value = rgb[(int)ink];
        return new Color32((byte)(value >> 16), (byte)(value >> 8), (byte)value, 255);
    }
    private readonly TextRef tooltip;
    private readonly TextRef[] names;
    private MarkingPen(TextRef tooltip, TextRef[] names) { this.tooltip = tooltip; this.names = names; }
    internal static void Register(ItemWriter writer)
    {
        var id = StockItem.Item("marking_pen");
        var texts = writer.Texts.ForSource(id.Source);
        var names = Array.ConvertAll(modes, key => texts.Bind(id, key, char.ToUpperInvariant(key[0]) + key.Substring(1)));
        var tooltip = texts.Bind(id, "ink", "Ink: {0}");
        var handling = new ItemHandlingSound(new ResourceId("ps", "sound", "plastic_container_drag"),
            new ResourceId("ps", "sound", "plastic_container_drop"));
        var definition = StockItem.Define(writer, "marking_pen", "Marking Pen", 50, "Items/items_husbandry", "marking_pen", 2, 1, b =>
        {
            var pen = new MarkingPen(tooltip, names);
            b.Add<IItemHandlingSound>(handling);
            b.Add<IMarkingPen>(pen);
            b.Add<IItemTargetTool>(pen);
            b.Add<IItemInfoProvider>(pen);
        }, "toolbox_item", "dossier_item");
        writer.SetContentWindowBuilder(definition.Id, item =>
        {
            var pen = item.Get<IMarkingPen>();
            var captions = Array.ConvertAll(names, name => new WindowCaption(_ => name.Value));
            var colors = new Color?[modes.Length];
            for (int i = 0; i < rgb.Length; i++)
                colors[i] = Color.Lerp(ColorOf((AnimalInk)i), new Color32(196,196,176,255), .35f);
            var selected = new WindowValue<int>(() => (int?)pen.Ink ?? rgb.Length, HusbandryWindows.ItemChanges(item));
            return new ItemPanelWindow(WindowUI.Column(4,
                WindowUI.ReactiveText<string>("mech_marking_pen_label_ink", (m,key) => m.Translate("Mechanic", key)),
                WindowUI.RadioGroup(captions, selected, i => pen.Select(i == rgb.Length ? null : (AnimalInk)i), colors)));
        });
    }
    public AnimalInk? Ink { get; private set; } = AnimalInk.Red;
    public void Select(AnimalInk? ink)
    {
        Owner?.Runtime?.RequireMainThread();
        if (ink.HasValue && (uint)ink.Value >= rgb.Length) throw new ArgumentOutOfRangeException(nameof(ink));
        if (Ink == ink) return;
        Ink = ink;
        MarkDataChanged();
    }
    public bool CanUseOn(IGameItem target) =>
        Owner?.Components.Possession is { } owner && owner.Contains(target) && target.TryGet<IAnimalMark>(out _);
    public bool TryUseOn(IGameItem target)
    {
        if (!CanUseOn(target)) return false;
        var animal = target.Get<IAnimalMark>();
        animal.SetInk(animal.Ink == Ink ? null : Ink);
        ItemSound.Play(Owner, markSound);
        return true;
    }
    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output) =>
        output.Add(new ItemInfoEntry(tooltip.Format(names[(int?)Ink ?? rgb.Length].Value)));
    public string StateKey => "ps::component/marking_pen";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["ink"] = (int?)Ink };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["ink"]?.Type is not (JTokenType.Integer or JTokenType.Null)) throw new ArgumentException("Invalid pen state.");
        Select((AnimalInk?)data.Value<int?>("ink"));
    }

    internal static readonly IRenderAssets AnimalLayers = BuildLayers();
    private static IRenderAssets BuildLayers()
    {
        var art = new ItemVisualBuilder();
        art.AddLayer("animal_mark", new MarkLayer());
        art.Layer("animal_mark").BindState(item => item.Get<AnimalIdentity>());
        return art.Build();
    }
    private sealed class MarkLayer : IRenderable
    {
        public RenderLayerContent Resolve(IGameItem item, IRenderState state)
        {
            if (((AnimalIdentity)state).Ink is not AnimalInk ink) return default;
            var shape = item.Shape;
            float w = shape.Grid.Width * 16f, h = shape.Grid.Height * 16f;
            bool left = shape.Rotation is 0 or 1, top = shape.Rotation is 0 or 3;
            return new RenderLayerContent(Texture2D.whiteTexture,
                new Rect(left ? 2 / w : 1 - 7 / w, top ? 1 - 7 / h : 2 / h, 5 / w, 5 / h)).WithTint(ColorOf(ink));
        }
    }
}
