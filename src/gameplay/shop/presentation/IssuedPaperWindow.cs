using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class IssuedPaperWindow : IWindow,IWindowFocus,IPositionedWindow
{
    private readonly IGameItem item;
    private readonly bool newspaper;
    private WindowHost host;
    public RectTransform Surface { get; private set; }
    internal IssuedPaperWindow(IGameItem item,bool newspaper) { this.item=item; this.newspaper=newspaper; }
    public void Mount(WindowHost host)
    {
        this.host = host;
        var scene = (UnityShopScene)host.Scene;
        var art = newspaper ? scene.ViewResources.NewspaperSheet : scene.ViewResources.SecurityReceipt;
        var parts = art.Build(scene.WindowRoot);
        Surface = parts[0];
        RectTransform Slot(string key) => art.Slot(parts,key);
        if (newspaper)
        {
            var articles = item.Get<NewspaperEdition>().Articles;
            int page = Mathf.Clamp(articles.Count-1,0,3);
            for (int i=0;i<4;i++) Slot("layout"+i).gameObject.SetActive(page==i);
            for (int i=0;art.Slots.ContainsKey(page+"/"+i);i++)
            {
                var key = page+"/"+i;
                Slot(key).gameObject.SetActive(i<articles.Count);
                if (i>=articles.Count) continue;
                Slot(key+"title").GetComponent<TMP_Text>().text = articles[i].Title;
                Slot(key+"body").GetComponent<TMP_Text>().text = articles[i].Body;
            }
        }
        else
        {
            var note = item.Get<HandwrittenNote>();
            Slot("title").GetComponent<TMP_Text>().text = note.Heading ?? item.DisplayName;
            Slot("body").GetComponent<TMP_Text>().text = note.Body ?? item.Description;
        }
        WindowInput.BindSurface(Surface,this);
        Surface.gameObject.AddComponent<ShopPaperDrag>().Focus = () => host.Focus(this);
        Surface.gameObject.AddComponent<PaperWindowLayout>().Bind(Surface,scene.WindowRoot,1920);
        if (art.Slots.ContainsKey("close")) WindowUI.Button(Slot("close").GetComponent<Image>(),() => host.Close(this));
        item.Destroyed += Close;
        scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopDocumentWindow.Pickup);
    }
    private void Close(IGameItem _) => host.Close(this);
    public void BringToFront() => Surface.SetAsLastSibling();
    public void Unmount()
    {
        item.Destroyed -= Close;
        if (Surface) { Surface.gameObject.SetActive(false); Object.Destroy(Surface.gameObject); }
    }
}
