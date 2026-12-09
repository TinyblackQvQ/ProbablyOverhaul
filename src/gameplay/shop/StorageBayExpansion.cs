using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Shop;

public interface IStorageBayExpansionKit : IItemTargetTool { }

internal static class StorageBayExpansion
{
    internal static readonly ResourceId Kit=StockItem.Item("storage_bay_expansion_kit");
    internal static void Register(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.Items,w =>
    {
        StockItem.Define(w,Kit.Id,"Storage bay expansion kit",1063,StockItem.Art("storage_bay_expansion_kit"),2,2,
            b=>{ ShabbyItemCondition.AttachTo(b); var tool = new ExpansionTool(); b.Add<IStorageBayExpansionKit>(tool); b.Add<IItemTargetTool>(tool); },"tool");
        var bags=w.Categories.Get(StockItem.Category("backpack")); var storage=w.Categories.Get(StockItem.Category("storage"));
        var nestable=w.Categories.Get(StockItem.Category("nestable_device")); var package=w.Categories.Get(StockItem.Category("storable_package"));
        Define(w,"hypertech_bay","Hypertech Storage Bay",10000,3,3,16,30,i=>
            !i.Categories.Contains(bags) && (!i.Categories.Contains(storage) || i.Categories.Contains(nestable) || i.Categories.Contains(package)),0,2);
    });
    private sealed class ExpansionTool : ItemComponent,IStorageBayExpansionKit
    {
        public bool CanUseOn(IGameItem target) => target.TryGet<IExpandableStorageBay>(out var bay) && bay.PageCount < bay.MaximumPages;
        public bool TryUseOn(IGameItem target) => CanUseOn(target) && target.Get<IExpandableStorageBay>().TryExpand(Owner);
    }
    internal static void Define(ItemWriter w,string id,string label,int price,int width,int height,
        int columns,int rows,Predicate<IGameItem> accepts,int addition,int initialPages=1)
    {
        var tab=w.Texts.Bind(Kit,"page"); var count=w.Texts.Bind(Kit,"count");
        StockItem.DefineGrid(w,id,label,price,StockItem.Art(id),width,height,columns,rows,accepts,(layout,b) =>
        {
            var bay = new PagedStorage(b.Factory,layout,addition,tab,count,initialPages);
            bay.BindInventory(b,bay); b.Add<IExpandableStorageBay>(bay); b.Add<IItemContentTabs>(bay); b.Add<IItemWindow>(bay); b.Add<IItemInfoProvider>(bay);
            ShabbyItemCondition.AttachTo(b,()=>checked((long)price+bay.UpgradeValue));
        },"storage");
    }

    private sealed class PagedStorage : ItemGridContainer,IExpandableStorageBay,IItemWindow,IItemInfoProvider,IItemInventoryPanel,IItemContentTabs
    {
        private readonly int step, size, initialPages;
        private readonly TextRef tab,count;
        private readonly string[] names = new string[5];
        private int page, layoutRevision;
        private event Action Changed;
        internal long UpgradeValue { get; private set; }
        internal PagedStorage(IItemFactory factory,GridContainerDefinition layout,int step,TextRef tab,TextRef count,int initialPages)
            : base(factory,layout)
        { this.initialPages=initialPages; this.step=step; size=Grid.Width*Grid.Height; this.tab=tab; this.count=count; if(initialPages>1) AddPages(initialPages); }
        public int CurrentPage => page;
        public SlotGrid PageRegion(int index) => (uint)index < (uint)PageCount ? RegionAt(index * size) : throw new ArgumentOutOfRangeException(nameof(index));
        public int PageCount => Slots.Count / size;
        public int MaximumPages => step==0?2:names.Length;
        public string PageName(int index) => (uint)index < (uint)PageCount ? names[index] ?? tab.Format(index+1) : throw new ArgumentOutOfRangeException(nameof(index));
        private static string NormalizeTabName(string name)
        {
            name = (name ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            return name.Length > 12 ? name.Substring(0, 12).TrimEnd() : name;
        }
        public void RenamePage(int index,string name)
        {
            if ((uint)index >= (uint)PageCount) throw new ArgumentOutOfRangeException(nameof(index));
            Owner.Runtime?.RequireMainThread();
            name = NormalizeTabName(name);
            names[index] = name.Length == 0 ? null : name;
            Changed?.Invoke(); MarkDataChanged();
        }
        protected override SlotGrid RegionAt(int index) => new(index/size*size,Grid.Width,Grid.Height);
        private void AddPages(int pages)
        {
            int length=checked(pages*size);
            var cells=new ISlotBase[length]; var map=new int[Slots.Count];
            for (int i=0;i<length;i++) cells[i]=new BasicSlot();
            for (int i=0;i<map.Length;i++) map[i]=i < length ? i : -1;
            if (!Slots.Reconfigure(cells,map,i=>RegionAt(i))) throw new InvalidOperationException("Could not expand storage bay.");
        }
        public bool TryExpand(IGameItem kit)
        {
            if (step==0 || kit?.Lifecycle!=ItemLifecycle.Alive || !kit.TryGet<IStorageBayExpansionKit>(out _) || PageCount>=MaximumPages || kit==Owner) return false;
            long price = kit.UnitValue;
            if (price < 0 || price > long.MaxValue - Owner.Definition.DefaultUnitValue - UpgradeValue) return false;
            long value = UpgradeValue + price;
            AddPages(Math.Min(MaximumPages,PageCount+step)); UpgradeValue=value;
            kit.Destroy(); Changed?.Invoke(); MarkDataChanged(); return true;
        }
        public int SectionCount=>1;
        public SlotGrid Region(int section)=>RegionAt(page*size);
        public string SectionTitleKey(int section)=>null;
        public int VisibleWidth(int section)=>Grid.Width;
        int IItemInventoryPanel.Revision=>unchecked(Revision+layoutRevision);
        int IItemContentTabs.GroupCount => 1;
        int IItemContentTabs.Selected(int group) => group == 0 ? page : throw new ArgumentOutOfRangeException(nameof(group));
        void IItemContentTabs.Select(int group,int index)
        {
            if (group == 0 && (uint)index < (uint)PageCount && page != index) SelectPage(index-page);
        }
        private void SelectPage(int delta)
        {
            page=Math.Clamp(page+delta,0,PageCount-1);
            layoutRevision++; Changed?.Invoke(); MarkDataChanged();
        }
        private const float TabRailWidth = 58f, TabHeight = 15f, TabGap = 2f, TabDividerGap = 3f, TabDividerWidth = 1f;
        private static readonly Color32 TabBorder = new(28, 25, 34, 255);
        private static readonly Color32 TabDivider = new(34, 32, 39, 255);
        private static readonly Color32 TabActiveFill = new(74, 75, 74, 255);
        private static readonly Color32 TabEditingFill = new(38, 37, 45, 255);
        private static readonly Color32 TabInactiveFill = new(41, 41, 47, 255);
        private static readonly Color32 TabActiveAccent = new(166, 178, 152, 255);
        private static readonly Color32 TabInactiveAccent = new(63, 64, 70, 255);
        private static readonly Color32 TabActiveBadge = new(48, 52, 46, 255);
        private static readonly Color32 TabInactiveBadge = new(31, 31, 37, 255);
        private static readonly Color32 TabActiveText = new(224, 220, 200, 255);
        private static readonly Color32 TabInactiveText = new(148, 150, 144, 255);
        private static readonly Color32 TabActiveIndex = new(188, 200, 174, 255);
        private static readonly Color32 TabInactiveIndex = new(108, 110, 108, 255);
        private static readonly Color32 TabSelection = new(126, 148, 116, 110);

        public ItemWindowContent Build(IGameItem item)
        {
            void Watch(WindowMount m, Action refresh) { Changed += refresh; m.OnClose(() => Changed -= refresh); }
            WindowElement sideRail = m =>
            {
                int capacity = MaximumPages;
                bool closing = false, refreshing = false, pendingRefresh = false;
                m.OnClose(() => closing = true);
                var rows = new GameObject[capacity];
                var fills = new RectTransform[capacity];
                var fillImages = new Image[capacity];
                var accents = new RectTransform[capacity];
                var accentImages = new Image[capacity];
                var badgeImages = new Image[capacity];
                var indexLabels = new TMP_Text[capacity];
                var inactiveLabels = new TMP_Text[capacity];
                var fields = new TMP_InputField[capacity];
                var selectButtons = new GameObject[capacity];

                var divider = WindowUI.Box(m.Root, "Divider", TabRailWidth + TabDividerGap - 1f, 0, TabDividerWidth, TabHeight);
                WindowUI.Image(divider, null, TabDivider).raycastTarget = false;

                for (int i = 0; i < capacity; i++)
                {
                    int index = i;
                    var row = WindowUI.Box(m.Root, "Tab" + (i + 1), 0, i * (TabHeight + TabGap), TabRailWidth, TabHeight);
                    WindowUI.Image(row, null, TabBorder).raycastTarget = false;

                    var fill = WindowUI.Box(row, "Fill", 1, 1, TabRailWidth - 2f, TabHeight - 2f);
                    var fillImage = WindowUI.Image(fill, null, TabInactiveFill);

                    var accent = WindowUI.Box(row, "Accent", 1, 1, 1, TabHeight - 2f);
                    var accentImage = WindowUI.Image(accent, null, TabInactiveAccent);
                    accentImage.raycastTarget = false;

                    var badge = WindowUI.Box(row, "IndexBadge", 4, 3.5f, 8, 8);
                    var badgeImage = WindowUI.Image(badge, null, TabInactiveBadge);
                    badgeImage.raycastTarget = false;
                    var indexText = WindowUI.Label(WindowUI.Stretch(badge, "Index"), m.Font, 5.0f, TextAlignmentOptions.Center);
                    indexText.text = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    indexText.raycastTarget = false;

                    var labelRect = WindowUI.Box(row, "Label", 14, 1, TabRailWidth - 17f, TabHeight - 2f);
                    var inactiveText = WindowUI.Label(labelRect, m.Font, 6.0f, TextAlignmentOptions.MidlineLeft);
                    inactiveText.enableAutoSizing = true;
                    inactiveText.fontSizeMin = 4.2f;
                    inactiveText.fontSizeMax = 6.0f;
                    inactiveText.enableWordWrapping = false;
                    inactiveText.overflowMode = TextOverflowModes.Ellipsis;
                    inactiveText.richText = false;
                    inactiveText.raycastTarget = false;

                    var inputRect = WindowUI.Box(row, "Rename", 14, 1, TabRailWidth - 17f, TabHeight - 2f);
                    var inputHit = WindowUI.Image(inputRect, null, new Color32(0, 0, 0, 0));
                    var viewport = WindowUI.Stretch(inputRect, "Viewport");
                    viewport.gameObject.AddComponent<RectMask2D>();
                    var inputText = WindowUI.Label(WindowUI.Stretch(viewport, "Text"), m.Font, 5.8f, TextAlignmentOptions.MidlineLeft);
                    inputText.enableWordWrapping = false;
                    inputText.overflowMode = TextOverflowModes.Overflow;
                    inputText.richText = false;
                    inputText.color = TabActiveText;
                    var field = inputRect.gameObject.AddComponent<TMP_InputField>();
                    field.textViewport = viewport;
                    field.textComponent = inputText;
                    field.targetGraphic = inputHit;
                    field.characterLimit = 12;
                    field.richText = false;
                    field.caretWidth = 1;
                    field.customCaretColor = true;
                    field.caretColor = TabActiveText;
                    field.selectionColor = TabSelection;
                    field.onSelect.AddListener(_ => { if (!closing && fillImage != null && m.AcceptsInput && page == index) fillImage.color = TabEditingFill; });
                    field.onEndEdit.AddListener(s =>
                    {
                        if (closing) return;
                        if (fillImage != null && page == index) fillImage.color = TabActiveFill;
                        if ((uint)index >= (uint)PageCount) return;
                        string currentTitle = PageName(index);
                        if (!m.AcceptsInput || field.wasCanceled)
                        {
                            field.SetTextWithoutNotify(currentTitle);
                            return;
                        }
                        string normalized = NormalizeTabName(s);
                        string defaultTitle = tab.Format(index + 1);
                        if (string.Equals(normalized, NormalizeTabName(defaultTitle), StringComparison.Ordinal))
                        {
                            if (names[index] != null) RenamePage(index, "");
                            else field.SetTextWithoutNotify(defaultTitle);
                            return;
                        }
                        if (!string.Equals(normalized, currentTitle, StringComparison.Ordinal))
                            RenamePage(index, normalized);
                        else
                            field.SetTextWithoutNotify(currentTitle);
                    });

                    var hitRect = WindowUI.Stretch(row, "Select");
                    var hitImage = WindowUI.Image(hitRect, null, new Color32(0, 0, 0, 0));
                    var button = hitRect.gameObject.AddComponent<Button>();
                    button.targetGraphic = fillImage;
                    button.transition = Selectable.Transition.ColorTint;
                    button.colors = new ColorBlock
                    {
                        normalColor = Color.white,
                        highlightedColor = new Color(1.34f, 1.36f, 1.30f, 1f),
                        pressedColor = new Color(1.18f, 1.20f, 1.16f, 1f),
                        selectedColor = new Color(1.25f, 1.27f, 1.22f, 1f),
                        disabledColor = Color.white,
                        colorMultiplier = 1f,
                        fadeDuration = 0.05f
                    };
                    button.onClick.AddListener(() => { if (m.AcceptsInput && page != index) SelectPage(index - page); });
                    hitImage.raycastTarget = true;

                    rows[i] = row.gameObject;
                    fills[i] = fill;
                    fillImages[i] = fillImage;
                    accents[i] = accent;
                    accentImages[i] = accentImage;
                    badgeImages[i] = badgeImage;
                    indexLabels[i] = indexText;
                    inactiveLabels[i] = inactiveText;
                    fields[i] = field;
                    selectButtons[i] = hitRect.gameObject;
                }

                void Refresh()
                {
                    if (closing) return;
                    if (refreshing) { pendingRefresh = true; return; }
                    refreshing = true;
                    try
                    {
                        do
                        {
                            pendingRefresh = false;
                            int visibleCount = Math.Min(PageCount, capacity);
                            bool editable = m.AcceptsInput;
                            for (int i = 0; i < capacity; i++)
                            {
                                bool visible = i < visibleCount;
                                rows[i].SetActive(visible);
                                if (!visible) continue;
                                bool active = i == page;
                                string title = PageName(i);
                                fills[i].sizeDelta = new Vector2(active ? TabRailWidth - 1f : TabRailWidth - 2f, TabHeight - 2f);
                                fillImages[i].color = active ? (editable && fields[i].isFocused ? TabEditingFill : TabActiveFill) : TabInactiveFill;
                                fillImages[i].CrossFadeColor(Color.white, 0f, true, true);
                                accents[i].sizeDelta = new Vector2(active ? 2f : 1f, TabHeight - 2f);
                                accentImages[i].color = active ? TabActiveAccent : TabInactiveAccent;
                                badgeImages[i].color = active ? TabActiveBadge : TabInactiveBadge;
                                indexLabels[i].color = active ? TabActiveIndex : TabInactiveIndex;
                                indexLabels[i].fontStyle = active ? FontStyles.Bold : FontStyles.Normal;
                                inactiveLabels[i].gameObject.SetActive(!active);
                                if (!active)
                                {
                                    inactiveLabels[i].text = title;
                                    inactiveLabels[i].color = TabInactiveText;
                                }
                                fields[i].readOnly = !editable;
                                fields[i].gameObject.SetActive(active);
                                if (active && !fields[i].isFocused) fields[i].SetTextWithoutNotify(title);
                                selectButtons[i].SetActive(!active);
                            }
                            float railHeight = Math.Max(TabHeight, visibleCount * TabHeight + Math.Max(0, visibleCount - 1) * TabGap);
                            divider.sizeDelta = new Vector2(TabDividerWidth, railHeight);
                            m.SetSize(new Vector2(TabRailWidth + TabDividerGap, railHeight));
                        }
                        while (pendingRefresh && !closing);
                    }
                    finally { refreshing = false; }
                }

                Watch(m, Refresh);
                Refresh();
            };
            return new ItemInventoryWindow(this, null, null, c => WindowUI.Row(2, sideRail, c.Slots(0)));
        }
        public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
        {
            if (step > 0) output.Add(new ItemInfoEntry(count.Format(PageCount,MaximumPages)));
        }
        public override JObject SaveData(IItemFactory factory)
        {
            var data=base.SaveData(factory); data["names"]=new JArray(names.Take(PageCount)); data["upgradeValue"]=UpgradeValue; data["selectedPage"]=page; return data;
        }
        public override void ReadData(JObject data,int version,IItemFactory factory)
        {
            if (version != 1 || Slots.ItemCount != 0 || data?["items"] is not JArray ||
                data["names"] is not JArray rows || rows.Count < initialPages || rows.Count > MaximumPages ||
                data["upgradeValue"]?.Type != JTokenType.Integer || data["selectedPage"]?.Type != JTokenType.Integer ||
                rows.Any(n => n.Type != JTokenType.Null && (n.Type != JTokenType.String || ((string)n).Length > 12)))
                throw new ArgumentException("Invalid storage bay tabs.");
            long value = (long)data["upgradeValue"];
            int selected = (int)data["selectedPage"];
            if ((uint)selected >= (uint)rows.Count || value < 0 || value > long.MaxValue - Owner.Definition.DefaultUnitValue)
                throw new ArgumentException("Invalid storage bay state.");
            int previousPages = PageCount;
            if (rows.Count != previousPages) AddPages(rows.Count);
            try { base.ReadData(data,version,factory); }
            catch
            {
                if (PageCount != previousPages) AddPages(previousPages);
                throw;
            }
            page = selected;
            Array.Clear(names, 0, names.Length);
            for (int i=0; i<rows.Count; i++) names[i] = (string)rows[i];
            UpgradeValue = value;
        }
    }
}
