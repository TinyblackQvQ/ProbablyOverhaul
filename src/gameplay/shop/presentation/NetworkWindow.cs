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

internal sealed class NetworkArtwork
{
    internal ShopPanelArtwork Panel;
    internal Sprite Tab, ActiveTab;
    internal Sprite Card, Header, Slot, Border, Owned, Cost, Unavailable, Connector;
    internal Color CostInk, UnavailableInk;
    internal readonly HashSet<ResourceId> Hidden = new();
    internal Func<ISet<ResourceId>,List<CardGroup>> Build;
    internal sealed class CardGroup
    {
        internal string Tab, Title;
        internal bool Wide;
        internal int Rows;
        internal readonly List<Cell> Cells = new();
    }
    internal sealed class Cell
    {
        internal ResourceId Id;
        internal int X,Y;
        internal bool Link;
        internal Sprite Icon;
        internal Func<string> Description;
    }
}

internal sealed class NetworkWindow : ShopInformationSheet
{
    private readonly NetworkArtwork art;
    private readonly Dictionary<ResourceId,Entry> entries = new();
    private sealed class Entry
    {
        internal string Name;
        internal Func<string> Description, Missing;
        internal Func<long> Price;
        internal Func<int> Cooldown;
        internal Func<bool> Purchased, CanBuy, Buy;
    }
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
        foreach (var upgrade in Shop.Catalog.NetworkUpgrades)
            entries[upgrade.Id] = new Entry { Name=upgrade.Title.Resolve(Shop.Text), Price=() => Shop.NetworkPrice(upgrade),
                Purchased=() => Shop.HasNetworkUpgrade(upgrade.Id),CanBuy=() => Shop.CanPurchaseNetworkUpgrade(upgrade),
                Buy=() => Shop.TryPurchaseNetworkUpgrade(upgrade.Id), Cooldown=() => Shop.NetworkCooldown(upgrade),
                Missing=() => string.Join(", ",upgrade.Prerequisites
                    .Where(id => !Shop.HasNetworkUpgrade(id)).Select(id => entries[id].Name)) };
        groups = art.Build(new HashSet<ResourceId>(entries.Keys));
        var placed = new HashSet<ResourceId>(groups.SelectMany(group => group.Cells).Select(cell => cell.Id));
        var others = new Dictionary<string,NetworkArtwork.CardGroup>();
        void Place(ResourceId id,string title)
        {
            if (!others.TryGetValue(title,out var group))
            {
                group = new NetworkArtwork.CardGroup { Tab=Text("basic"),Title=title };
                others.Add(title,group); groups.Add(group);
            }
            int index = group.Cells.Count;
            group.Rows = index/3+1;
            group.Cells.Add(new NetworkArtwork.Cell { Id=id,X=index%3,Y=index/3 });
        }
        foreach (var upgrade in Shop.Catalog.NetworkUpgrades)
            if (!placed.Contains(upgrade.Id) && !art.Hidden.Contains(upgrade.Id)) Place(upgrade.Id,Text("title"));
        foreach (var service in Shop.Catalog.PhoneServices)
        {
            entries[service.Id] = new Entry { Name=service.LocalizedName?.Resolve(Shop.Text) ?? service.Name,
                Description=() => service.Description, Price=() => service.Cost, Purchased=() => Shop.HasPhoneUpgrade(service.Id),
                CanBuy=() => Shop.CanUsePhoneService(service),Buy=() => Shop.TryUsePhoneService(service.Id) };
            Place(service.Id,service.Group ?? Text("title"));
        }
        scroll = Skin.BindScroll(Parts,Slot("grid"));
        var face = Slot("use").GetComponent<Image>() ?? WindowUI.Image(Slot("use"),null,Color.clear);
        use = WindowUI.Button(face,() => { if (selected != null && entries[selected.Id].Buy()) Draw(); });
        tab = groups.FirstOrDefault()?.Tab;
        Draw();
    }
    private void Draw()
    {
        foreach (var node in dynamic) { node.gameObject.SetActive(false); UnityEngine.Object.Destroy(node.gameObject); }
        dynamic.Clear();
        var tabs = Slot("tabs");
        int i=0;
        foreach (var name in groups.Select(group => group.Tab).Distinct())
        {
            var button = Plate(tabs,"Tab",i++*268,0,256,42,name==tab ? art.ActiveTab : art.Tab);
            dynamic.Add(button.rectTransform);
            Caption(button.rectTransform,name,24);
            WindowUI.Button(button,() => { tab=name; selected=null; Draw(); scroll.verticalNormalizedPosition=1; });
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
                Caption(Plate(plate.rectTransform,"Heading",0,0,w,42,art.Header).rectTransform,group.Title,24);
                foreach (var cell in group.Cells) DrawSlot(plate.rectTransform,cell);
                height=Mathf.Max(height,h);
            }
            y+=height+16;
        }
        grid.sizeDelta=new Vector2(grid.sizeDelta.x,Mathf.Max(0,y-16));
        Select(selected);
    }
    private void DrawSlot(RectTransform card,NetworkArtwork.Cell cell)
    {
        var entry=entries[cell.Id];
        float x=31+cell.X*108, y=74+cell.Y*116;
        if (cell.Link) Plate(card,"Connector",x+84,y+40,24,4,art.Connector);
        var slot=Plate(card,"Slot",x,y,84,84,art.Slot);
        if (cell.Icon)
            Plate(slot.rectTransform,"Icon",6,6,72,72,cell.Icon).preserveAspect=true;
        else Caption(slot.rectTransform,entry.Name,15);
        Plate(slot.rectTransform,"Border",0,0,84,84,entry.Purchased() ? art.Owned : art.Border);
        if (!entry.Purchased())
        {
            bool available = entry.CanBuy();
            var tag = Plate(slot.rectTransform,"Price",14,72,56,22,available ? art.Cost : art.Unavailable).rectTransform;
            var price = Caption(tag,entry.Price().ToString(),20);
            price.color = available ? art.CostInk : art.UnavailableInk;
            price.enableWordWrapping = false;
            float width = Mathf.Max(56,price.preferredWidth + 12);
            tag.sizeDelta = new Vector2(width,22);
            tag.anchoredPosition = new Vector2((84 - width) * .5f,-72);
        }
        WindowUI.Button(slot,() => Select(cell));
    }
    private void Select(NetworkArtwork.Cell cell)
    {
        selected=cell;
        var entry=cell == null ? null : entries[cell.Id];
        void Line(string key,string text) => Slot(key).GetComponent<TMP_Text>().text=text ?? "";
        Line("fundsLabel",Format("available_credit","").TrimEnd(' ',':','：','\u00a0'));
        Line("funds",Shop.Player.Credits.ToString());
        Line("favorLabel",Format("favor","").TrimEnd(' ',':','：','\u00a0'));
        Line("favor",Shop.NetworkFavor.ToString());
        Line("title",entry?.Name); Line("subtitle",cell == null ? "" : groups.First(g => g.Cells.Contains(cell)).Title);
        Line("description",cell?.Description?.Invoke() ?? entry?.Description?.Invoke());
        var missing=entry?.Missing?.Invoke();
        Line("message",string.IsNullOrEmpty(missing) ? "" : Format("prerequisite",missing));
        int days = entry?.Cooldown?.Invoke() ?? 0;
        Line("cooldown",days == 0 ? "" : Format("cooldown",days));
        use.gameObject.SetActive(entry!=null && !entry.Purchased());
        if (entry==null) return;
        use.interactable=entry.CanBuy();
        Line("useLabel",Text("unlock"));
        Line("price",Format("cost",entry.Price()));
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
