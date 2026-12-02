using System;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class ScratchTicketWindow : IWindow,IWindowFocus,IPositionedWindow
{
    private readonly ScratchTicket ticket;
    private RectTransform[] layers;
    private UnityShopScene scene;
    public RectTransform Surface => layers?[0];
    internal ScratchTicketWindow(ScratchTicket ticket) => this.ticket = ticket;
    public void Mount(WindowHost host)
    {
        scene = (UnityShopScene)host.Scene;
        var shop = scene.Session; var ui = scene.ViewResources;
        long prize = ticket.UnitValue;
        if (ticket.Redeem(shop.Player))
        {
            scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopWindows.CashRegister);
            scene.ShowScratchPayout(prize);
            host.Close(this);
            return;
        }
        ticket.Open(shop.Player);
        var skin = ui.ScratchArtwork ?? throw new InvalidOperationException("Missing scratch ticket artwork.");
        layers = skin.Build(scene.WindowRoot);
        scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopDocumentWindow.Pickup);
        WindowInput.BindSurface(Surface,this);
        Surface.gameObject.AddComponent<PaperWindowLayout>().Bind(Surface,scene.WindowRoot,1920);
        if (skin.Slots.ContainsKey("close")) Bind("close",() => host.Close(this));
        var back = skin.Slot(layers,"back");
        var spots = new RectTransform[3];
        for (int i=0;i<3;i++)
        {
            int spot = i;
            var rect = spots[i] = skin.Slot(layers,"spot"+(i+1));
            var image = WindowUI.Stretch(rect,"Symbol").gameObject.AddComponent<RawImage>();
            image.raycastTarget = false; image.texture = ui.ScratchSymbols[ticket.Symbol(i)-1];
            if (!ticket.Revealed(i))
            {
                image.gameObject.AddComponent<ScratchCoating>().Bind(image,ui.ScratchFoil,shop.Player.HeldItems.Count(WeeklyLotteryContent.CoinEffect)>0 ? 7 : 5,() => ticket.StartScratching(shop.Player),() => ticket.Reveal(spot,shop.Player));
            }
            rect.gameObject.SetActive(true);
        }
        back.gameObject.SetActive(false);
        if (skin.Slots.ContainsKey("turn")) Bind("turn",() =>
        {
            scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopDocumentWindow.Drop);
            bool show = !back.gameObject.activeSelf; back.gameObject.SetActive(show);
            foreach (var spot in spots) spot.gameObject.SetActive(!show);
        });
        void Bind(string key,Action action)
        {
            var rect = skin.Slot(layers,key);
            WindowUI.Button(rect.GetComponent<Image>() ?? WindowUI.Image(rect,null,Color.clear),action);
        }
    }
    public void BringToFront() => Surface?.SetAsLastSibling();
    public void Unmount()
    {
        if (Surface)
        {
            scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopDocumentWindow.Drop);
            Surface.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(Surface.gameObject);
        }
        layers = null;
    }
}

internal sealed class ScratchCoating : MonoBehaviour,IPointerDownHandler,IDragHandler,IBeginDragHandler
{
    private const int Size = 56;
    private Texture2D texture;
    private Color32[] pixels;
    private Material foil;
    private RawImage graphic;
    private int uncovered, radius;
    private Action reveal, onFirstRub;
    private RectTransform surface;
    private Vector2Int previous;
    private bool touching;
    internal void Bind(RawImage image,Material material,int radius,Action onFirstRub,Action reveal)
    {
        surface = image.rectTransform; this.reveal = reveal; this.radius=radius; this.onFirstRub=onFirstRub;
        graphic = image;
        image.raycastTarget = true;
        foil = material && material.HasProperty("_MaskTex") ? new Material(material) : null;
        if (!foil)
        {
            graphic = WindowUI.Stretch(surface,"Coating").gameObject.AddComponent<RawImage>();
            graphic.raycastTarget = false;
        }
        pixels = new Color32[Size*Size];
        for (int i=0; i<pixels.Length; i++) pixels[i] = foil ? new Color32(0,0,0,255) : new Color32(151,149,150,255);
        texture = new Texture2D(Size,Size,TextureFormat.RGBA32,false) { filterMode = FilterMode.Point };
        texture.SetPixels32(pixels); texture.Apply();
        if (foil) { foil.SetTexture("_MaskTex",texture); image.material = foil; }
        else graphic.texture = texture;
    }
    public void OnBeginDrag(PointerEventData e) { }
    public void OnPointerDown(PointerEventData e) => Rub(e,true);
    public void OnDrag(PointerEventData e) => Rub(e,false);
    private void Rub(PointerEventData e,bool begin)
    {
        if (reveal == null || e.button != PointerEventData.InputButton.Left ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(surface,e.position,e.pressEventCamera,out var local)) return;
        var rect = surface.rect;
        if (!rect.Contains(local)) { touching = false; return; }
        var pos = Rect.PointToNormalized(rect,local);
        var next = Vector2Int.RoundToInt(new Vector2(pos.x,pos.y)*(Size-1));
        if (begin || !touching) previous = next;
        onFirstRub?.Invoke(); onFirstRub=null;
        touching = true;
        int steps = Math.Max(1,Math.Max(Math.Abs(next.x-previous.x),Math.Abs(next.y-previous.y)));
        int before = uncovered;
        for (int step=1;step<=steps;step++)
        {
            int cx = previous.x + (next.x-previous.x)*step/steps, cy = previous.y + (next.y-previous.y)*step/steps;
            for (int y=Math.Max(0,cy-radius);y<=Math.Min(Size-1,cy+radius);y++)
                for (int x=Math.Max(0,cx-radius);x<=Math.Min(Size-1,cx+radius);x++)
                {
                    int i=y*Size+x;
                    if ((x-cx)*(x-cx)+(y-cy)*(y-cy)>radius*radius || pixels[i].a==0) continue;
                    pixels[i]=new Color32(255,255,255,0); uncovered++;
                }
        }
        previous = next;
        if (uncovered == before) return;
        if (uncovered*4 >= Size*Size*3)
        {
            var done = reveal; reveal = null;
            if (foil) graphic.material = null; else graphic.gameObject.SetActive(false);
            surface.GetComponent<RawImage>().raycastTarget = false;
            done(); return;
        }
        texture.SetPixels32(pixels); texture.Apply();
    }
    private void OnDestroy() { if (texture) Destroy(texture); if (foil) Destroy(foil); }
}
