using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Story;

namespace ProbablyOverhaul.Shop;

internal sealed class NoteTemplate
{
    internal readonly TextRef Title, Body, Signature;
    internal readonly ResourceId Id;
    private readonly object[] arguments;
    private readonly Func<IGameItem, object[]> dynamicArguments;
    internal NoteTemplate(ResourceId id, TextRef title, TextRef body, TextRef signature, params object[] arguments)
    {
        Id = id; Title = title; Body = body; Signature = signature; this.arguments = arguments;
    }
    internal NoteTemplate(ResourceId id, TextRef title, TextRef body, TextRef signature, Func<IGameItem, object[]> dynamicArguments)
    {
        Id = id; Title = title; Body = body; Signature = signature; arguments = Array.Empty<object>(); this.dynamicArguments = dynamicArguments;
    }
    internal string ReadBody(IGameItem owner = null)
    {
        var args = dynamicArguments != null ? dynamicArguments(owner) : arguments;
        return args == null || args.Length == 0 ? Body.Value : Body.Format(args);
    }
}

/// <summary>Text written on one physical note. The heading can differ from its inventory name.</summary>
public sealed class HandwrittenNote : ItemComponent, IItemStateComponent
{
    private readonly IReadOnlyDictionary<ResourceId, NoteTemplate> templates;
    private NoteTemplate template;
    private string heading, body, signature;
    public string Heading => template?.Title.Value ?? heading;
    public string Body => template?.ReadBody(Owner) ?? body;
    public string Signature => template?.Signature.Value ?? signature;
    public HandwrittenNote() { }
    internal HandwrittenNote(IReadOnlyDictionary<ResourceId, NoteTemplate> templates) => this.templates = templates;
    public void Write(string heading, string body, string signature)
    {
        template = null;
        this.heading = heading; this.body = body; this.signature = signature;
        MarkDataChanged();
    }
    internal void Print(ResourceId id)
    {
        if (templates == null || !templates.TryGetValue(id, out var entry)) throw new ArgumentException("Unknown note template: " + id);
        template = entry;
        heading = body = signature = null;
        MarkDataChanged();
    }
    public string StateKey => "ps::component/handwritten_note";
    public int SchemaVersion => 1;
    public JObject SaveData() => template != null ? new() { ["template"] = template.Id.FullId } :
        new() { ["heading"] = heading, ["body"] = body, ["signature"] = signature };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data == null) throw new ArgumentException("Invalid handwritten note.");
        if (data["template"] != null) Print(ResourceId.Parse((string)data["template"]));
        else Write((string)data["heading"], (string)data["body"], (string)data["signature"]);
    }
}

public interface ISlipText : IItemComponent { string Body { get; set; } }

internal sealed class SlipText : ItemComponent, ISlipText, IItemStateComponent
{
    private string body = "";
    public string Body
    {
        get => body;
        set
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            if (value == body) return;
            body = value;
            MarkDataChanged();
        }
    }
    public string StateKey => "ps::component/slip_text";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["body"] = Body };
    public void ReadData(JObject data, int version)
    {
        if (version != 1 || data?["body"]?.Type != JTokenType.String) throw new ArgumentException("Invalid slip body.");
        Body = (string)data["body"];
    }
}

public sealed class NewspaperEdition : ItemComponent, IItemStateComponent, ILateNightProcessor
{
    public IReadOnlyList<(string Title,string Body)> Articles { get; private set; } = Array.Empty<(string,string)>();
    public void SetArticles(IEnumerable<(string Title,string Body)> articles) => Articles = Array.AsReadOnly(articles.ToArray());
    public void ProcessLateNight() => Owner.Destroy();
    public string StateKey => "ps::component/newspaper_edition";
    public int SchemaVersion => 1;
    public JObject SaveData() => new() { ["articles"] = new JArray(Articles.Select(a => new JObject { ["title"]=a.Title,["body"]=a.Body })) };
    public void ReadData(JObject data,int version) => SetArticles(((JArray)data["articles"]).Select(a => ((string)a["title"],(string)a["body"])));
}

public sealed class ShopDocuments : ProbablyOverhaul.Components.IComponent
{
    private readonly ShopSession ownerShop;
    internal ShopDocuments(ShopSession shop) => ownerShop = shop;

    public bool NewspaperToTrash { get; set; }

    /// <summary>Issues a physical document. Its title, body and optional structured data belong to this instance.</summary>
    public IGameItem IssueDocument(ResourceId definition,string title,string body,Action<IGameItem> prepare = null, ShopArea preferred = ShopArea.FrontCounter)
    {
        ownerShop.RequireAccess();
        var item = ownerShop.ItemFactory.Create(definition);
        try
        {
            if (item.TryGet<HandwrittenNote>(out var note)) note.Write(title, body, "");
            else
            {
                if (title != null) item.CustomName = title;
                if (item.TryGet<ISlipText>(out var slip)) slip.Body = body ?? "";
                else item.CustomDescription = body;
            }
            prepare?.Invoke(item);
        }
        catch { item.Destroy(); throw; }
        if (preferred == ShopArea.FrontCounter || !ShopSession.PlaceDetached(ownerShop.GetGrid(preferred), item))
            ownerShop.RestoreItem(item, ShopArea.FrontCounter);
        return item;
    }
}

internal static class IssuedDocuments
{
    internal static readonly ResourceId Slip = StockItem.Item("sec_slip"), Newspaper = StockItem.Item("newspaper");
    internal static readonly ResourceId GeneralSlip = StockItem.Item("slip");
    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            w.OnShopCreated(shop => shop.Set(new ShopDocuments(shop)));
            w.Categories.TryGet(StockItem.Category("dossier_item"), out var dossier);
            w.Categories.TryGet(StockItem.Category("document"), out var document);
            w.Edit(w.Shop.AreaAdmission(ShopArea.Dossier)).Replace(item =>
                item.Categories.Contains(dossier) || item.Categories.Contains(document));
        });
        plan.OnRegister(BuiltInFlows.Items,w =>
        {
            var general = new ReadableDocument(StockItem.Document("slip"), item => (item.Get<ISlipText>().Body, ""));
            StockItem.Define(w, "slip", "Note", 0, "Items/items_misc", "slip", 1, 1, b =>
            {
                b.Add<ISlipText>(new SlipText());
                var tip = new MarketTipSlip(w.Texts);
                b.Add<IMarketTipSlip>(tip); b.Add<ILateNightProcessor>(tip);
                b.Add<ReadableDocument>(general);
            }, "document");
            w.SetWindowBuilder(GeneralSlip, ItemDocumentWindow.FromItem);
            StockItem.Define(w,"sec_slip","Security receipt",0,"Items/items_misc","sec_slip",2,1,
                b => b.Add<HandwrittenNote>(new HandwrittenNote()),"document");
            StockItem.Define(w,"newspaper","Newspaper",0,"Items/itematlas","newspaper",3,2,b => {
                var edition = new NewspaperEdition(); b.Add<NewspaperEdition>(edition); b.Add<ILateNightProcessor>(edition);
            },"document");
            w.SetWindowBuilder(Slip,it => new ItemHostedWindow(new Unity.IssuedPaperWindow(it,false)));
            w.SetWindowBuilder(Newspaper,it => new ItemHostedWindow(new Unity.IssuedPaperWindow(it,true)));
        });
        plan.OnRegister(BuiltInFlows.StoryEvents,w => w.Register(StoryEventDefinition.Listen(
            ResourceId.Parse("ps::story/shop/news_delivery"),ShopSession.StoreScene,scope =>
            {
                var shop = scope.Scene<ShopSession>();
                scope.On(shop.ShutterOpened,morning =>
                {
                    if ((!shop.SkipIntro && morning.Day < 8) || shop.GetMarketEvents() == null || !shop.Player.Properties.Get(ShopPlayerProperties.NewspaperDelivery)) return;
                    var articles = shop.GetMarketEvents().Entries.Where(e => e.Start <= morning.Day && e.End >= morning.Day && e.Definition.PublishInNewspaper)
                        .Select(e => ((e.Definition.NewsTitle ?? e.Definition.Title).Value,
                            e.Description(newspaper:true) ?? "")).ToArray();
                    shop.Get<ShopDocuments>().IssueDocument(Newspaper,null,null,
                        it => it.Get<NewspaperEdition>().SetArticles(articles),shop.Get<ShopDocuments>().NewspaperToTrash ? ShopArea.Trash : ShopArea.FrontCounter);
                });
            },initiallyActive:true)));
    }
}
