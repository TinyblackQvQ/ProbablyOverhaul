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

public interface IExpandableStorageBay : IItemStorageAccess
{
    int CurrentPage { get; }
    SlotGrid PageRegion(int index);
    int PageCount { get; }
    int MaximumPages { get; }
    string PageName(int index);
    void RenamePage(int index,string name);
    bool TryExpand(IGameItem kit);
}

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
        StockItem.Define(w,id,label,price,StockItem.Art(id),width,height,b =>
        {
            var bay = new PagedStorage(b.Factory,columns,rows,accepts ?? (_=>true),addition,tab,count,initialPages);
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
        internal PagedStorage(IItemFactory factory,int width,int height,Predicate<IGameItem> accepts,int step,TextRef tab,TextRef count,int initialPages)
            : base(factory,width,height,accepts)
        { this.initialPages=initialPages; this.step=step; size=width*height; this.tab=tab; this.count=count; if(initialPages>1) AddPages(initialPages); }
        public int CurrentPage => page;
        public SlotGrid PageRegion(int index) => (uint)index < (uint)PageCount ? RegionAt(index * size) : throw new ArgumentOutOfRangeException(nameof(index));
        public int PageCount => slots.Count / size;
        public int MaximumPages => step==0?2:names.Length;
        public string PageName(int index) => (uint)index < (uint)PageCount ? names[index] ?? tab.Format(index+1) : throw new ArgumentOutOfRangeException(nameof(index));
        public void RenamePage(int index,string name)
        {
            if ((uint)index >= (uint)PageCount) throw new ArgumentOutOfRangeException(nameof(index));
            Owner.Runtime?.RequireMainThread();
            name=(name ?? "").Replace('\r',' ').Replace('\n',' ').Trim();
            names[index]=name.Length==0 ? null : name.Substring(0,Math.Min(12,name.Length));
            Changed?.Invoke(); MarkDataChanged();
        }
        protected override SlotGrid RegionAt(int index) => new(index/size*size,Grid.Width,Grid.Height);
        private void AddPages(int pages)
        {
            int length=checked(pages*size);
            var cells=new ISlotBase[length]; var map=new int[slots.Count];
            for (int i=0;i<length;i++) cells[i]=new BasicSlot();
            for (int i=0;i<map.Length;i++) map[i]=i < length ? i : -1;
            if (!slots.Reconfigure(cells,map,i=>RegionAt(i))) throw new InvalidOperationException("Could not expand storage bay.");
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
        public ItemWindowContent Build(IGameItem item)
        {
            void Watch(WindowMount m,Action refresh) { Changed+=refresh; m.OnClose(()=>Changed-=refresh); }
            WindowElement rename = m =>
            {
                var image=WindowUI.Image(m.Root,null,new Color32(52,49,58,255));
                var field=m.Root.gameObject.AddComponent<TMP_InputField>();
                var viewport=WindowUI.Stretch(m.Root,"Viewport"); viewport.gameObject.AddComponent<RectMask2D>();
                field.textViewport=viewport;
                field.textComponent=WindowUI.Label(WindowUI.Stretch(viewport,"Name"),m.Font,10,TextAlignmentOptions.Center);
                field.targetGraphic=image; field.characterLimit=12;
                void Refresh() => field.SetTextWithoutNotify(PageName(page));
                field.onEndEdit.AddListener(s=>{if(m.AcceptsInput)RenamePage(page,s);});
                Watch(m,Refresh); Refresh(); m.SetSize(new Vector2(98,16));
            };
            return new ItemInventoryWindow(this,null,null,c=>WindowUI.Column(2,
                WindowUI.Row(2,WindowUI.Button("‹",()=>SelectPage(-1),new WindowValue<bool>(()=>page>0,Watch)),
                    rename,WindowUI.Button("›",()=>SelectPage(1),new WindowValue<bool>(()=>page+1<PageCount,Watch))),c.Slots(0)));
        }
        public void WriteInfo(IGameItem item,ItemInfoView view,IItemInfoWriter output)
        {
            if (step > 0) output.Add(new ItemInfoEntry(count.Format(PageCount,MaximumPages)));
        }
        public override JObject SaveData(IItemFactory factory)
        {
            var data=base.SaveData(factory); data["names"]=new JArray(names.Take(PageCount)); data["upgradeValue"]=UpgradeValue; data["selectedPage"]=page; return data;
        }
        public override void ReadData(JObject data,int version,IItemFactory factory)
        {
            if (version != 1 || slots.ItemCount != 0 || data?["items"] is not JArray ||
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
