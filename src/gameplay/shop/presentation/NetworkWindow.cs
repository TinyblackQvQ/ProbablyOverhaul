using ProbablyOverhaul.Content;
using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public class NetworkArtwork
{
    public ShopPanelArtwork Panel;
    public Sprite Tab, HoverTab, ActiveTab;
    public Sprite Card, Header, Slot, Inset, Border, HoverBorder, Owned, Cost, Unavailable, Connector, DefaultIcon;
    public Color IconBackground, HeadingInk, Recommended, RecommendedInk, TabInk, HoverTabInk;
    public Color UseInk, UnavailableUseInk, UseBorder, UnavailableUseBorder;
    public float EmptyAlpha { get; set; }
    public Color CostInk, UnavailableInk;
    public Color WarningInk, CooldownInk;
    public readonly HashSet<ResourceId> Hidden = new();
    public Func<ISet<ResourceId>,List<CardGroup>> Build;
    public class CardGroup
    {
        public string Tab { get; set; }
        public string Title { get; set; }
        public bool Wide { get; set; }
        public int Rows { get; set; }
        public int Columns { get; set; }
        public readonly List<Cell> Cells = new();
    }
    public class Cell
    {
        public ResourceId Id;
        public int X { get; set; }
        public int Y { get; set; }
        public bool Link { get; set; }
        public Sprite Icon;
        public Func<string> Description, Subtitle, HeldMessage;
    }
}

internal sealed class NetworkWindow : ShopInformationSheet
{
    private readonly NetworkArtwork art;
    private readonly Dictionary<ResourceId,Entry> entries = new();
    private sealed class Entry
    {
        internal string Name { get; set; }
        internal Func<string> Description, Missing, Note;
        internal Func<long> Price;
        internal Func<int> Cooldown;
        internal Func<bool> Purchased, CanBuy, Buy, HasPrerequisites;
    }
    private sealed class SlotView
    {
        internal readonly Entry Entry;
        internal readonly Image Border, Icon, Tag;
        internal readonly TMP_Text Price;
        internal SlotView(Entry entry, Image border, Image icon, Image tag, TMP_Text price)
        { Entry=entry; Border=border; Icon=icon; Tag=tag; Price=price; }
    }
    // A recommended upgrade can also appear in its regular card.
    private readonly Dictionary<ResourceId,List<SlotView>> visible = new();
    private ResourceId? hover;
    private readonly List<RectTransform> dynamic = new();
    private List<NetworkArtwork.CardGroup> groups;
    private string tab;
    private NetworkArtwork.Cell selected;
    private Button use;
    private ScrollRect scroll;
    private ShopSession Shop => Scene.Session;
    private string Text(string field) => Shop.Texts.Bind(ShopWindows.Network,field).Value;
    private string Format(string field, object value) => Shop.Texts.Bind(ShopWindows.Network,field).Format(value);
    internal NetworkWindow(UnityShopScene scene,NetworkArtwork artwork) : base(scene,artwork.Panel) => art=artwork;
    protected override void Populate()
    {
        if (Skin.Slots.ContainsKey("windowTitle"))
            Slot("windowTitle").GetComponent<TMP_Text>().text = Text("title");
        foreach (var upgrade in Shop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades))
            entries[upgrade.Id] = new Entry { Name=upgrade.Title.Resolve(Shop.Text), Price=() => Shop.Get<NetworkAccount>().NetworkPrice(upgrade),
                Purchased=() => Shop.Get<NetworkAccount>().HasNetworkUpgrade(upgrade.Id),CanBuy=() => Shop.Get<NetworkAccount>().CanPurchaseNetworkUpgrade(upgrade),
                Buy=() => Shop.Get<NetworkAccount>().TryPurchaseNetworkUpgrade(upgrade.Id), Cooldown=() => Shop.Get<NetworkAccount>().NetworkCooldown(upgrade),
                HasPrerequisites=() => upgrade.Prerequisites.All(Shop.Get<NetworkAccount>().HasNetworkUpgrade),
                Missing=() => string.Join(", ",upgrade.Prerequisites
                    .Where(id => !Shop.Get<NetworkAccount>().HasNetworkUpgrade(id)).Select(id => entries[id].Name)),
                Note=() => Shop.Get<NetworkAccount>().ResolveStatusNote(upgrade) };
        var offered = new HashSet<ResourceId>(Shop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades)
            .Where(upgrade => upgrade.IsVisible.Value(Shop)).Select(upgrade => upgrade.Id));
        groups = art.Build(offered);
        var placed = new HashSet<ResourceId>(groups.SelectMany(group => group.Cells).Select(cell => cell.Id));
        var others = new Dictionary<string,NetworkArtwork.CardGroup>();
        void Place(ResourceId id,string title)
        {
            if (!others.TryGetValue(title,out var group))
            {
                group = new NetworkArtwork.CardGroup { Tab=Text("basic"),Title=title,Columns=3 };
                others.Add(title,group); groups.Add(group);
            }
            int index = group.Cells.Count;
            group.Rows = index/3+1;
            group.Cells.Add(new NetworkArtwork.Cell { Id=id,X=index%3,Y=index/3 });
        }
        foreach (var upgrade in Shop.Catalog.Results.Get(BuiltInFlows.NetworkUpgrades))
            if (offered.Contains(upgrade.Id) && !placed.Contains(upgrade.Id) && !art.Hidden.Contains(upgrade.Id)) Place(upgrade.Id,Text("title"));
        foreach (var service in Shop.Catalog.PhoneServices)
        {
            entries[service.Id] = new Entry { Name=service.LocalizedName?.Resolve(Shop.Text) ?? service.Name,
                Description=() => service.Description, Price=() => service.Cost, Purchased=() => Shop.HasPhoneUpgrade(service.Id),
                CanBuy=() => Shop.CanUsePhoneService(service),Buy=() => Shop.TryUsePhoneService(service.Id) };
            Place(service.Id,service.Group ?? Text("title"));
        }
        scroll = Skin.BindScroll(Parts,Slot("grid"));
        var face = Slot("use").GetComponent<Image>() ?? WindowUI.Image(Slot("use"),null,Color.clear);
        use = WindowUI.Button(face,Purchase);
        tab = groups.FirstOrDefault()?.Tab;
        Draw();
    }
    private void Draw()
    {
        foreach (var node in dynamic) { node.gameObject.SetActive(false); UnityEngine.Object.Destroy(node.gameObject); }
        dynamic.Clear();
        visible.Clear(); hover=null;
        var tabs = Slot("tabs");
        int i=0;
        foreach (var name in groups.Select(group => group.Tab).Distinct())
        {
            var button = Plate(tabs,"Tab",i++*268,0,256,42,name==tab ? art.ActiveTab : art.Tab);
            dynamic.Add(button.rectTransform);
            var label=Caption(button.rectTransform,name,22);
            label.color=art.TabInk; label.fontStyle=FontStyles.UpperCase;
            label.enableAutoSizing=true; label.fontSizeMin=12;
            var control=WindowUI.Button(button,() => { tab=name; Draw(); scroll.verticalNormalizedPosition=1; });
            control.transition=Selectable.Transition.SpriteSwap;
            control.spriteState=new SpriteState { highlightedSprite=art.HoverTab,pressedSprite=art.ActiveTab,
                selectedSprite=art.Tab,disabledSprite=art.ActiveTab };
            control.interactable=name!=tab;
            var tracking=button.gameObject.AddComponent<ShopControlHover>();
            tracking.Enter=() => { if (control.interactable) label.color=art.HoverTabInk; };
            tracking.Exit=() => label.color=art.TabInk;
        }
        var grid = Slot("grid");
        var active = groups.Where(group => group.Tab==tab).ToList();
        float y=0;
        for (int n=0; n<active.Count;)
        {
            int columns = active[n].Wide ? 1 : 3;
            float height=0;
            for (int col=0; col<columns && n<active.Count && (col==0 || !active[n].Wide); col++,n++)
            {
                var group = active[n];
                float w=group.Wide ? 1118 : 362;
                float h=74 + (group.Rows-1)*116 + 84 + 34;
                var plate=Plate(grid,"Card",378*col,y,w,h,art.Card);
                dynamic.Add(plate.rectTransform);
                var header=Plate(plate.rectTransform,"Heading",0,0,w,42,art.Header);
                if (group.Wide) plate.color=header.color=art.Recommended;
                var label=Caption(header.rectTransform,group.Title,24);
                label.color=group.Wide ? art.RecommendedInk : art.HeadingInk;
                label.fontStyle=FontStyles.UpperCase; label.enableAutoSizing=true; label.fontSizeMin=12;
                var occupied=new bool[group.Rows,group.Columns];
                foreach (var cell in group.Cells)
                {
                    occupied[cell.Y,cell.X]=true;
                    DrawSlot(plate.rectTransform,cell);
                }
                for (int row=0;row<group.Rows;row++)
                    for (int x=0;x<group.Columns;x++)
                        if (!occupied[row,x])
                        {
                            var empty=Plate(plate.rectTransform,"Empty",31+x*108,74+row*116,84,84,art.Slot);
                            Plate(empty.rectTransform,"Inset",4,4,76,76,art.Inset);
                            empty.gameObject.AddComponent<CanvasGroup>().alpha=art.EmptyAlpha;
                        }
                height=Mathf.Max(height,h);
            }
            y+=height+16;
        }
        grid.sizeDelta=new Vector2(grid.sizeDelta.x,Mathf.Max(0,y-16));
        Refresh();
    }
    private void DrawSlot(RectTransform card,NetworkArtwork.Cell cell)
    {
        var entry=entries[cell.Id];
        float x=31+cell.X*108, y=74+cell.Y*116;
        if (cell.Link) Plate(card,"Connector",x+84,y+40,24,4,art.Connector);
        var slot=Plate(card,"Slot "+cell.Id.FullId,x,y,84,84,art.Slot);
        Plate(slot.rectTransform,"Icon backing",6,6,72,72,null).color=art.IconBackground;
        var icon=Plate(slot.rectTransform,"Icon",6,6,72,72,cell.Icon ?? art.DefaultIcon);
        icon.preserveAspect=true;
        Plate(slot.rectTransform,"Inset",4,4,76,76,art.Inset);
        var border=Plate(slot.rectTransform,"Border",0,0,84,84,art.Border);
        var tag=Plate(slot.rectTransform,"Price",14,72,56,22,art.Cost);
        var price=Caption(tag.rectTransform,"",20);
        price.enableWordWrapping=false;
        var view=new SlotView(entry,border,icon,tag,price);
        if (!visible.TryGetValue(cell.Id,out var copies)) visible.Add(cell.Id,copies=new List<SlotView>());
        copies.Add(view);
        WindowUI.Button(slot,() =>
        {
            Scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.LampClick);
            var previous=selected;
            selected=cell;
            if (previous != null) RefreshBorders(previous.Id);
            RefreshBorders(cell.Id);
            ShowInfo();
        }).transition=Selectable.Transition.None;
        var tracking=slot.gameObject.AddComponent<ShopControlHover>();
        tracking.Enter=() => { hover=cell.Id; RefreshBorders(cell.Id); };
        tracking.Exit=() =>
        {
            if (hover.HasValue && cell.Id.Equals(hover.Value)) hover=null;
            RefreshBorders(cell.Id);
        };
    }

    private void RefreshBorders(ResourceId id)
    {
        if (!visible.TryGetValue(id,out var copies)) return;
        bool active=(selected != null && selected.Id.Equals(id)) || (hover.HasValue && hover.Value.Equals(id));
        foreach (var view in copies)
            view.Border.sprite=active ? art.HoverBorder : view.Entry.Purchased() ? art.Owned : art.Border;
    }

    private void Refresh()
    {
        foreach (var pair in visible)
        {
            foreach (var view in pair.Value)
            {
                var entry=view.Entry;
                bool purchased=entry.Purchased();
                float alpha=purchased ? .7f : entry.HasPrerequisites?.Invoke()==false ? .5f : 1f;
                view.Icon.color=new Color(1,1,1,alpha);
                view.Tag.gameObject.SetActive(!purchased);
                if (purchased) continue;
                bool available=entry.CanBuy();
                view.Tag.sprite=available ? art.Cost : art.Unavailable;
                view.Price.color=available ? art.CostInk : art.UnavailableInk;
                view.Price.text=entry.Price().ToString();
                float width=Mathf.Max(56,view.Price.preferredWidth+12);
                view.Tag.rectTransform.sizeDelta=new Vector2(width,22);
                view.Tag.rectTransform.anchoredPosition=new Vector2((84-width)*.5f,-72);
            }
            RefreshBorders(pair.Key);
        }
        ShowInfo();
    }

    private void Purchase()
    {
        if (selected == null || !entries[selected.Id].Buy()) return;
        Scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopWindows.CashRegister);
        Refresh();
    }

    private void ShowInfo()
    {
        var cell=selected;
        var entry=cell == null ? null : entries[cell.Id];
        void Line(string key,string text) => Slot(key).GetComponent<TMP_Text>().text=text ?? "";
        Line("fundsLabel",Format("available_credit","").TrimEnd(' ',':','：','\u00a0'));
        Line("funds",Shop.Player.Credits.ToString());
        Line("favorLabel",Format("favor","").TrimEnd(' ',':','：','\u00a0'));
        Line("favor",Shop.Get<NetworkAccount>().NetworkFavor.ToString());
        Line("title",entry?.Name); Line("subtitle",cell == null ? "" : cell.Subtitle?.Invoke() ?? groups.First(g => g.Cells.Contains(cell)).Title);
        Line("description",cell?.Description?.Invoke() ?? entry?.Description?.Invoke());
        void Optional(string key, string value)
        {
            Line(key,value);
            Slot(key).gameObject.SetActive(!string.IsNullOrEmpty(value));
        }
        bool purchased = entry?.Purchased() == true;
        var missing = purchased ? null : entry?.Missing?.Invoke();
        var note = purchased || !string.IsNullOrEmpty(missing) ? null : entry?.Note?.Invoke();
        string message = purchased ? cell.HeldMessage?.Invoke() ?? Text("active")
            : !string.IsNullOrEmpty(missing) ? Format("prerequisite",missing)
            : note ?? "";
        Optional("message",message);
        Slot("message").GetComponent<TMP_Text>().color = purchased || !string.IsNullOrEmpty(note) ? art.CooldownInk : art.WarningInk;
        int days = entry?.Cooldown?.Invoke() ?? 0;
        Optional("cooldown",days == 0 ? "" : Format("cooldown",days));
        bool showPurchase = entry != null && !purchased && string.IsNullOrEmpty(missing);
        use.gameObject.SetActive(showPurchase);
        if (!showPurchase) return;
        use.interactable=entry.CanBuy();
        Slot("useBorder").GetComponent<Image>().color=use.interactable ? art.UseBorder : art.UnavailableUseBorder;
        Slot("useLabel").GetComponent<TMP_Text>().color=use.interactable ? art.UseInk : new Color(art.UseInk.r,art.UseInk.g,art.UseInk.b,.3f);
        Slot("price").GetComponent<TMP_Text>().color=use.interactable ? art.UseInk : art.UnavailableUseInk;
        Line("useLabel",Text("unlock"));
        Line("price",Format("cost",entry.Price()));
    }
    public override void Unmount()
    {
        if (Surface) Scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.PanelButton);
        base.Unmount();
    }
    private Image Plate(RectTransform parent,string name,float x,float y,float width,float height,Sprite sprite) =>
        WindowUI.Image(WindowUI.Box(parent,name,x,y,width,height),sprite,Color.white);
    private TextMeshProUGUI Caption(RectTransform parent,string value,float size)
    {
        var label=WindowUI.Label(WindowUI.Stretch(parent,"Caption"),Scene.ViewResources.Font,size,TextAlignmentOptions.Center);
        label.text=value; label.raycastTarget=false; label.color=Scene.ViewResources.TextColor;
        return label;
    }
}
