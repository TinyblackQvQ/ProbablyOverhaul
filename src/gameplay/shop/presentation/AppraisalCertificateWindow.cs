using System;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProbablyOverhaul.Unity;

internal sealed class AppraisalCertificateWindow : IWindow, IWindowFocus, IPositionedWindow, ILanguageRoot
{
    private sealed class Row
    {
        internal AppraisalTypeDefinition Type;
        internal TMP_Text Name, Allowed;
        internal RectTransform Info;
        internal Toggle Toggle;
        internal string Reason { get; set; }
    }
    private UnityShopScene scene;
    private ShopSession shop;
    private TMP_Text title, intro, closeText;
    private Row[] rows;
    private AppraisalTypeDefinition[] types;
    private IDisposable language;
    public RectTransform Surface { get; private set; }

    public void Mount(WindowHost host)
    {
        scene = (UnityShopScene)host.Scene;
        shop = scene.Session;
        var art = scene.PaperForm;
        var form = art.Create(host,this,new Vector2(420,300));
        Surface = form.Surface;
        title = form.Title;
        var body = form.Body;
        intro = art.AddLabel(body);
        var content = art.AddScroll(body,170).content;
        void Close() => host.Close(this);
        types = AppraisalGuild.Unlocked(shop);
        rows = new Row[types.Length];
        for (int i=0; i<types.Length; i++)
        {
            var type = types[i];
            var line = PaperFormControls.Row(content,type.Id.FullId,6,TextAnchor.MiddleLeft);
            var row = rows[i] = new Row { Type = type, Name = art.AddLabel(line) };
            PaperFormControls.Space(line);
            var info = art.AddLabel(line);
            info.text = "<sprite name=\"info\" tint=1>";
            info.raycastTarget = true;
            row.Info = info.rectTransform;
            var hint = info.gameObject.AddComponent<ShopControlHover>();
            hint.Enter = () => scene.SetControlHint(row.Reason);
            hint.Exit = () => scene.SetControlHint(null);
            row.Toggle = art.AddToggle(line,"",allowed =>
            {
                AppraisalGuild.TrySetAllowed(shop,type,allowed);
                Refresh();
            },out row.Allowed);
        }
        var footer = PaperFormControls.Row(body,"Actions",4,TextAnchor.UpperLeft);
        PaperFormControls.Space(footer);
        art.AddButton(footer,"",Close,out closeText);
        language = shop.Texts.MountRoot(this);
        scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopDocumentWindow.Pickup);

    }

    void ILanguageRoot.OnLanguageChanged(LanguageChange _)
    {
        var art = scene.PaperForm;
        PaperFormControls.RefreshFont(art.Frame,"title",title);
        PaperFormControls.RefreshFont(art.Label,"text",intro);
        PaperFormControls.RefreshFont(art.Button,"text",closeText);
        foreach (var row in rows)
        {
            PaperFormControls.RefreshFont(art.Label,"text",row.Name);
            PaperFormControls.RefreshFont(art.Label,"text",row.Info.GetComponent<TMP_Text>());
            PaperFormControls.RefreshFont(art.Toggle,"text",row.Allowed);
        }
        Refresh();
    }
    private void Refresh()
    {
        title.text = shop.Text("UI","ui_appraisal_items_title");
        intro.text = shop.Text("UI","ui_appraisal_items_intro");
        closeText.text = shop.Text("MainMenu","close");
        string allowed = shop.Text("UI","ui_appraisal_items_allowed");
        int count = AppraisalGuild.Pool(shop).Length;
        bool canProgress = AppraisalClient.Rank(shop) < 3 && !shop.Player.Get<StoryFlags>().Get<bool>("appraisal.declined");
        foreach (var row in rows)
        {
            bool canBlock = AppraisalGuild.CanBlock(shop,row.Type,types);
            bool blocked = AppraisalGuild.Blocked(shop,row.Type,types);
            row.Name.text = row.Type.Name?.ResolveIn(shop.Texts,shop.Text) ?? row.Type.Id.Id;
            row.Allowed.text = allowed;
            row.Toggle.SetIsOnWithoutNotify(!blocked);
            row.Toggle.interactable = canBlock && (blocked || count>1);
            row.Info.gameObject.SetActive(!row.Toggle.interactable);
            row.Reason = shop.Text("UI",canBlock ? "ui_appraisal_items_locked_last" : canProgress ? "ui_appraisal_items_locked" : "ui_appraisal_items_locked_final");
        }
        LayoutRebuilder.ForceRebuildLayoutImmediate(Surface);
    }

    public void BringToFront() => Surface.SetAsLastSibling();
    public void Unmount()
    {
        language?.Dispose();
        scene?.SetControlHint(null);
        if (Surface) { Surface.gameObject.SetActive(false); Object.Destroy(Surface.gameObject); Surface = null; }
    }
}
