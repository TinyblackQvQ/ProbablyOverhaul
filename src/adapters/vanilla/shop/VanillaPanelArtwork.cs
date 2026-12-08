using System.Collections.Generic;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaPanelArtwork
{
    internal static string ExchangeOfferId(string identifier) => identifier switch
    {
        "improved_dream_dust_barter" => "medical_supplies",
        "sec_crate_barter" => "security",
        "med_crate_barter" => "medical",
        "eng_crate_barter" => "engineering",
        "seed_barter" => "seeds",
        "bm_rep_barter" => "market_favor",
        "immunivax_barter" => "immunivax",
        _ => null
    };
    internal static ShopPanelArtwork Read(RectTransform root, params (string Key, Component View)[] slots)
    {
        return Read(root,null,slots);
    }
    internal static ShopPanelArtwork Read(RectTransform root, Transform dynamicContents, params (string Key, Component View)[] slots) =>
        CaptureTree(root, dynamicContents, false, false, null, slots);

    internal static ShopPanelArtwork ReadForm(RectTransform root, params (string Key, Component View)[] slots) =>
        CaptureTree(root, null, true, true, null, slots);

    internal static ShopPanelArtwork ReadWithLayout(RectTransform root, Transform dynamicContents, params (string Key, Component View)[] slots) =>
        CaptureTree(root, dynamicContents, false, true, null, slots);

    private static ShopPanelArtwork CaptureTree(RectTransform root, Transform dynamicContents, bool form, bool layout,
        HashSet<Transform> skipped, (string Key, Component View)[] slots)
    {
        var art = new ShopPanelArtwork();
        var indices = new Dictionary<Transform,int>();
        void Capture(RectTransform rect, int parent)
        {
            if (skipped != null && skipped.Contains(rect)) return;
            int index = art.Layers.Count;
            indices.Add(rect,index);
            var layer = new ShopPanelArtwork.Layer { Name = rect.name, Parent = parent, Bounds = new(rect),
                Scale = rect.localScale, Rotation = rect.localRotation, Visible = rect.gameObject.activeSelf,
                Clip = rect.GetComponent<RectMask2D>() || rect.GetComponent<Mask>() };
            if (rect.TryGetComponent<TMP_Text>(out var label))
            {
                layer.Caption = VanillaTradeLayout.Caption(label);
                layer.Text = label.text;
                var reference = rect.GetComponent<UnityEngine.Localization.Components.LocalizeStringEvent>()?.StringReference;
                if (reference != null && !reference.IsEmpty) layer.LocalizedText = () => reference.GetLocalizedString();
            }
            else if (rect.TryGetComponent<Image>(out var image)) layer.Image = new TradeTabletArtwork.Plate(image);
            if (form)
            {
                layer.LocalizedText = null; // The form supplies every caption, including the translated title.
                if (rect.TryGetComponent<Mask>(out var mask) && !mask.showMaskGraphic) layer.Image = null;
            }
            if (layout) layer.BuildLayout = CaptureLayout(rect);
            art.Layers.Add(layer);
            if (rect == dynamicContents) return;
            foreach (Transform child in rect)
                if (child is RectTransform part && !part.GetComponent<TMP_SubMeshUI>()) Capture(part,index);
        }
        Capture(root,-1);
        foreach (var slot in slots)
        {
            if (slot.View == null || !indices.TryGetValue(slot.View.transform, out int index)) continue;
            art.Slots.Add(slot.Key, index);
            if (slot.Key == "scroll" && slot.View is ScrollRect scroll)
            {
                art.ScrollSensitivity = scroll.scrollSensitivity;
                art.ScrollMovement = scroll.movementType;
                art.ScrollInertia = scroll.inertia;
                art.ScrollDeceleration = scroll.decelerationRate;
                if (scroll.verticalScrollbar) art.BarDirection = scroll.verticalScrollbar.direction;
            }
        }
        return art;
    }

    // The installed paper form templates mix Unity layout groups with live game controllers.
    // Copy only their layout settings, keeping execution and input on the PO window.
    private static System.Action<RectTransform> CaptureLayout(RectTransform template)
    {
        System.Action<RectTransform> build = null;
        if (template.TryGetComponent<LayoutElement>(out var element)) build += rect =>
        {
            var copy = rect.gameObject.AddComponent<LayoutElement>();
            copy.minWidth = element.minWidth; copy.minHeight = element.minHeight;
            copy.preferredWidth = element.preferredWidth; copy.preferredHeight = element.preferredHeight;
            copy.flexibleWidth = element.flexibleWidth; copy.flexibleHeight = element.flexibleHeight;
            copy.ignoreLayout = element.ignoreLayout; copy.layoutPriority = element.layoutPriority;
        };
        if (template.TryGetComponent<HorizontalOrVerticalLayoutGroup>(out var group)) build += rect =>
        {
            HorizontalOrVerticalLayoutGroup copy = group switch {
                PixelPerfectHorizontalLayoutGroup => rect.gameObject.AddComponent<Presentation.PixelAlignedRow>(),
                HorizontalLayoutGroup => rect.gameObject.AddComponent<HorizontalLayoutGroup>(),
                _ => rect.gameObject.AddComponent<VerticalLayoutGroup>()
            };
            var pad = group.padding;
            copy.padding = new RectOffset(pad.left, pad.right, pad.top, pad.bottom);
            copy.spacing = group.spacing; copy.childAlignment = group.childAlignment;
            copy.childControlWidth = group.childControlWidth; copy.childControlHeight = group.childControlHeight;
            copy.childForceExpandWidth = group.childForceExpandWidth; copy.childForceExpandHeight = group.childForceExpandHeight;
            copy.childScaleWidth = group.childScaleWidth; copy.childScaleHeight = group.childScaleHeight;
            copy.reverseArrangement = group.reverseArrangement;
        };
        if (template.TryGetComponent<ContentSizeFitter>(out var fitter)) build += rect =>
        {
            var copy = rect.gameObject.AddComponent<ContentSizeFitter>();
            copy.horizontalFit = fitter.horizontalFit; copy.verticalFit = fitter.verticalFit;
        };
        return build;
    }

    internal static ShopPanelArtwork ReadSheet(RectTransform root, Transform contents, params (string Key, Component View)[] slots)
        => ReadSheet(root, contents, false, null, slots);

    internal static ShopPanelArtwork ReadSheet(RectTransform root, Transform contents, HashSet<Transform> skipped, params (string Key, Component View)[] slots)
        => ReadSheet(root, contents, false, skipped, slots);

    internal static ShopPanelArtwork ReadLayoutSheet(RectTransform root, params (string Key, Component View)[] slots)
        => ReadSheet(root, null, true, null, slots);

    private static ShopPanelArtwork ReadSheet(RectTransform root, Transform contents, bool layout,
        HashSet<Transform> skipped, (string Key, Component View)[] slots)
    {
        var controls = new List<(string Key,Component View)>(slots);
        foreach (var button in root.GetComponentsInChildren<Button>(true))
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                if (button.onClick.GetPersistentMethodName(i) is "Close" or "CloseUI" or "CloseCard" or "ClosePanel" or "HideUI" or "ToggleUI" or "Toggle")
                { controls.Add(("close",button)); return CaptureTree(root,contents,false,layout,skipped,controls.ToArray()); }
        return CaptureTree(root,contents,false,layout,skipped,controls.ToArray());
    }
    internal static ShopPanelArtwork ReadNews(NewsUIManager news)
    {
        var slots = new List<(string,Component)>();
        var layouts = new[] {news.layout1,news.layout2,news.layout3,news.layout4};
        var articles = new[] {news.layout1Elements,news.layout2Elements,news.layout3Elements,news.layout4Elements};
        for (int page=0;page<layouts.Length;page++)
        {
            slots.Add(("layout"+page,layouts[page].transform));
            for (int i=0;i<articles[page].Count;i++)
            {
                var article = articles[page][i]; var key = page+"/"+i;
                slots.Add((key,article)); slots.Add((key+"title",article.title)); slots.Add((key+"body",article.textContent));
            }
        }
        return ReadSheet((RectTransform)news.uiGameObject.transform,null,slots.ToArray());
    }
    internal static System.Action<Transform> Horizontal(HorizontalLayoutGroup strip)
    {
        if (strip)
        {
            var pad = strip.padding;
            var inset = new RectOffset(pad.left,pad.right,pad.top,pad.bottom);
            var alignment = strip.childAlignment;
            float gap = strip.spacing;
            bool controlWidth = strip.childControlWidth, controlHeight = strip.childControlHeight;
            bool expandWidth = strip.childForceExpandWidth, expandHeight = strip.childForceExpandHeight;
            return parent =>
            {
                var group = parent.gameObject.AddComponent<HorizontalLayoutGroup>();
                group.padding = inset; group.childAlignment = alignment; group.spacing = gap;
                group.childControlWidth = controlWidth; group.childControlHeight = controlHeight;
                group.childForceExpandWidth = expandWidth; group.childForceExpandHeight = expandHeight;
            };
        }
        return null;
    }
    internal static void ReadNamePrinter(LabelerBlueUIManager printer,ShopViewResources target)
    {
        var field = printer.inputField;
        Button clear = null;
        foreach (var button in printer.panel.GetComponentsInChildren<Button>(true))
            for (int i=0; i<button.onClick.GetPersistentEventCount(); i++)
                if (button.onClick.GetPersistentMethodName(i) == "OnClearButtonClick") clear = button;
        target.NamePrinter = ReadSheet((RectTransform)printer.panel.transform,null,("field",field),("text",field.textComponent),
            ("viewport",field.textViewport),("placeholder",field.placeholder),("clear",clear));
        target.NameLength = field.characterLimit;
    }

    internal static void ReadPrinter(LabelerUIManager source, ShopViewResources target)
    {
        if (!source.verticalLayoutGroup || !source.repeatButton || !source.elementPrefab ||
            !source.elementPrefab.TryGetComponent<LabelerElement>(out var row)) return;
        var rows = source.verticalLayoutGroup.GetComponent<VerticalLayoutGroup>();
        Button repeat = null;
        foreach (var button in source.repeatButton.GetComponentsInChildren<Button>(true))
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                if (button.onClick.GetPersistentMethodName(i) == nameof(LabelerUIManager.Repeat)) repeat = button;
        if (!repeat || !repeat.targetGraphic) return;
        target.LabelPrinter = ReadSheet((RectTransform)source.panel.transform,rows.transform,
            ("rows",rows),("repeatGroup",source.repeatButton.transform),("repeat",repeat),("repeatFace",repeat.targetGraphic));
        var dropdown = row.dropdown;
        target.ArrangeLabelControls = Horizontal(dropdown.transform.parent.GetComponent<HorizontalLayoutGroup>());
        var scroll = dropdown.template.GetComponent<ScrollRect>();
        var toggle = dropdown.itemText.GetComponentInParent<Toggle>(true);
        target.LabelRow = Read((RectTransform)row.transform,("title",row.featureName),("condition",row.currentFeatureDisplay),
            ("dropdown",dropdown),("caption",dropdown.captionText),("template",dropdown.template),("option",dropdown.itemText),
            ("toggle",toggle),("check",toggle.graphic),("background",toggle.targetGraphic),
            ("viewport",scroll.viewport),("content",scroll.content),("bar",scroll.verticalScrollbar),("handle",scroll.verticalScrollbar?.handleRect));
        var padding = new RectOffset(rows.padding.left,rows.padding.right,rows.padding.top,rows.padding.bottom);
        var align = rows.childAlignment; float spacing = rows.spacing;
        bool width = rows.childControlWidth, height = rows.childControlHeight, expandX = rows.childForceExpandWidth, expandY = rows.childForceExpandHeight;
        target.ArrangeLabelRows = parent =>
        {
            var layout = parent.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childAlignment = align; layout.spacing = spacing; layout.padding = padding;
            layout.childControlWidth = width; layout.childControlHeight = height;
            layout.childForceExpandWidth = expandX; layout.childForceExpandHeight = expandY;
        };
    }

    internal static void ReadOrders(PCUIManager source, ShopViewResources target)
    {
        if (!source.panel || !source.gridLayout || !source.prefab ||
            !source.prefab.TryGetComponent<StoreRequestElement>(out var card)) return;
        var grid = source.gridLayout;
        var scroll = grid.GetComponentInParent<ScrollRect>(true);
        var bar = scroll ? scroll.verticalScrollbar : null;
        target.OrderSheet = ReadSheet((RectTransform)source.panel.transform, grid.transform,
            ("grid",grid), ("scroll",scroll), ("content",scroll?.content), ("viewport",scroll?.viewport),
            ("bar",bar), ("handle",bar?.handleRect));
        target.OrderCard = Read((RectTransform)source.prefab.transform, ("title",card.title), ("description",card.description),
            ("duration",card.duration), ("reward",card.reward), ("faction",card.faction), ("goods",card.requestedItem),
            ("requester",card.requester), ("deliver",card.acceptButton), ("color",card.image));
        var cell = grid.cellSize; var spacing = grid.spacing; var pad = grid.padding;
        var padding = new RectOffset(pad.left,pad.right,pad.top,pad.bottom);
        var align = grid.childAlignment; var axis = grid.startAxis; var corner = grid.startCorner;
        var constraint = grid.constraint; int count = grid.constraintCount;
        target.ApplyOrderGrid = group =>
        {
            group.cellSize = cell; group.spacing = spacing; group.padding = padding;
            group.childAlignment = align; group.startAxis = axis; group.startCorner = corner;
            group.constraint = constraint; group.constraintCount = count;
        };
    }

    internal static void ReadRecorder(RecorderUIManager source, ShopViewResources target)
    {
        if (!source.scrollRect || !source.scrollRect.viewport || !source.scrollRect.content ||
            !source.recorderElementPrefab.TryGetComponent<TMP_Text>(out var label)) return;
        var rule = source.seperatorPrefab.GetComponentInChildren<Image>(true);
        if (!rule) return;
        target.RecorderLine = VanillaTradeLayout.Caption(label);
        target.RecorderSeparator = new TradeTabletArtwork.Plate(rule);
        if (source.scrollRect.content.TryGetComponent<VerticalLayoutGroup>(out var layout))
        {
            var padding = layout.padding;
            target.RecorderPadding = new RectOffset(padding.left,padding.right,padding.top,padding.bottom);
            target.RecorderRowSpacing = layout.spacing;
        }
        var bar = source.scrollRect.verticalScrollbar;
        target.Recorder = ReadSheet((RectTransform)source.UIPanel.transform,source.scrollRect.content,("scroll",source.scrollRect),
            ("viewport",source.scrollRect.viewport),("content",source.scrollRect.content),("bar",bar),("handle",bar?.handleRect));
    }
    internal static ShopPanelArtwork Bargain(GameObject prefab)
    {
        if (prefab == null || !prefab.TryGetComponent<BargainPanelFrame>(out var f) || !f.header || !f.groupsScroll ||
            !f.groupsScroll.viewport || !f.groupsHost || !f.repHeader || !f.repLineHost) return null;
        var bar = f.groupsScrollbar;
        return Read((RectTransform)prefab.transform, ("heading",f.header), ("groups",f.groupsHost),
            ("scroll",f.groupsScroll), ("viewport",f.groupsScroll.viewport), ("bar",bar), ("handle",bar?.handleRect),
            ("repTitle",f.repHeader), ("rep",f.repLineHost));
    }
}
