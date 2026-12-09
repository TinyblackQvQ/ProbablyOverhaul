using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using static ProbablyOverhaul.Presentation.WindowUI;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Filter, sorting and requested quantity belong to this opening. The machine owns the recipe and batch.</summary>
internal sealed partial class FinisherWindow
{
    private const int CatalogWidth = 125, ControlWidth = 136;
    private const int IconColumn = 15, VolumeColumn = 27, PriceColumn = 23;
    internal static readonly ShopSpriteReference SortAscending = new(new Resources.ResourceId("ps","sprite","interface/sort_ascending"));
    internal static readonly ShopSpriteReference SortDescending = new(new Resources.ResourceId("ps","sprite","interface/sort_descending"));
    private static readonly Color32 Ink = new(228,227,212,255), Muted = new(182,184,170,255);
    private enum Order { Price, Volume, Name }

    private sealed class Signal
    {
        private event Action Changed;
        internal void Listen(WindowMount mount, Action refresh)
        {
            Changed += refresh;
            mount.OnClose(() => Changed -= refresh);
        }
        internal void Raise() => Changed?.Invoke();
    }

    private readonly ChemicalFinisher machine;
    private readonly IInventoryWindowControls controls;
    private readonly LaboratoryText text;
    private readonly List<FinishingRecipe> visible = new();
    private readonly ItemCategoryDefinition[] categories;
    private readonly Signal catalog = new(), selection = new(), reveal = new(), data = new(), quantity = new();
    private int categoryIndex, amount = 1;
    private Order order;
    private bool descending;
    private FinishingRecipe selected;
    private FinishingPreview preview;
    private bool canMatch;

    internal static ItemWindowContent Build(ChemicalFinisher machine, IGameItem item) =>
        new ItemInventoryWindow(machine.Panel, null, machine.Texts.Get, controls => root =>
        {
            var view = new FinisherWindow(machine, item, controls, root);
            controls.SectionRow(MachineSection.Inventory(machine.Panel, 0), MachineSection.Inventory(machine.Panel, 1),
                MachineSection.Inventory(machine.Panel, 2), new MachineSection(_ => view.Catalog, "recipes", fillHeight:true),
                new MachineSection(_ => view.ControlPanel, "control", fillHeight:true))(root);
        });

    internal FinisherWindow(ChemicalFinisher machine, IGameItem item, IInventoryWindowControls controls, WindowMount root)
    {
        this.machine = machine;
        this.controls = controls;
        text = machine.Texts;
        ProduceCaption = new WindowCaption(_ => amount > 0 ? text["produce_count"].Format(amount) : text.Get("produce"), quantity.Listen);
        RequestedAmount = new WindowValue<float>(() => amount, quantity.Listen);
        categories = machine.Choices.SelectMany(r => machine.ProductDefinition(r).Categories)
            .Where(c => c.ShowInTooltip).Distinct().OrderBy(c => c.Id.FullId, StringComparer.Ordinal).ToArray();
        SortCatalog();
        RefreshMachine();
        Action refreshMachine = root.Coalesce(RefreshMachine);
        item.Components.InformationChanged += refreshMachine;
        root.OnClose(() => item.Components.InformationChanged -= refreshMachine);
        root.Lifetime.LanguageChanged?.Invoke(root, () =>
        {
            SortCatalog();
            RefreshMachine();
        });
    }

    private bool MatchesCategory(FinishingRecipe r) => categoryIndex == 0 ||
        machine.ProductDefinition(r).Categories.Contains(categories[categoryIndex - 1]);

    private void SortCatalog()
    {
        visible.Clear();
        foreach (var r in machine.Choices) if (MatchesCategory(r)) visible.Add(r);
        var names = (text["name"].Culture as CultureInfo ?? CultureInfo.CurrentCulture).CompareInfo;
        visible.Sort((a, b) =>
        {
            int diff = order switch
            {
                Order.Price => machine.ProductDefinition(a).DefaultUnitValue.CompareTo(machine.ProductDefinition(b).DefaultUnitValue),
                Order.Volume => a.Volume.CompareTo(b.Volume),
                _ => 0
            };
            if (diff == 0) diff = names.Compare(a.Name.Value, b.Name.Value);
            if (diff == 0) diff = string.CompareOrdinal(a.Id.FullId, b.Id.FullId);
            return descending ? -Math.Sign(diff) : diff;
        });
        catalog.Raise();
    }

    private void SetCategory(int index)
    {
        categoryIndex = index;
        SortCatalog();
        if (visible.Count != 0 && (selected == null || !MatchesCategory(selected))) machine.Select(visible[0].Id);
    }

    private void RefreshMachine()
    {
        if (machine.Busy) return;
        bool switched = selected != machine.Selected;
        var next = machine.Preview;
        bool match = machine.Match != null;
        if (!switched && ReferenceEquals(preview, next) && canMatch == match) return;
        selected = machine.Selected;
        preview = next;
        canMatch = match;
        amount = preview.Count == 0 ? 0 : Math.Clamp(switched ? 1 : amount, 1, preview.Count);
        if (switched)
        {
            if (selected != null && !MatchesCategory(selected)) { categoryIndex = 0; SortCatalog(); }
            selection.Raise();
        }
        data.Raise();
        quantity.Raise();
        if (switched) reveal.Raise();
    }

    private static WindowMount Place(WindowMount mount, string name, int x, int y, WindowElement element)
    {
        var child = mount.Child(name);
        child.Place(x, y);
        element(child);
        return child;
    }

    private static TMP_Text LabelAt(WindowMount mount, string name, float x, float y, float w, float h,
        float size = 5.5f, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, bool rich = false)
    {
        var label = Label(Box(mount.Root, name, x, y, w, h), mount.Font, size, align);
        label.color = Ink;
        label.enableWordWrapping = false;
        label.richText = rich;
        label.overflowMode = TextOverflowModes.Ellipsis;
        return label;
    }

    private void Catalog(WindowMount mount)
    {
        const int toggle = 17, category = 58, gap = 2;
        Place(mount, "Direction", 0, 0, IconButton(controls.ItemIcon(
            new WindowValue<ShopSpriteReference>(() => descending ? SortDescending : SortAscending, catalog.Listen),11,8),
            () => { descending = !descending; SortCatalog(); },toggle,16));
        var options = new WindowCaption[categories.Length + 1];
        options[0] = text.Caption("all_categories");
        for (int i = 0; i < categories.Length; ++i)
        {
            var option = categories[i];
            options[i+1] = new WindowCaption(_ => option.DisplayName);
        }
        Place(mount, "Filter", toggle + gap, 0,
            Dropdown(options, new WindowValue<int>(() => categoryIndex, catalog.Listen), SetCategory, category));
        int sortX = toggle + category + 2*gap;
        Place(mount, "Sort", sortX, 0, Dropdown(new[]{text.Caption("base_value"),text.Caption("volume"),text.Caption("name")},
            new WindowValue<int>(() => (int)order, catalog.Listen), index => { order = (Order)index; SortCatalog(); }, CatalogWidth-sortX));
        const int labelY = 17, listY = 28, listHeight = 64;
        void Header(string key, int x, int width, TextAlignmentOptions alignment)
        {
            var label = LabelAt(mount, key, x, labelY, width, 10, 4.6f, alignment);
            label.color = Muted;
            text.Caption(key).Watch(mount, value => label.text = value);
        }
        int volumeX = CatalogWidth - PriceColumn - VolumeColumn;
        Header("product", 2, volumeX-2, TextAlignmentOptions.MidlineLeft);
        Header("volume", volumeX, VolumeColumn, TextAlignmentOptions.MidlineRight);
        Header("base_value", CatalogWidth-PriceColumn, PriceColumn-2, TextAlignmentOptions.MidlineRight);
        Place(mount, "Recipes", 0, listY, ScrollList<FinishingRecipe>(() => visible, catalog.Listen, RecipeRow,
            CatalogWidth, listHeight, 1, new WindowValue<FinishingRecipe>(() => selected, reveal.Listen)));
        mount.SetSize(new Vector2(CatalogWidth,listY+listHeight));
    }

    private WindowElement RecipeRow(FinishingRecipe r) => mount =>
    {
        const int height = 13;
        var face = Image(mount.Root, null, Color.white);
        var button = Button(face, () => { if (mount.AcceptsInput) machine.Select(r.Id); });
        button.transition = UnityEngine.UI.Selectable.Transition.ColorTint;
        var stripe = Image(Box(mount.Root,"Selection",0,0,1,height),null,new Color32(176,203,164,255));
        void Paint()
        {
            bool active = selected == r;
            face.color = active ? new Color32(65,81,73,255) : new Color32(40,38,44,255);
            stripe.enabled = active;
        }
        selection.Listen(mount,Paint);
        Paint();
        Place(mount,"Product icon",2,1,controls.ItemIcon(r.Sprite,11,11));
        int volumeX = CatalogWidth - PriceColumn - VolumeColumn;
        var name = LabelAt(mount,"Product",IconColumn,0,volumeX-IconColumn-1,height);
        var volume = LabelAt(mount,"Volume",volumeX,0,VolumeColumn-2,height,5,TextAlignmentOptions.MidlineRight);
        volume.color = Muted;
        var price = LabelAt(mount,"Base value",CatalogWidth-PriceColumn,0,PriceColumn-2,height,5.5f,TextAlignmentOptions.MidlineRight);
        price.fontStyle = FontStyles.Bold;
        void Translate()
        {
            name.text = r.Name.Value;
            volume.text = (r.Volume / 1000m).ToString("0.###", r.Name.Culture) + " mL";
            price.text = Money(machine.ProductDefinition(r).DefaultUnitValue);
        }
        mount.Lifetime.LanguageChanged?.Invoke(mount,Translate);
        Translate();
        mount.SetSize(new Vector2(CatalogWidth,height));
    };

    private string Money(decimal value) => "€" + value.ToString("0", text["unit_value"].Culture);
}
