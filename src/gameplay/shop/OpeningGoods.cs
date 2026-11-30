using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Players;
using static ProbablyOverhaul.Gameplay.StockItem;

namespace ProbablyOverhaul.Gameplay;

/// <summary>Evidence provided to a visual inspection tool by the physical item.</summary>
public interface IVisualEvidence : IItemComponent { ItemInfoEntry Inspect(); }
public interface IInspectionView : IItemComponent { ItemWindowContent BuildInspection(); }
public interface ICigaretteMarkings : IVisualEvidence
{
    bool? AdvertisedGenuine { get; }
    void SetMarks(int seal, int logo, int lettering, int box, bool? advertisedGenuine = null, bool damagedBox = false);
}
public interface IPlayerItemUse : IItemComponent
{
    DialogueText ActionName { get; }
    bool CanUse(Player player);
    bool TryUse(Player player);
}

public interface IAuthenticityLabel : IItemComponent
{
    bool? AdvertisedGenuine { get; }
    void Relabel(bool? genuine);
}

internal sealed class CigaretteMarkings : ItemAppraisal, ICigaretteMarkings, IAuthenticityLabel, IEditableItemLabel, IItemUnitValue, IInspectionView, IInspectionLayers, IItemStateComponent, IItemInfoProvider
{
    private readonly ItemCategoryDefinition luxury;
    private int seal, logo, lettering, box;
    private bool damagedBox;
    public bool Genuine => !damagedBox && (seal | logo | lettering | box) == 0;
    public long UnitValue => AdvertisedGenuine switch { true => 100, false => 50, _ => Owner.Definition.DefaultUnitValue };
    private readonly I18n.TextRef genuineText, counterfeitText;
    internal CigaretteMarkings(ItemCategoryDefinition luxury, I18n.TextRef genuineText, I18n.TextRef counterfeitText)
    { this.luxury = luxury; this.genuineText = genuineText; this.counterfeitText = counterfeitText; }
    public void Relabel(bool? genuine)
    {
        AdvertisedGenuine = genuine;
        Owner.Categories.Set(luxury, genuine == true);
        MarkDataChanged();
    }
    private static readonly System.Collections.Generic.IReadOnlyList<ItemAppraisalOption> problems = ItemAppraisalOption.Issues("lettering", "color", "seal", "logo", "box");
    public override string ActualState => Genuine ? "genuine" : "counterfeit";
    public override string ClaimedState => SelectedId;
    public override System.Collections.Generic.IReadOnlyList<ItemAppraisalOption> InspectionItems => problems;
    public override bool HasProblem(ItemAppraisalOption option) => option?.Id switch
    {
        "lettering" => lettering != 0, "color" => box > 0, "box" => damagedBox, "seal" => seal != 0, "logo" => logo != 0, _ => false
    };
    protected override void Reveal() => Relabel(Genuine);
    private static readonly Resources.ResourceId georgioVisit = new("ps", "customer", "georgio2");
    protected override Conversation CreateResponse(ShopSession shop, bool dispute, bool correct, Action resolve)
    {
        if (!dispute || !correct || !shop.CurrentVisit.Customer.Equals(georgioVisit))
            return base.CreateResponse(shop, dispute, correct, resolve);
        var speaker = shop.CurrentCustomer.LocalizedName ?? (DialogueText)shop.CurrentCustomer.Name;
        return new Conversation("first", key => key switch
        {
            "first" when damagedBox => new DialogueLine("PLAYER", new DialogueText("Mechanic", "ins_cig_georgio_everything_wrong"), "answer"),
            "first" => new DialogueLine(speaker, new DialogueText("Mechanic", "ins_cig_georgio_didnt_know"), "price"),
            "answer" => new DialogueLine(speaker, new DialogueText("Mechanic", "ins_cig_georgio_ok"), "price"),
            _ => new DialogueLine(speaker, new DialogueText("Mechanic", "ins_cig_georgio_lower_price"), leave: resolve)
        });
    }
    public Resources.ResourceId LabelId => new("ps","label","cigarette_authenticity");
    public Dialogue.DialogueText Title { get; } = new("Mechanic","item_feature_category_cigarette");
    public System.Collections.Generic.IReadOnlyList<ItemLabelChoice> Choices => options;
    private static readonly System.Collections.Generic.IReadOnlyList<ItemLabelChoice> options =
        Array.AsReadOnly(new ItemLabelChoice[] {
            new("counterfeit", new Dialogue.DialogueText("Mechanic","mech_condition_counterfeit"), -50),
            new("genuine", new Dialogue.DialogueText("Mechanic","mech_condition_genuine"), 0) });
    public string SelectedId => AdvertisedGenuine.HasValue ? AdvertisedGenuine.Value ? "genuine" : "counterfeit" : null;
    public bool TrySelect(string choice)
    {
        if (choice != "genuine" && choice != "counterfeit") return false;
        Relabel(choice == "genuine"); return true;
    }
    public bool? AdvertisedGenuine { get; private set; }
    public void SetMarks(int seal, int logo, int lettering, int box, bool? advertisedGenuine = null, bool damagedBox = false)
    {
        this.seal = seal; this.logo = logo; this.lettering = lettering; this.box = box; this.damagedBox = damagedBox;
        Relabel(advertisedGenuine);
    }
    public void Compose(IInspectionLayerWriter layers)
    {
        void Mark(int order, string part, int variant)
        {
            if (variant >= 0) layers.Add(order,new Resources.ResourceId("ps","inspection_layer","cigarette/"+part+"/"+variant));
        }
        Mark(0,"box",0);
        if (box > 0) Mark(10,"box",box);
        Mark(20,"lettering",lettering);
        Mark(30,"logo",logo);
        Mark(40,"seal",seal);
    }
    public ItemWindowContent BuildInspection() => new ItemHostedWindow(new Unity.InspectionWindow(Owner));
    public ItemInfoEntry Inspect()
    {
        string Mark(int variant) => variant == 0 ? "standard" : variant < 0 ? "missing" : $"variant {variant}";
        return new ItemInfoEntry($"Seal: {Mark(seal)} · Logo: {Mark(logo)} · Lettering: {Mark(lettering)} · Box: {Mark(box)}", Owner.DisplayName);
    }
    public string StateKey => "ps::component/cigarette_markings";
    public int SchemaVersion => 1;
    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
    {
        if (AdvertisedGenuine.HasValue) output.Add(new ItemInfoEntry(AdvertisedGenuine.Value ? genuineText.Value : counterfeitText.Value));
    }
    public JObject SaveData() => new() { ["seal"] = seal, ["logo"] = logo, ["lettering"] = lettering, ["box"] = box, ["damagedBox"] = damagedBox, ["claim"] = AdvertisedGenuine, ["confronted"] = Confronted };
    public void ReadData(JObject data, int version)
    {
        if (version != 1) throw new ArgumentException("Unsupported cigarette markings.");
        Confronted = data.Value<bool>("confronted");
        SetMarks((int)data["seal"], (int)data["logo"], (int)data["lettering"], (int)data["box"], (bool?)data["claim"], data.Value<bool>("damagedBox"));
    }
}

internal sealed class Magnifier : ItemComponent, IItemInspectionTool, IItemTargetTool, IItemInfoProvider, ITargetToolWindow
{
    private ItemInfoEntry? reading;
    private WeakReference<IGameItem> inspected;
    public bool HasResult(IGameItem tool) => reading.HasValue || inspected != null && inspected.TryGetTarget(out var target) && target.Lifecycle == ItemLifecycle.Alive;
    public ItemWindowContent Build(IGameItem item)
    {
        if (inspected != null && inspected.TryGetTarget(out var target) && target.Lifecycle == ItemLifecycle.Alive)
        {
            if (target.TryGet<IInspectionView>(out var view)) return view.BuildInspection();
            if (target.TryGet<IItemAppraisal>(out _) || ItemInspection.HasLayers(target)) return new ItemHostedWindow(new Unity.InspectionWindow(target));
        }
        return reading.HasValue ? new ItemPanelWindow(Presentation.WindowUI.Text(reading.Value.Text)) : null;
    }
    private WeakReference<IGameItem> lastCandidate;
    private int candidateVersion;
    private bool canInspect;
    public bool CanInspect(IGameItem item)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive) return false;
        if (candidateVersion == item.Components.InformationVersion && lastCandidate != null &&
            lastCandidate.TryGetTarget(out var previous) && ReferenceEquals(previous, item))
            return canInspect;
        if (lastCandidate == null) lastCandidate = new WeakReference<IGameItem>(item);
        else lastCandidate.SetTarget(item);
        candidateVersion = item.Components.InformationVersion;
        return canInspect = item.TryGet<IInspectionView>(out _) || item.TryGet<IVisualEvidence>(out _) || item.TryGet<IItemAppraisal>(out _) || ItemInspection.HasLayers(item);
    }
    public bool CanUseOn(IGameItem item) => CanInspect(item);
    public bool TryInspect(IGameItem item)
    {
        if (!CanInspect(item)) return false;
        bool hasWindow = item.TryGet<IInspectionView>(out _) || item.TryGet<IItemAppraisal>(out _) || ItemInspection.HasLayers(item);
        if (!item.TryGet<IVisualEvidence>(out var evidence) && !hasWindow) return false;
        inspected = hasWindow ? new WeakReference<IGameItem>(item) : null;
        reading = inspected == null ? evidence.Inspect() : null;
        MarkDataChanged();
        return true;
    }
    public bool TryUseOn(IGameItem item) => TryInspect(item);
    public void WriteInfo(IGameItem item, ItemInfoView view, IItemInfoWriter output)
    { if (reading.HasValue) output.Add(reading.Value); }
}

internal sealed class NarcoticUse : ItemComponent, IPlayerItemUse
{
    private readonly Chemistry.Chemical active;
    private readonly int cover;
    private readonly bool relief;
    internal NarcoticUse(Chemistry.Chemical active = null,int cover = 1, bool relief = false) { this.active = active; this.cover = cover; this.relief = relief; }
    public DialogueText ActionName => PlayerConsumable.UseLabel;
    public bool CanUse(Player player) => player.HeldItems.Contains(Owner) &&
        player.Properties.TryGet(ShopPlayerProperties.NarcoticDependence,out bool dependent) && dependent;
    public bool TryUse(Player player)
    {
        if (!CanUse(player)) return false;
        double? purity = null;
        if (active != null)
        {
            if (!Owner.TryGet<Chemistry.IBlendableIngredient>(out var ingredient)) return false;
            var composition = ingredient.Composition;
            purity = 100.0 * composition.GetAmount(active) / Math.Max(1, composition.Volume);
        }
        if (!(purity < 30))
        {
            int bonus = purity switch { null => 0, >= 99 => 3, >= 90 => 2, >= 80 => 1, >= 60 => 0, >= 45 => -1, _ => -2 };
            var key = relief ? ShopPlayerProperties.DaysSinceNarcoticRelief : ShopPlayerProperties.DaysSinceNarcoticUse;
            ShopPlayerProperties.SetWithdrawal(player,key, Math.Min(player.Properties.Get(key), -(cover + bonus)));
        }
        Owner.Destroy();
        return true;
    }
}

internal sealed class WoundDressing : ItemComponent, IPlayerItemUse
{
    private readonly int healing;
    private readonly Func<IGameItem, bool> eligible;
    internal WoundDressing(int healing, Func<IGameItem, bool> eligible = null) { this.healing = healing; this.eligible = eligible; }
    public DialogueText ActionName => PlayerConsumable.UseLabel;
    public bool CanUse(Player player) => !player.WoundStable && player.WoundState > 0 && eligible?.Invoke(Owner) != false;
    public bool TryUse(Player player)
    {
        if (!CanUse(player)) return false;
        player.SetWoundState(Math.Max(0,player.WoundState - healing), stable: true);
        if (player.TryGet<PlayerOuting>(out var outing)) outing.VisitData.Remove("hurt");
        Owner.Destroy();
        return true;
    }
}

internal static class OpeningGoods
{
    private static void RegisterBags(ItemWriter writer)
    {
        var backpack = writer.Categories.Get(Category("backpack"));
        var container = writer.Categories.Get(Category("container"));
        var nestable = writer.Categories.Get(Category("nestable_device_tag"));
        bool Accepts(IGameItem item) => item.Categories.Contains(nestable) ||
            (!item.Categories.Contains(backpack) && !item.Categories.Contains(container) && !item.TryGet<Machines.IItemMachine>(out _));

        Bag("fanny_pack", "Fanny Pack", "fanny_pack", 50, 3, 2, 3, 3);
        Bag("satchel", "Satchel", "satchel", 150, 3, 3, 6, 3);
        Bag("kids_backpack", "Kid's Backpack", "junor_backpack1", 200, 3, 3, 5, 5);
        Bag("kids_backpack_large", "Large Kid's Backpack", "junor_backpack2", 250, 3, 4, 5, 6);
        Bag("backpack_small", "Small Backpack", "simple_backpack", 300, 3, 4, 6, 6);
        Bag("backpack_medium", "Medium Backpack", "simple_backpack_medium", 450, 4, 5, 6, 9);
        Bag("backpack_medium_military", "Medium Military Backpack", "simple_backpack_medium_military", 130, 4, 5, 6, 9);
        Bag("backpack_large", "Large Backpack", "simple_backpack_large", 650, 4, 6, 8, 9);
        Bag("backpack_large_military", "Large Military Backpack", "simple_backpack_large_military", 280, 5, 6, 7, 11);

        void Bag(string id, string name, string sprite, int value, int width, int height, int columns, int rows)
        {
            Define(writer, id, name, value, "Items/items_backpack2", sprite, width, height, b =>
            {
                var grid = new ItemGridContainer(b.Factory, columns, rows, Accepts);
                b.Add<IItemStorageAccess>(grid);
                b.Add<IItemGridStorage>(grid);
                b.Add<IRearrangeableGrid>(grid);
                b.Add<IItemPutReceiver>(grid);
                b.Add<IItemContents>(grid);
                b.Add<Trading.ITradeContents>(grid);
            }, "container", "backpack");
        }
    }

    internal static void Register(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.Categories, w =>
        {
            w.RegisterCategory("pinned").ShowInTooltip = false;
            w.RegisterCategory("backpack");
            w.RegisterCategory("supply_crate");
            w.RegisterCategory("wound_dressing").ShowInTooltip = false;
            w.RegisterCategory("storable_package_tag").ShowInTooltip = false;
            w.RegisterCategory("nestable_device_tag").ShowInTooltip = false;
        });
        plan.OnRegister(BuiltInFlows.Items, w =>
        {
            Define(w, "wire", "Wire", 16, "Items/items_construction", "wire", 2, 2, null, "material", "basic_material");
            var text = w.Texts.ForSource(w.Source);
            var english = new Dictionary<string,string>(); var chinese = new Dictionary<string,string>();
            void Menu(string field,string en,string zh)
            {
                var key=ItemActionText.Menu.LocalId+":"+field; english.Add(key,en); chinese.Add(key,zh);
            }
            Menu("sort_container","Sort contents…","整理容器…");
            Menu("sort_top","Rows from top","从上往下排列"); Menu("sort_bottom","Rows from bottom","从下往上排列");
            Menu("sort_left","Columns from left","从左往右排列"); Menu("sort_right","Columns from right","从右往左排列");
            Menu("follow_layout","Follow storage layout","拖入时跟随仓库布局"); Menu("follow_on","Follow storage layout  [On]","拖入时跟随仓库布局  [开]");
            Menu("follow_off","Follow storage layout  [Off]","拖入时跟随仓库布局  [关]");
            Menu("sort_undo","Undo sort","撤销整理"); Menu("batch_rename","Rename selection…","批量重命名…");
            Menu("batch_label","Label selection…","批量打标…"); Menu("batch_match","Match measured labels","批量匹配实测标签");
            string donate = Unity.ShopWindows.Trade.LocalId + ":donate";
            english.Add(donate, "Donate ({0})"); chinese.Add(donate, "捐赠（{0}）");
            string wholesaleMarkup = Unity.ShopWindows.Trade.LocalId + ":wholesale_markup";
            english.Add(wholesaleMarkup,"Wholesale surcharge: {0}%"); chinese.Add(wholesaleMarkup,"批发加价：{0}%");
            text.Register("en",english); text.Register("zh",chinese);
            RegisterBags(w);
            SupplyCrates.Register(w);
            Define(w, "bandage_item", "Bandage", 8, "Items/items_medical", "bandage_small", 1, 2,
                b => b.Add<IPlayerItemUse>(new WoundDressing(0)), "medical", "wound_dressing");
            Define(w, "hemostatic_bandage_item", "Hemostatic Bandage", 16, "Items/items_medical", "hemostatic_bandage_small", 1, 2,
                b => b.Add<IPlayerItemUse>(new WoundDressing(1)), "medical", "wound_dressing");
            Define(w, "pure_white_injector", "Pure White Injector", 30, "Items/items_medical", "injector_pure_white_s", 3, 1,
                null, "narcotic", "medical");
            Define(w, "topical_bandage_item", "Topical Bandage", 16, "Items/items_medical", "topical_bandage_small", 1, 2,
                b => b.Add<IPlayerItemUse>(new WoundDressing(1)), "medical", "wound_dressing");
            Define(w, "magnifier", "Magnifier", 50, "Items/items_tool", "magnifier", 3, 3, b =>
            {
                var glass = new Magnifier(); b.Add<IItemInspectionTool>(glass); b.Add<IItemTargetTool>(glass); b.Add<IItemWindow>(glass);
            }, "dossier_item");
            var luxury = w.Categories.Get(Category("luxury_item"));
            var texts = w.Texts.ForSource(w.Source);
            var mechanic = new Resources.ResourceId("ps","localization","Mechanic");
            var genuine = texts.Bind(mechanic,"mech_condition_genuine","Genuine");
            var counterfeit = texts.Bind(mechanic,"mech_condition_counterfeit","Counterfeit");
            var suffix = texts.Bind(mechanic,"mech_suffix_counterfeit","(Counterfeit)");
            var packet = Define(w, "packet_red_cigarette", "Red Cigarettes", 80, "Items/items_amenities", "cig_red", 2, 2, b =>
            {
                b.Add<IPlayerItemUse>(new PlayerConsumable((p,_) => p.Properties.Get(ShopPlayerProperties.NicotineDependence),PlayerConsumable.Nicotine));
                var marks = new CigaretteMarkings(luxury,genuine,counterfeit);
                b.Add<IItemAppraisal>(marks); b.Add<IEditableItemLabel>(marks); b.Add<IAuthenticityLabel>(marks); b.Add<IItemUnitValue>(marks);
                b.Add<IVisualEvidence>(marks); b.Add<ICigaretteMarkings>(marks); b.Add<IInspectionView>(marks);
            }, "substance", "cigarette_tag");
            var baseName = texts.Bind(packet.Id,"name",packet.DefaultName);
            packet.NameSource = item => item.TryGet<IAuthenticityLabel>(out var label) && label.AdvertisedGenuine == false
                ? baseName.Value + " " + suffix.Value : baseName.Value;
            Guide("cigarette_guide", "Cigarette Inspection Guide", "Items/items_misc", "guide1", 2,
                "Inspect the seal, logo and lettering with a magnifier. A genuine packet has the standard mark in each position.");
            Guide("cigarette_color", "Cigarette Colour Chart", "Items/itematlas", "cigarette_color_guide", 1,
                "Compare the packet colour with the standard box. A genuine packet uses the standard colour.");
            Guide("aug_id_guide", "Aug Identification Guide", "Items/items_misc", "aug_id_guide", 2, null);
            var wildCard = new ReadableDocument(StockItem.Document("joe_card"));
            var joe = Define(w, "joe_card", "Joe Wild’s Card", 0, Art("joe_card"), 1, 1,
                b => b.Add<ReadableDocument>(wildCard), "document", "dossier_item", "important_tag");
            w.SetWindowBuilder(joe.Id, ItemDocumentWindow.FromItem);
            var record = Define(w, "intel_sec", "Security Record", 0, Art("intel_sec"), 1, 1,
                null, "document", "dossier_item", "important_tag");
            var caseSummary = w.Texts.ForSource(record.Id.Source).Bind(record.Id, "case_summary", "Outstanding crime value: {0}\nEvidence: {1}");
            w.Texts.ForSource(record.Id.Source).Register("zh", new Dictionary<string, string> {
                [caseSummary.LocalKey] = "累计案值：{0}\n证据：{1}" });
            w.SetWindowBuilder(record.Id, it =>
            {
                var shop = (it.Components.Possession?.Owner as Players.Player)?.Inventory?.Session;
                if (shop == null) return null;
                return new ItemPanelWindow(Presentation.WindowUI.Text(caseSummary.Format(shop.Investigation.Outstanding, shop.Investigation.Evidence)));
            });
            var directive = Define(w, "exchange_directive", "Exchange Directive", 0, Art("exchange_directive"), 1, 1,
                null, "document", "dossier_item", "important_tag");
            w.SetWindowBuilder(directive.Id, it =>
            {
                var shop = (it.Components.Possession?.Owner as Players.Player)?.Inventory?.Session;
                return shop?.Get<UndergroundExchange>().BuildPanel();
            });
            var card = new ReadableDocument(StockItem.Document("card_rev"));
            var odin = Define(w, "card_rev", "Odin's Card", 0, "Items/items_misc", "card_rev", 1, 1,
                b => b.Add<ReadableDocument>(card), "document");
            w.SetWindowBuilder(odin.Id, ItemDocumentWindow.FromItem);
            var poster = Define(w, "wanted_paper", "Wanted Notice", 0, "Items/itematlas", "paper_wanted", 2, 3,
                b => b.Add<IWantedBulletin>(ShopPublicServices.PrintedBulletin), "document", "dossier_item");
            w.SetWindowBuilder(poster.Id, WantedBulletin.Open);
            void Guide(string id, string name, string atlas, string sprite, int side, string text)
            {
                var pages = new ReadableDocument(StockItem.Document(id));
                var guide = Define(w, id, name, 50, atlas, sprite, side, side, b => b.Add<ReadableDocument>(pages), "document", "dossier_item");
                guide.DefaultDescription = text;
                w.SetWindowBuilder(guide.Id, ItemDocumentWindow.FromItem);
            }
        });
    }
}
