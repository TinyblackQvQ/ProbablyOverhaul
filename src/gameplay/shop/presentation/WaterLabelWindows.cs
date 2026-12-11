using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Shop;
using System;
using System.Linq;
using System.Text;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scenes;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal abstract class ItemToolSheet : IWindow, IWindowFocus, IPositionedWindow
{
    protected readonly IGameItem target;
    protected UnityShopScene scene;
    protected WindowHost host;
    protected ShopPanelArtwork art;
    protected RectTransform[] parts;
    public RectTransform Surface => parts?[0];
    protected ItemToolSheet(IGameItem target) => this.target = target;
    protected abstract ShopPanelArtwork Artwork(ShopViewResources resources);
    protected virtual ResourceId CloseSound => ShopSounds.PanelButton;
    protected abstract void Draw();
    protected RectTransform Slot(string id) => art.Slot(parts,id);
    public void Mount(WindowHost owner)
    {
        host = owner; scene = (UnityShopScene)owner.Scene; art = Artwork(scene.ViewResources);
        if (art == null || !art.Slots.ContainsKey("close")) throw new InvalidOperationException("Missing item tool artwork.");
        parts = art.Build(scene.WindowRoot);
        WindowInput.BindSurface(Surface,this);
        Surface.gameObject.AddComponent<PaperWindowLayout>().Bind(Surface,scene.WindowRoot,1920);
        Surface.gameObject.AddComponent<ShopPaperDrag>().Focus = () => host.Focus(this);
        WindowUI.Button(Slot("close").GetComponent<Image>(),() => host.Close(this));
        target.Destroyed += Close;
        Draw();
    }
    private void Close(IGameItem _) => host.Close(this);
    public void BringToFront() => Surface.SetAsLastSibling();
    public virtual void Unmount()
    {
        scene.Audio.Channel<Audio.EffectsChannel>().Play(CloseSound);
        target.Destroyed -= Close;
        if (Surface) { Surface.gameObject.SetActive(false); UnityEngine.Object.Destroy(Surface.gameObject); }
        parts = null;
    }
}

internal sealed class WaterScannerWindow : ItemToolSheet, Runtime.IUpdatable
{
    protected override ResourceId CloseSound => ShopSounds.PanelClose;
    internal static readonly ResourceId PrintSound = new("ps","sound","tools/label");
    private readonly WaterScanner scanner;
    private int version;
    private Shop.ShopVisit visit;
    private bool mayDiscuss, customerStock;
    internal WaterScannerWindow(WaterScanner scanner,IGameItem item) : base(item) => this.scanner = scanner;
    protected override ShopPanelArtwork Artwork(ShopViewResources resources) => resources.WaterScanner;
    protected override void Draw()
    {
        scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.PanelBack);
        WindowUI.Button(Slot("match").GetComponent<Image>(),() =>
        {
            if (scanner.Match(target,scene.Session)) scene.Audio.Channel<Audio.EffectsChannel>().Play(PrintSound);
            Refresh();
        });
        WindowUI.Button(Slot("confront").GetComponent<Image>(),() =>
        {
            if (scanner.Confront(target,scene.Session)) scene.Audio.Channel<Audio.EffectsChannel>().Play(InspectionWindow.Exposed);
            Refresh();
        });
        Refresh();
    }
    public void OnUpdate(double elapsed)
    {
        if (version != target.Components.InformationVersion || visit != scene.Session.CurrentVisit || customerStock != VisitTradeStock.Contains(scene.Session.CurrentVisit, target) ||
            mayDiscuss != (scene.Session.Get<ShopCounterTrade>().CanDiscussTrade && !scene.Session.Get<DialogueSession>().IsActive)) Refresh();
    }
    private void Refresh()
    {
        var shop = scene.Session;
        string M(string key) => shop.Text("Mechanic",key);
        string Grade(int p) => M("mech_condition_"+WaterQualityLabel.Grades[WaterTestStrip.Band(p)]);
        var actual = scanner.Scan(target);
        var mix = target.Get<ILiquidContainer>().Contents;
        bool labeled = target.TryGet<IWaterQualityLabel>(out var label);
        Slot("tested").GetComponent<TMP_Text>().text = actual is int purity ? M("mech_tooltip_tested")+"\n"+(purity/100m).ToString("F2")+"%\n"+Grade(purity) : "";
        Slot("claimed").GetComponent<TMP_Text>().text = actual.HasValue && labeled ? M("mech_tooltip_labeled")+"\n"+Grade(label.DisplayPurity) : "";
        var lines = new StringBuilder();
        for (int i=0; i<mix.Catalog.Count; i++)
        {
            var kind = mix.Catalog.GetAt(i);
            int amount = mix.GetAmount(kind);
            if (amount == 0) continue;
            string key = "liquid_"+(kind.Id.Id == "microbe" ? "microbes" : kind.Id.Id);
            string name = M(key);
            string unit = amount >= 1000000 ? (amount/10000/100m).ToString("F2")+" L" :
                amount >= 1000 ? (amount/10/100m).ToString("F2")+" mL" : amount+" uL";
            lines.Append(name == key ? kind.Id.FullId : name).Append(": ").Append(unit).Append(" (")
                .Append((amount*100m/mix.Volume).ToString("F2")).AppendLine("%)");
        }
        Slot("composition").GetComponent<TMP_Text>().text = lines.ToString();
        Slot("match").gameObject.SetActive(scanner.CanMatch(target, shop));
        Slot("confront").gameObject.SetActive(scanner.CanConfront(target,shop));
        version = target.Components.InformationVersion; visit = shop.CurrentVisit; customerStock = VisitTradeStock.Contains(shop.CurrentVisit, target);
        mayDiscuss = shop.Get<ShopCounterTrade>().CanDiscussTrade && !shop.Get<DialogueSession>().IsActive;
    }
}

internal sealed class LabelPrinterWindow : ItemToolSheet
{
    private LabelSelection shared, previous;
    private readonly IGameItem[] batch;
    private readonly Func<IGameItem,bool> editable, useWriter;
    internal LabelPrinterWindow(IGameItem[] items, Func<IGameItem,bool> editable,Func<IGameItem,bool> useWriter) : base(items[0])
    { batch = items; this.editable = editable; this.useWriter = useWriter; }
    private bool Common(IEditableItemLabel candidate)
    {
        if (batch == null) return true;
        foreach (var item in batch)
            if (!LabelPrinter.Labels(item).Any(label => label.LabelId.Equals(candidate.LabelId))) return false;
        return true;
    }
    internal LabelPrinterWindow(IGameItem item) : base(item) { }
    protected override ShopPanelArtwork Artwork(ShopViewResources resources) => resources.LabelPrinter;
    protected override void Draw()
    {
        shared = LabelSelection.For(scene.Session.Player);
        previous = shared.Copy();
        var rows = Slot("rows");
        scene.ViewResources.ArrangeLabelRows(rows);
        void DrawRows()
        {
            foreach (Transform row in rows) { row.gameObject.SetActive(false); UnityEngine.Object.Destroy(row.gameObject); }
            foreach (var label in LabelPrinter.Labels(target)) if (Common(label)) AddRow(rows,label);
            RefreshRepeat();
        }
        var face = Slot("repeatFace").GetComponent<Image>();
        face.raycastTarget = true;
        WindowUI.Button(Slot("repeat"), face, () =>
        {
            if (!scene.Session.Player.HeldItems.Contains(target)) { host.Close(this); return; }
            if (batch == null) { if (!previous.Repeat(target)) return; }
            else
            {
                if (!batch.All(editable)) { host.Close(this); return; }
                bool applied = false;
                foreach (var item in batch)
                    if (!previous.Matches(item) && previous.CanRepeat(item) && useWriter(item) && item.Lifecycle == ItemLifecycle.Alive)
                        applied |= previous.Repeat(item);
                if (!applied) return;
                scene.RefreshAfterInventoryAction();
            }
            scene.Audio.Channel<Audio.EffectsChannel>().Play(WaterScannerWindow.PrintSound);
            DrawRows();
        });
        shared.Changed += OnRemembered;
        DrawRows();
    }
    private void OnRemembered(IGameItem source)
    {
        if (ReferenceEquals(target, source)) return;
        previous = shared.Copy();
        RefreshRepeat();
    }
    private void RefreshRepeat() => Slot("repeatGroup").gameObject.SetActive(previous.CanRepeat(target));
    private void AddRow(RectTransform parent,IEditableItemLabel label)
    {
        var layout = scene.ViewResources.LabelRow;
        var row = layout.Build(parent);
        RectTransform R(string id) => layout.Slot(row,id);
        var metrics = row[0].gameObject.AddComponent<LayoutElement>();
        metrics.preferredHeight = row[0].sizeDelta.y; metrics.preferredWidth = row[0].sizeDelta.x;
        scene.ViewResources.ArrangeLabelControls?.Invoke(R("dropdown").parent);
        R("title").GetComponent<TMP_Text>().text = label.Title.Resolve(scene.Session.Text);
        var toggle = R("toggle").gameObject.AddComponent<Toggle>();
        toggle.graphic = R("check").GetComponent<Graphic>(); toggle.targetGraphic = R("background").GetComponent<Graphic>();
        toggle.targetGraphic.raycastTarget = true;
        var scroll = R("template").gameObject.AddComponent<ScrollRect>();
        scroll.content = R("content"); scroll.viewport = R("viewport"); scroll.horizontal = false;
        if (layout.Slots.ContainsKey("bar") && layout.Slots.ContainsKey("handle"))
        {
            var bar = R("bar").gameObject.AddComponent<Scrollbar>(); bar.handleRect = R("handle"); bar.targetGraphic = bar.handleRect.GetComponent<Image>();
            bar.direction = Scrollbar.Direction.BottomToTop; scroll.verticalScrollbar = bar;
        }
        var menu = R("dropdown").gameObject.AddComponent<TMP_Dropdown>();
        menu.targetGraphic = R("dropdown").GetComponent<Image>(); menu.targetGraphic.raycastTarget = true;
        menu.template = R("template"); menu.captionText = R("caption").GetComponent<TMP_Text>(); menu.itemText = R("option").GetComponent<TMP_Text>();
        var options = label.Choices.Where(option => batch == null || batch.All(item => LabelPrinter.Labels(item)
            .Any(other => other.LabelId.Equals(label.LabelId) && other.Choices.Any(choice => choice.Id == option.Id)))).ToArray();
        string Name(ItemLabelChoice choice)
        {
            string name = choice.Caption.Resolve(scene.Session.Text);
            return choice.ValueModifier is int mod ? string.Format(scene.Session.Text("Mechanic","mech_label_condition_value"),name,mod.ToString("+0;-0;0")) : name;
        }
        var current = R("condition").GetComponent<TMP_Text>();
        void Show()
        {
            int index = Array.FindIndex(options,option => option.Id == label.SelectedId);
            menu.SetValueWithoutNotify(Math.Max(0,index)); menu.RefreshShownValue();
            current.text = index >= 0 ? Name(options[index]) : "";
        }
        menu.ClearOptions(); menu.AddOptions(options.Select(Name).ToList()); Show();
        menu.onValueChanged.AddListener(i =>
        {
            if (!scene.Session.Player.HeldItems.Contains(target)) { host.Close(this); return; }
            if ((uint)i >= options.Length) return;
            if (batch != null && !batch.All(editable)) { host.Close(this); return; }
            bool applied = false;
            if (batch == null) applied = label.TrySelect(options[i].Id);
            else foreach (var item in batch)
            {
                var other = LabelPrinter.Labels(item).FirstOrDefault(l => l.LabelId.Equals(label.LabelId));
                string choice = options[i].Id;
                if (other != null && other.SelectedId != choice && other.Choices.Any(option => option.Id == choice) &&
                    useWriter(item) && item.Lifecycle == ItemLifecycle.Alive) applied |= other.TrySelect(choice);
            }
            if (applied)
            {
                if (batch != null) scene.RefreshAfterInventoryAction();
                scene.Audio.Channel<Audio.EffectsChannel>().Play(WaterScannerWindow.PrintSound);
            }
            Show();
        });
    }
    public override void Unmount()
    {
        try
        {
            if (shared == null) return;
            shared.Changed -= OnRemembered;
            if (target.Lifecycle == ItemLifecycle.Alive) shared.Remember(target);
        }
        finally { base.Unmount(); }
    }
}

internal sealed class ItemNameWindow : ItemToolSheet
{
    private readonly IGameItem[] batch;
    private readonly Func<IGameItem,bool> editable, useWriter;
    internal ItemNameWindow(IGameItem target) : base(target) { }
    internal ItemNameWindow(IGameItem[] items,Func<IGameItem,bool> editable,Func<IGameItem,bool> useWriter) : base(items[0])
    { batch=items; this.editable=editable; this.useWriter=useWriter; }
    protected override ShopPanelArtwork Artwork(ShopViewResources resources) => resources.NamePrinter;
    protected override void Draw()
    {
        var field = Slot("field").gameObject.AddComponent<TMP_InputField>();
        field.textViewport = Slot("viewport");
        field.textComponent = Slot("text").GetComponent<TMP_Text>();
        field.targetGraphic = Slot("field").GetComponent<Image>();
        if (art.Slots.ContainsKey("placeholder")) field.placeholder = Slot("placeholder").GetComponent<TMP_Text>();
        field.characterLimit = scene.ViewResources.NameLength;
        field.text = batch == null || batch.All(item => item.CustomName == target.CustomName) ? target.CustomName ?? "" : "";
        string initial = field.text;
        void Rename(string value)
        {
            string name = string.IsNullOrEmpty(value) ? null : value;
            if (batch == null) { if (scene.Session.Player.HeldItems.Contains(target)) target.CustomName=name; }
            else if (batch.All(editable))
            {
                foreach (var item in batch)
                    if (item.CustomName != name && useWriter(item) && item.Lifecycle == ItemLifecycle.Alive) item.CustomName=name;
                scene.RefreshAfterInventoryAction();
            }
        }
        field.onEndEdit.AddListener(value => { if (value != initial) { initial=value; Rename(value); } });
        WindowUI.Button(Slot("clear").GetComponent<Image>(),() => { field.text = ""; Rename(""); });
        field.Select();
        field.ActivateInputField();
    }
}
