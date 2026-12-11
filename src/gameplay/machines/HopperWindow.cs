using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Machines;

internal sealed partial class Hopper
{
    private string infoLink, infoOrder, infoKeep, lastName;
    private int shownOrder = -1, shownKeep = -1;
    private long shownRevision;
    private void UpdateReadings()
    {
        string name = OutletItem?.DisplayName;
        long revision = text["linked"].Revision;
        if (revision == shownRevision && shownOrder == order && keep == shownKeep && name == lastName) return;
        lastName = name; shownOrder = order; shownKeep = keep; shownRevision = revision;
        infoLink = name == null ? text["unlinked"].Value : text["linked"].Format(name);
        infoKeep = text["keep"].Format(keep);
        string window = order <= 5 ? "before" : order <= 10 ? "after_machines" : "after_all";
        infoOrder = text["order"].Format(order, text[window].Value);
    }
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (!IsIntake) return;
        UpdateReadings();
        output.Add(new ItemInfoEntry(infoLink)); output.Add(new ItemInfoEntry(infoOrder)); output.Add(new ItemInfoEntry(infoKeep));
    }
    public ItemWindowContent Build(IGameItem item)
    {
        var shop = ChargingEquipment.ShopOf(item);
        if (shop == null) return null;
        WindowCaption Caption(string key) => new(_ => text[key].Value);
        WindowValue<T> Value<T>(Func<T> read) => new(read,(mount,changed) =>
        {
            item.Components.InformationChanged += changed;
            mount.OnClose(() => item.Components.InformationChanged -= changed);
        });
        WindowElement Info(Func<string> read) => WindowUI.ReactiveText(Value(read),(_,value) => value);
        var colors = new WindowElement[9];
        for (int i=0; i<colors.Length; i++)
        {
            int n=i;
            colors[i] = WindowUI.Toggle((i+1).ToString(), Value(() => Color == n), active => { if (active) { Color = n; MarkDataChanged(); } });
        }
        var children = new List<WindowElement> { Info(() => text["color"].Value), WindowUI.Row(colors),
            WindowUI.Button(Caption("transfer"), () => Run()) };
        if (IsIntake)
        {
            children.Add(WindowUI.Row(WindowUI.Button(Caption("copy"),() => { if (routes != null) routes.Clipboard=Settings(); MarkDataChanged(); }),
                WindowUI.Button(Caption("paste"),() => { if (routes?.Clipboard != null) Apply(routes.Clipboard); }),
                WindowUI.Button(Caption("unlink"),() => { outlet = null; MarkDataChanged(); })));
            children.Add(Info(() => { UpdateReadings(); return infoLink; }));
            children.Add(Info(() => { UpdateReadings(); return infoOrder; }));
            children.Add(WindowUI.Slider(new(1,15,1),Value(()=>(float)order), v => Order = (int)v));
            children.Add(Info(() => { UpdateReadings(); return infoKeep; }));
            children.Add(WindowUI.Slider(new(0,20,1),Value(()=>(float)keep), v => KeepPerType = (int)v));
            children.Add(WindowUI.Row(WindowUI.Toggle(Caption("on_add"),Value(()=>onAdd), v=> { onAdd=v; MarkDataChanged(); }),
                WindowUI.Toggle(Caption("on_move"),Value(()=>onMove), v=> { onMove=v; MarkDataChanged(); })));
            children.Add(WindowUI.RadioGroup(new[] { Caption("all"), Caption("allow"), Caption("block") },Value(()=>filterMode),
                mode => { filterMode = mode; if (mode == 0) StopPicking(); MarkDataChanged(); }));
            children.Add(WindowUI.Toggle(Caption("add"),Value(()=>selecting), v=>
            {
                StopPicking();
                if (v)
                {
                    selecting=true;
                    pick = shop.Get<ShopItemActions>().PickItems(Owner, hit => { if (CanFilter(hit)) UseFilter(hit); }, () => { selecting=false; MarkDataChanged(); });
                }
                MarkDataChanged();
            }));
            children.Add(Info(() => string.Join(", ", filter.Select(id => shop.Texts.Bind(id,"name").Value))));
        }
        var body = WindowUI.Column(children.ToArray());
        return new ItemPanelWindow(mount => { mount.OnClose(StopPicking); body(mount); });
    }
    private IDisposable pick;
    private void StopPicking() { pick?.Dispose(); pick=null; selecting=false; }
}
