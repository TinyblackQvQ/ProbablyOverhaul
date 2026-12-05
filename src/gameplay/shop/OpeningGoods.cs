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
public interface IAuthenticityLabel : IItemComponent
{
    bool? AdvertisedGenuine { get; }
    void Relabel(bool? genuine);
}

public interface ICigaretteMarkingsDetails : IItemComponent
{
    int SealVariant { get; }
    int LogoVariant { get; }
    int LetteringVariant { get; }
    int BoxVariant { get; }
    bool DamagedBox { get; }
}

internal sealed class CigaretteMarkings : ItemAppraisal, ICigaretteMarkings, ICigaretteMarkingsDetails, IAuthenticityLabel, IEditableItemLabel, IItemUnitValue, IInspectionView, IItemStateComponent, IItemInfoProvider
{
    private readonly ItemCategoryDefinition luxury;
    private int seal, logo, lettering, box;
    private bool damagedBox;
    public int SealVariant => seal;
    public int LogoVariant => logo;
    public int LetteringVariant => lettering;
    public int BoxVariant => box;
    public bool DamagedBox => damagedBox;
    public bool Genuine => !damagedBox && (seal | logo | lettering | box) == 0 && !TryFindFailingOption(out _);
    public long UnitValue => AdvertisedGenuine switch { true => 100, false => 50, _ => Owner.Definition.DefaultUnitValue };
    private readonly I18n.TextRef genuineText, counterfeitText;
    internal CigaretteMarkings(ItemCategoryDefinition luxury, I18n.TextRef genuineText, I18n.TextRef counterfeitText, AppraisalProfileSnapshot profile = null)
    {
        this.luxury = luxury; this.genuineText = genuineText; this.counterfeitText = counterfeitText;
        if (profile != null) UseProfile(profile);
    }
    public void Relabel(bool? genuine)
    {
        AdvertisedGenuine = genuine;
        Owner.Categories.Set(luxury, genuine == true);
        MarkDataChanged();
    }

    private static string MarkText(int variant) => variant == 0 ? "standard" : variant < 0 ? "missing" : $"variant {variant}";
    private static void AddLayer(IInspectionLayerWriter layers, int order, string part, int variant)
    {
        if (variant >= 0) layers.Add(order, new Resources.ResourceId("ps", "inspection_layer", "cigarette/" + part + "/" + variant));
    }

    private static readonly IReadOnlyList<ItemAppraisalOption> defaultProblems = CreateOptions();

    internal static AppraisalProfile RegisterProfile(AppraisalProfileWriter writer) =>
        writer.Define(Item("packet_red_cigarette"), profile =>
        {
            profile.AddBaseLayer(0, new Resources.ResourceId("ps", "inspection_layer", "cigarette/box/0"));
            foreach (var option in defaultProblems) profile.Add(option);
        });

    private static ICigaretteMarkingsDetails Self(IGameItem item) => item.TryGet<ICigaretteMarkingsDetails>(out var marks) ? marks : null;

    private static IReadOnlyList<ItemAppraisalOption> CreateOptions() => Array.AsReadOnly(new[]
    {
        ItemAppraisalOption.Issue("lettering",
            item => Self(item)?.LetteringVariant is not (null or 0),
            (item, layers) => { if (Self(item) is { } m) AddLayer(layers, 20, "lettering", m.LetteringVariant); },
            item => Self(item) is { } m ? MarkText(m.LetteringVariant) : null,
            order: 20),
        ItemAppraisalOption.Issue("color",
            item => Self(item)?.BoxVariant > 0,
            (item, layers) => { if (Self(item) is { BoxVariant: > 0 } m) AddLayer(layers, 10, "box", m.BoxVariant); },
            item => Self(item) is { } m ? MarkText(m.BoxVariant) : null,
            order: 10),
        ItemAppraisalOption.Issue("seal",
            item => Self(item)?.SealVariant is not (null or 0),
            (item, layers) => { if (Self(item) is { } m) AddLayer(layers, 40, "seal", m.SealVariant); },
            item => Self(item) is { } m ? MarkText(m.SealVariant) : null,
            order: 40),
        ItemAppraisalOption.Issue("logo",
            item => Self(item)?.LogoVariant is not (null or 0),
            (item, layers) => { if (Self(item) is { } m) AddLayer(layers, 30, "logo", m.LogoVariant); },
            item => Self(item) is { } m ? MarkText(m.LogoVariant) : null,
            order: 30),
        ItemAppraisalOption.Issue("box",
            item => Self(item)?.DamagedBox == true,
            null,
            item => Self(item)?.DamagedBox == true ? "damaged" : "standard")
    });

    protected override IReadOnlyList<ItemAppraisalOption> DefaultInspectionItems => defaultProblems;
    public override string ActualState => !damagedBox && !TryFindFailingOption(out var bad) ? "genuine" : "counterfeit";
    public override string ClaimedState => SelectedId;
    protected override void Reveal() => Relabel(Genuine);
    private static readonly Resources.ResourceId georgioVisit = new("ps", "customer", "georgio2");
    protected override Conversation CreateResponse(ShopSession shop, bool dispute, bool correct, Action resolve)
    {
        if (!dispute || !correct || !shop.CurrentVisit.Customer.Equals(georgioVisit))
            return base.CreateResponse(shop, dispute, correct, resolve);
        var speaker = shop.CurrentCustomerName;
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
    protected override void ComposeBaseLayers(IInspectionLayerWriter layers)
    {
        if (!HasProfile) AddLayer(layers, 0, "box", 0);
    }
    public ItemWindowContent BuildInspection() => new ItemHostedWindow(new Unity.InspectionWindow(Owner));
    public ItemInfoEntry Inspect() =>
        new($"Seal: {MarkText(seal)} · Logo: {MarkText(logo)} · Lettering: {MarkText(lettering)} · Box: {MarkText(box)}", Owner.DisplayName);
    public string StateKey => "ps::component/cigarette_markings";
    public int SchemaVersion => 1;
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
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
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    { if (reading.HasValue) output.Add(reading.Value); }
}

internal sealed class NarcoticUse : ItemComponent, IPlayerItemUse
{
    private readonly Chemistry.Chemical active;
    private readonly int cover;
    private readonly bool relief;
    internal NarcoticUse(Chemistry.Chemical active = null,int cover = 1, bool relief = false) { this.active = active; this.cover = cover; this.relief = relief; }
    public DialogueText ActionName => ItemActionText.Use;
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
            var clock = player.Properties.GetProperty(key);
            clock.SetBase(Math.Min(clock.BaseValue, -(cover + bonus)));
        }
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
        var nestable = writer.Categories.Get(Category("nestable_device"));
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
            DefineGrid(writer, id, name, value, new ShopSpriteReference("Items/items_backpack2", sprite), width, height, columns, rows, Accepts, (layout, b) =>
            {
                if (id == "backpack_small") ShabbyItemCondition.AttachTo(b);
                var grid = new ItemGridContainer(b.Factory, layout);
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
        plan.OnRegister(BuiltInFlows.AppraisalProfiles, w => CigaretteMarkings.RegisterProfile(w));
        plan.OnRegister(BuiltInFlows.Categories, w =>
        {
            w.RegisterCategory("pinned").ShowInTooltip = false;
            w.RegisterCategory("backpack");
            w.RegisterCategory("supply_crate");
            w.RegisterCategory("storable_package").ShowInTooltip = false;
            w.RegisterCategory("nestable_device").ShowInTooltip = false;
        });
        plan.OnRegister(BuiltInFlows.Items, (w, results) =>
        {
            var profiles = results.Get(BuiltInFlows.AppraisalProfiles);
            Define(w, "wire", "Wire", 16, "Items/items_construction", "wire", 2, 2, null, "material", "basic_material");
            RegisterBags(w);
            SupplyCrates.Register(w);
            Define(w, "pure_white_injector", "Pure White Injector", 30, "Items/items_medical", "injector_pure_white_s", 3, 1,
                null, "narcotic", "medical");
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
            profiles.TryGet(Item("packet_red_cigarette"), out var cigProfile);
            var packet = Define(w, "packet_red_cigarette", "Red Cigarettes", 80, "Items/items_amenities", "cig_red", 2, 2, b =>
            {
                b.Add<IPlayerItemUse>(new UseNicotine());
                var marks = new CigaretteMarkings(luxury,genuine,counterfeit,cigProfile);
                b.Add<IItemAppraisal>(marks); b.Add<IInspectionLayers>(marks); b.Add<IEditableItemLabel>(marks); b.Add<IAuthenticityLabel>(marks); b.Add<IItemUnitValue>(marks);
                b.Add<IVisualEvidence>(marks); b.Add<ICigaretteMarkings>(marks); b.Add<ICigaretteMarkingsDetails>(marks); b.Add<IInspectionView>(marks);
            }, "substance", "cigarette");
            var baseName = texts.Bind(packet.Id,"name",packet.DefaultName);
            packet.NameSource = item => item.TryGet<IAuthenticityLabel>(out var label) && label.AdvertisedGenuine == false
                ? baseName.Value + " " + suffix.Value : baseName.Value;
            Guide("cigarette_guide", "Cigarette Inspection Guide", "Items/items_misc", "guide1", 2,
                "Inspect the seal, logo and lettering with a magnifier. A genuine packet has the standard mark in each position.");
            Guide("cigarette_color", "Cigarette Colour Chart", "Items/itematlas", "cigarette_color_guide", 1,
                "Compare the packet colour with the standard box. A genuine packet uses the standard colour.");
            Guide("aug_id_guide", "Aug Identification Guide", "Items/items_misc", "aug_id_guide", 2, null);
            var wildCard = new ReadableDocument(StockItem.Document("joe_card"));
            var joe = Define(w, "joe_card", "Joe Wild’s Card", 0, Art("joe_card"), 2, 1,
                b => b.Add<ReadableDocument>(wildCard), "document", "dossier_item", "protected_property");
            w.SetWindowBuilder(joe.Id, ItemDocumentWindow.FromItem);
            var record = Define(w, "intel_sec", "Security Record", 0, Art("intel_sec"), 3, 2,
                null, "document", "dossier_item", "protected_property");
            w.SetWindowBuilder(record.Id, _ => new ItemHostedWindow(new Unity.SecurityRecordWindow(), readOnly: true) { OpenBesideItem = false });
            var directive = Define(w, "exchange_directive", "Exchange Directive", 0, Art("exchange_directive"), 2, 3,
                null, "document", "dossier_item", "protected_property");
            w.SetWindowBuilder(directive.Id, _ => new ItemHostedWindow(new Unity.ExchangeDirectiveWindow(), readOnly: true) { OpenBesideItem = false });
            var card = new ReadableDocument(StockItem.Document("card_rev"));
            var odin = Define(w, "card_rev", "Odin's Card", 0, "Items/items_misc", "card_rev", 2, 1,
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
