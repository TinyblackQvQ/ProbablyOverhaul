using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class AppraisalCertificateWindow : IWindow,IWindowFocus,IPositionedWindow
{
    private ShopFloatingWindow frame;
    private UnityShopScene scene;
    public RectTransform Surface => frame.Root;

    public void Mount(WindowHost host)
    {
        scene=(UnityShopScene)host.Scene;
        var shop=scene.Session;
        var font=scene.ViewResources.Font;
        string Text(string key) => shop.Text("UI",key);
        var body=new GameObject("Appraisal types",typeof(RectTransform)).GetComponent<RectTransform>();
        body.sizeDelta=new Vector2(420,280);
        frame=new ShopFloatingWindow(scene.WindowRoot,body,scene.ViewResources,Text("ui_appraisal_items_title"),()=>host.Close(this));
        frame.Root.gameObject.SetActive(true);
        WindowInput.Bind(frame.Root,this);
        frame.Root.anchorMin=frame.Root.anchorMax=frame.Root.pivot=new Vector2(.5f,.5f);
        frame.Root.anchoredPosition=Vector2.zero;
        var heading=WindowUI.Label(WindowUI.Box(body,"Introduction",8,5,404,46),font,16,TMPro.TextAlignmentOptions.Left);
        heading.text=Text("ui_appraisal_items_intro");
        var viewport=WindowUI.Box(body,"Types",8,53,404,170);
        viewport.gameObject.AddComponent<RectMask2D>();
        WindowUI.Image(viewport,null,Color.clear).raycastTarget=true;
        var types=AppraisalGuild.Unlocked(shop);
        var rows=WindowUI.Box(viewport,"Entries",0,0,404,42*types.Length);
        var scroll=viewport.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal=false; scroll.viewport=viewport; scroll.content=rows;
        var toggles=new Toggle[types.Length];
        var locks=new RectTransform[types.Length];
        var explanations=new string[types.Length];
        void Refresh()
        {
            int allowed=AppraisalGuild.Pool(shop).Length;
            for (int i=0;i<types.Length;i++)
            {
                bool blocked=AppraisalGuild.Blocked(shop,types[i],types);
                toggles[i].SetIsOnWithoutNotify(!blocked);
                bool canBlock = AppraisalGuild.CanBlock(shop,types[i],types);
                toggles[i].interactable=canBlock && (blocked || allowed>1);
                locks[i].gameObject.SetActive(!toggles[i].interactable);
                string reason = canBlock ? "locked_last" : shop.Player.Get<StoryFlags>().Get<bool>("appraisal.declined") ? "locked_final" : "locked";
                explanations[i]=shop.Texts.Bind(new Resources.ResourceId("ps","interface","appraisal"),reason).Value;
            }
        }
        for (int i=0;i<types.Length;i++)
        {
            var type=types[i];
            var row=WindowUI.Box(rows,type.Id.FullId,0,42*i,404,38);
            var name=WindowUI.Label(WindowUI.Box(row,"Name",0,0,198,38),font,16,TMPro.TextAlignmentOptions.Left);
            name.overflowMode=TMPro.TextOverflowModes.Ellipsis;
            name.text=type.Name?.Resolve(shop.Text) ?? type.Id.Id;
            var toggle=toggles[i]=WindowUI.Toggle(WindowUI.Box(row,"Selection",230,0,172,38),font,Text("ui_appraisal_items_allowed"),true);
            var bounds=(RectTransform)toggle.transform;
            bounds.anchorMin=Vector2.zero; bounds.anchorMax=Vector2.one; bounds.offsetMin=bounds.offsetMax=Vector2.zero;
            var info = locks[i] = WindowUI.Box(row,"Restriction",202,2,24,32);
            WindowUI.Image(info,null,Color.clear).raycastTarget=true;
            WindowUI.Label(WindowUI.Stretch(info,"Information"),font,16,TMPro.TextAlignmentOptions.Center).text="<sprite name=\"info\" tint=1>";
            var hover=info.gameObject.AddComponent<ShopControlHover>();
            int index=i;
            hover.Enter=()=>scene.SetControlHint(explanations[index]); hover.Exit=()=>scene.SetControlHint(null);
            toggle.onValueChanged.AddListener(allowed=>
            {
                if (AppraisalGuild.CanBlock(shop,type,types) && (allowed || AppraisalGuild.Pool(shop).Length>1))
                    shop.Player.Get<StoryFlags>().Set("appraisal.blocked/"+type.Id.FullId,!allowed);
                Refresh();
            });
        }
        Refresh();
        var close=WindowUI.Button(WindowUI.Box(body,"Close",286,234,120,36),font,shop.Text("MainMenu","close"),()=>host.Close(this));
        var button=(RectTransform)close.transform;
        button.anchorMin=Vector2.zero; button.anchorMax=Vector2.one; button.offsetMin=button.offsetMax=Vector2.zero;
    }
    public void BringToFront() => frame.BringToFront();
    public void Unmount() { scene?.SetControlHint(null); if (frame?.Root != null) Object.Destroy(frame.Root.gameObject); }
}
