using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Vanilla magazine family identifiers used by attachments to match firearm mounts.</summary>
public static class EquipmentMagazineTypes
{
    public static readonly ResourceId Light22 = new(ResourceId.VanillaSource, "magazine_type", "22");
    public static readonly ResourceId Heavy10mm = new(ResourceId.VanillaSource, "magazine_type", "10mm");
    public static readonly ResourceId CompactAuto = new(ResourceId.VanillaSource, "magazine_type", "compact_auto");
}

/// <summary>Vanilla exclusive attachment groups.</summary>
public static class EquipmentExclusiveGroups
{
    public static readonly ResourceId InternalSprings = new(ResourceId.VanillaSource, "equipment_group", "internal_springs");
}

/// <summary>Reusable delegate-backed <see cref="IEquipmentFootprint"/> implementation.</summary>
public sealed class DelegateEquipmentFootprint : IEquipmentFootprint, ISharableComponent
{
    private readonly Func<IGameItem, IGameItem, ShapeGrid, ShapeGrid> modify;
    private readonly (int X, int Y) offset;

    public DelegateEquipmentFootprint(Func<IGameItem, IGameItem, ShapeGrid, ShapeGrid> modify, (int X, int Y) inputOffset = default)
    {
        this.modify = modify ?? throw new ArgumentNullException(nameof(modify));
        offset = inputOffset;
    }

    public ShapeGrid Apply(IGameItem equipment, IGameItem part, ShapeGrid body, out (int X, int Y) inputOffset)
    {
        inputOffset = offset;
        return modify(equipment, part, body);
    }
}

/// <summary>Standard equipment footprint extensions reusable by third-party attachments.</summary>
public static class EquipmentFootprints
{
    public static readonly IEquipmentFootprint Barrel = new DelegateEquipmentFootprint((host, part, body) =>
    {
        var anchor = host.Get<IEquipmentMounts>().BarrelAnchor.Value;
        return body.WithRectangle(anchor.X, anchor.Y, part.Shape.Grid.Width, part.Shape.Grid.Height);
    });

    public static readonly IEquipmentFootprint Magazine = new DelegateEquipmentFootprint((_, part, body) =>
        body.WithRectangle(0, 0, part.Shape.Grid.Width, part.Shape.Grid.Height + 1));

    public static readonly IEquipmentFootprint CompactMagazine = new DelegateEquipmentFootprint((_, part, body) =>
        body.WithRectangle(2, 1, part.Shape.Grid.Width, part.Shape.Grid.Height + 1));

    public static readonly IEquipmentFootprint Underbarrel = new DelegateEquipmentFootprint((_, part, body) =>
        body.WithRectangle(3, 2, part.Shape.Grid.Width, part.Shape.Grid.Height));

    public static readonly IEquipmentFootprint Foregrip = new DelegateEquipmentFootprint((host, part, body) =>
        body.WithRectangle(host.Get<IEquipmentMounts>().ForegripX, 1, part.Shape.Grid.Width + 1, part.Shape.Grid.Height));

    public static IEquipmentFootprint Create(Func<IGameItem, IGameItem, ShapeGrid, ShapeGrid> modify, (int X, int Y) inputOffset = default) =>
        new DelegateEquipmentFootprint(modify, inputOffset);

    public static IEquipmentFootprint RearStock(int offset)
    {
        if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
        return new DelegateEquipmentFootprint((_, part, body) =>
        {
            int width = Math.Max(body.Width + offset, part.Shape.Grid.Width);
            int height = Math.Max(body.Height, part.Shape.Grid.Height + 1);
            var cells = new byte[checked(width * height)];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    if ((x < part.Shape.Grid.Width && y <= part.Shape.Grid.Height) || body.Contains(x - offset, y))
                        cells[y * width + x] = 1;
            return new ShapeGrid(width, height, cells);
        }, (offset, 0));
    }
}

/// <summary>Standard sharable firearm attachment component holding its own fit predicate, modifiers, and tooltip readout.</summary>
public sealed class EquipmentAttachment : IEquipmentSocketAttachment, ISharableComponent, IItemInfoProvider
{
    private const int StatCount = (int)EquipmentRating.Accuracy + 1;
    private readonly int[] percentages, additions;
    private readonly EquipmentStatTexts statTexts;
    private readonly Func<IGameItem, bool> fits;

    public ResourceId SocketType { get; }
    public EquipmentSocketKind Socket { get; }
    public ResourceId? ExclusiveGroup { get; }

    public EquipmentAttachment(
        ResourceId socketType,
        int[] percent = null,
        int[] flat = null,
        ResourceId? exclusiveGroup = null,
        Func<IGameItem, bool> fits = null,
        EquipmentStatTexts statTexts = null)
    {
        if (socketType.Kind != "equipment_socket") throw new ArgumentException("Expected an equipment socket type.", nameof(socketType));
        SocketType = socketType;
        Socket = EquipmentSocketTypes.ToKind(socketType) ?? EquipmentSocketKind.Special;
        percentages = CopyStats(percent, nameof(percent));
        additions = CopyStats(flat, nameof(flat));
        ExclusiveGroup = exclusiveGroup;
        this.fits = fits;
        this.statTexts = statTexts ?? EquipmentStatTexts.CreateFallback();
    }

    public EquipmentAttachment(
        EquipmentSocketKind socket,
        int[] percent = null,
        int[] flat = null,
        ResourceId? exclusiveGroup = null,
        Func<IGameItem, bool> fits = null,
        EquipmentStatTexts statTexts = null)
        : this(EquipmentSocketTypes.FromKind(socket), percent, flat, exclusiveGroup, fits, statTexts)
    { }

    public static EquipmentAttachment ForMounts(
        EquipmentSocketKind socket,
        int[] percent,
        int[] flat,
        ResourceId? magazineType = null,
        ResourceId? exclusiveGroup = null,
        Func<IEquipmentMounts, bool> accepts = null,
        EquipmentStatTexts statTexts = null) =>
        new(socket, percent, flat, exclusiveGroup, item =>
        {
            if (item == null || (accepts != null && (!item.TryGet<IEquipmentMounts>(out var mount) || !accepts(mount)))) return false;
            if (socket != EquipmentSocketKind.Barrel && !magazineType.HasValue) return true;
            if (!item.TryGet<IEquipmentMounts>(out var mounts)) return false;
            return socket == EquipmentSocketKind.Barrel ? mounts.BarrelAnchor.HasValue : magazineType.Equals(mounts.MagazineType);
        }, statTexts);

    private static int[] CopyStats(int[] source, string paramName)
    {
        if (source == null) return new int[StatCount];
        if (source.Length != StatCount) throw new ArgumentException("Expected six equipment stat entries.", paramName);
        return (int[])source.Clone();
    }

    public bool Fits(IGameItem item) => item != null && (fits == null || fits(item));
    public int Percent(EquipmentRating stat) => percentages[(int)stat];
    public int Flat(EquipmentRating stat) => additions[(int)stat];

    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        for (int i = 0; i < StatCount; i++)
        {
            var stat = (EquipmentRating)i;
            int flat = additions[i], pct = percentages[i];
            string label = statTexts.StatName(stat);
            if (flat != 0)
                output.Add(new ItemInfoEntry($"<color={(flat > 0 ? "#7DD87D" : "#E8A855")}> {(flat > 0 ? "+" : "")}{flat} {label}</color>"));
            if (pct != 0)
                output.Add(new ItemInfoEntry($"<color={(pct > 0 ? "#7DD87D" : "#E8A855")}> {(pct > 0 ? "+" : "")}{pct}% {label}</color>"));
        }
    }
}

/// <summary>Helper for assembling modular rated equipment with open sockets, grade pricing, repair, and composite art.</summary>
public static class EquipmentAssembly
{
    public static RatedEquipment AttachFirearm(
        ItemBuilder builder,
        ShapeGrid body,
        int[] ratings,
        int repairability,
        EquipmentGrade grade = EquipmentGrade.Good,
        IEquipmentMounts mounts = null,
        IReadOnlyList<EquipmentSlotSpec> socketLayout = null,
        EquipmentStatTexts statTexts = null,
        Unity.Visuals.IRenderAssets artwork = null,
        GunModPlacementRegistry placements = null)
    {
        if (builder == null) throw new ArgumentNullException(nameof(builder));
        if (mounts != null) builder.Add<IEquipmentMounts>(mounts);
        var sockets = new EquipmentSockets(builder.Factory, body, socketLayout, placements);
        builder.Add<EquipmentSockets>(sockets);
        builder.Add<IDynamicItemShape>(sockets);
        builder.Add<IItemSockets>(sockets);
        builder.Add<IEquipmentGrowthProbe>(sockets);
        builder.Add<IItemContents>(sockets);
        builder.Add<Trading.ITradeContents>(sockets);
        var equipment = new RatedEquipment(grade);
        builder.Add<IEquipmentGrade>(equipment);
        builder.Add<IEquipmentRatings>(new EquipmentRatings(equipment, ratings, sockets, statTexts));
        builder.Add<IItemDropTarget>(new EquipmentRepair(equipment, repairability));
        var disassembly = new FirearmDisassembly(builder.Factory);
        builder.Add<IDisassemblableFirearm>(disassembly);
        builder.Add<Shop.ISalvageTarget>(disassembly);
        builder.Add<IPrintMaterialRecord>(new PrintMaterialRecord());
        if (artwork != null)
        {
            builder.Add<Unity.Visuals.IRenderAssets>(artwork);
            var visual = new EquipmentVisualState(placements);
            builder.Add<EquipmentVisualState>(visual);
            builder.Add<Unity.Visuals.IReplacesBaseSprite>(visual);
        }
        return equipment;
    }
}

internal static partial class PrintingContent
{
    private static readonly ResourceId LightMagazine = EquipmentMagazineTypes.Light22, HeavyMagazine = EquipmentMagazineTypes.Heavy10mm;
    private static readonly ResourceId CompactMagazine = EquipmentMagazineTypes.CompactAuto;
    private static readonly ResourceId SpringGroup = EquipmentExclusiveGroups.InternalSprings;
    private static readonly EquipmentMounts LightPistol = new((4, 0), LightMagazine), HeavyPistol = new((4, 0), HeavyMagazine);

    private static RatedEquipment BuildEquipment(ItemBuilder b, ShapeGrid body, int[] ratings, int repairability, EquipmentGrade grade,
        IEquipmentMounts mounts, IReadOnlyList<EquipmentSlotSpec> layout = null, EquipmentStatTexts statTexts = null,
        Unity.Visuals.IRenderAssets artwork = null, GunModPlacementRegistry placements = null) =>
        EquipmentAssembly.AttachFirearm(b, body, ratings, repairability, grade, mounts, layout, statTexts, artwork, placements);

    private static void RegisterAttachments(ItemWriter w, EquipmentSocketCatalog layouts, EquipmentArtworkCatalog artCatalog,
        GunModPlacementRegistry placements, Unity.Visuals.ISpriteLayerSource sprites = null)
    {
        sprites ??= w.Assets.HasHost ? w.Assets : null;
        var statTexts = EquipmentStatTexts.Bind(w.Texts.ForSource(w.Source));
        Unity.Visuals.IRenderAssets GunArt(string id) => sprites == null ? null : EquipmentArtwork.BindGun(sprites, StockItem.Art(id).Id, layouts?.GetOrDefault(Id(id)), artCatalog, placements);
        var printedArt = GunArt("printed_gun");
        var serviceArt = GunArt("glock_receiver");
        var printed = ShapedStock(w, "printed_gun", "Printed Gun", 40, "1111/1111/1100", StockItem.Art("printed_gun"),
            (b, body) => b.Add<IPrintedProduct>(BuildEquipment(b, body, new[] { 15, 5, 15, 55, 40, 15 }, 100, EquipmentGrade.New,
                LightPistol, layouts?.GetOrDefault(Id("printed_gun")), statTexts, printedArt, placements)), "weapon", "firearm", "makeshift");
        Contraband.Mark(printed, w.Categories.Get(new ResourceId(w.Source, "category", "contraband")), 1);
        var servicePistol = ShapedStock(w, "glock_receiver", "Service Pistol", 200, "1111/1111/1100", StockItem.Art("glock_receiver"),
            (b, body) => BuildEquipment(b, body, new[] { 30, 40, 42, 35, 50, 45 }, 65, EquipmentGrade.Good,
                HeavyPistol, layouts?.GetOrDefault(Id("glock_receiver")), statTexts, serviceArt, placements), "weapon", "firearm", "midline");
        Contraband.Mark(servicePistol, w.Categories.Get(StockItem.Category("contraband")), 2);
        void LongEquipment(string id, string shape, int value, int[] ratings, int repair, EquipmentMounts mounts)
        {
            var art = GunArt(id);
            var product = ShapedStock(w, id, id, value, shape, StockItem.Art(id),
                (b, body) => BuildEquipment(b, body, ratings, repair, EquipmentGrade.Good, mounts, layouts?.GetOrDefault(Id(id)), statTexts, art, placements), "weapon", "firearm", "midline");
            Contraband.Mark(product, w.Categories.Get(StockItem.Category("contraband")), 3);
        }
        LongEquipment("smg", "1111111/1111111/1110000", 280, new[] { 65, 55, 65, 25, 60, 50 }, 40,
            new EquipmentMounts((7, 0), CompactMagazine, stockMount: true, foregripX: 4));
        LongEquipment("shotgun", "1111111111/1100000000", 310, new[] { 85, 75, 75, 30, 45, 50 }, 35,
            new EquipmentMounts((7, 0), stockMount: true, foregripX: 3));
        var doubleBarrelArt = GunArt("double_barrel_shotgun");
        var doubleBarrel = ShapedStock(w, "double_barrel_shotgun", "Double Barrel Shotgun", 100, "1111111/1111111", StockItem.Art("double_barrel_shotgun"),
            (b, body) => b.Add<IPrintedProduct>(BuildEquipment(b, body, new[] { 28, 35, 60, 0, 0, 20 }, 85, EquipmentGrade.Good,
                new EquipmentMounts(), layouts?.GetOrDefault(Id("double_barrel_shotgun")), statTexts, doubleBarrelArt, placements)), "weapon", "firearm", "lowtech");
        Contraband.Mark(doubleBarrel, w.Categories.Get(StockItem.Category("contraband")), 2);
        var revolver = Stock(w, "revolver", "Revolver", 240, "1111/1111/1100", StockItem.Art("revolver"), b =>
        {
            var equipment = new RatedEquipment(EquipmentGrade.Good);
            b.Add<IEquipmentGrade>(equipment);
            b.Add<IEquipmentRatings>(new EquipmentRatings(equipment, new[] { 36, 50, 50, 38, 55, 52 }, null, statTexts));
            b.Add<IItemDropTarget>(new EquipmentRepair(equipment, 60));
            var disassembly = new FirearmDisassembly(b.Factory);
            b.Add<IDisassemblableFirearm>(disassembly);
            b.Add<Shop.ISalvageTarget>(disassembly);
            b.Add<IPrintMaterialRecord>(new PrintMaterialRecord());
        }, "weapon", "firearm", "midline");
        Contraband.Mark(revolver, w.Categories.Get(StockItem.Category("contraband")), 2);
        var barrel = EquipmentFootprints.Barrel;
        var magazine = EquipmentFootprints.Magazine;
        var compactMagazine = EquipmentFootprints.CompactMagazine;
        var underbarrel = EquipmentFootprints.Underbarrel;
        var foregrip = EquipmentFootprints.Foregrip;
        IEquipmentFootprint RearStock(int offset) => EquipmentFootprints.RearStock(offset);
        void Part(string id, string name, int price, string shape, EquipmentSocketKind kind,
            int[] percent, int[] flat, ResourceId? magazineType = null, ResourceId? group = null, bool makeshift = false, IEquipmentFootprint footprint = null, SuppressionLevel suppression = SuppressionLevel.None, Func<IEquipmentMounts, bool> accepts = null)
        {
            var mod = EquipmentAttachment.ForMounts(kind, percent, flat, magazineType, group, accepts, statTexts);
            var suppressor = suppression == SuppressionLevel.None ? null : new EquipmentSuppressor(suppression);
            var art = EquipmentArtwork.BindPart(StockItem.Item(id), sprites, artCatalog);
            Stock(w, id, name, price, shape, StockItem.Art(id), b =>
            {
                b.Add<IEquipmentAttachment>(mod);
                if (art != null)
                {
                    b.Add<IEquipmentAttachmentArtwork>(art);
                    if (art is IEquipmentAttachmentOverlay overlay) b.Add<IEquipmentAttachmentOverlay>(overlay);
                }
                if (suppressor != null) b.Add<EquipmentSuppressor>(suppressor);
                if (footprint != null) b.Add<IEquipmentFootprint>(footprint);
            },
                makeshift ? new[] { "gun_mod", "makeshift" } : new[] { "gun_mod" });
        }
        Part("silencer2", "Silencer2", 90, "111", EquipmentSocketKind.Barrel,
            new[] { 0, 40, 0, 25, -10, 0 }, new[] { 0, 12, 0, 8, -3, 0 }, footprint: barrel, suppression: SuppressionLevel.Regular);
        Part("barrel", "Barrel", 80, "11", EquipmentSocketKind.Barrel,
            new[] { 15, 0, -5, 0, -20, 25 }, new[] { 5, 0, -2, 0, -6, 8 }, footprint: barrel, accepts: m => CompactMagazine.Equals(m.MagazineType));
        Part("compensator", "Compensator", 50, "1", EquipmentSocketKind.Barrel,
            new[] { 0, 10, 0, 30, -5, 0 }, new[] { 0, 3, 0, 9, -2, 0 }, footprint: barrel);
        Part("mag_10mm_smg", "Mag 10Mm Smg", 55, "1/1", EquipmentSocketKind.Magazine,
            new[] { 12, 0, 0, 0, 0, 0 }, new[] { 4, 0, 0, 0, 0, 0 }, magazineType: CompactMagazine, footprint: compactMagazine);
        Part("mag_10mm_smg_high", "Mag 10Mm Smg High", 70, "11/11", EquipmentSocketKind.Magazine,
            new[] { 25, 10, 0, 0, -10, 0 }, new[] { 8, 3, 0, 0, -3, 0 }, magazineType: CompactMagazine, footprint: compactMagazine);
        Part("mag_10mm_smg_box", "Mag 10Mm Smg Box", 85, "11/11", EquipmentSocketKind.Magazine,
            new[] { 75, 20, -15, 0, -20, 0 }, new[] { 20, 6, -5, 0, -6, 0 }, magazineType: CompactMagazine, footprint: compactMagazine);
        Part("laser2", "Laser2", 100, "1", EquipmentSocketKind.Underbarrel,
            new[] { 0, 25, 0, 0, 25, 10 }, new[] { 0, 8, 0, 0, 8, 3 });
        Part("bipod", "Bipod", 40, "111", EquipmentSocketKind.Underbarrel,
            new[] { 0, 0, 0, 40, -20, 0 }, new[] { 0, 0, 0, 12, -6, 0 }, accepts: m => CompactMagazine.Equals(m.MagazineType), footprint: underbarrel);
        Part("gl", "Gl", 150, "1111", EquipmentSocketKind.Underbarrel,
            new[] { 75, 30, 0, 25, -75, 0 }, new[] { 20, 9, 0, 8, -20, 0 }, accepts: m => CompactMagazine.Equals(m.MagazineType), footprint: underbarrel);
        Part("grip", "Grip", 40, "1/1", EquipmentSocketKind.Underbarrel,
            new[] { 0, 15, 0, 15, 15, 0 }, new[] { 0, 5, 0, 5, 5, 0 }, footprint: foregrip, accepts: m => m.StockMount);
        Part("stock", "Stock", 40, "111/111", EquipmentSocketKind.Stock,
            new[] { 0, 20, 0, 50, -30, 0 }, new[] { 0, 6, 0, 15, -9, 0 }, footprint: RearStock(2), accepts: m => m.StockMount);
        Part("short_stock", "Short Stock", 35, "1/1", EquipmentSocketKind.Stock,
            new[] { 0, 20, 0, 20, 10, 0 }, new[] { 0, 6, 0, 6, 3, 0 }, footprint: RearStock(1), accepts: m => m.StockMount);
        Part("internal_springs", "Internal Springs", 40, "11", EquipmentSocketKind.Special,
            new[] { 0, 0, 25, 0, 0, 0 }, new[] { 0, 0, 10, 0, 0, 0 }, group: SpringGroup);
        Part("trigger_group", "Trigger Group", 50, "11", EquipmentSocketKind.Special,
            new[] { 0, 0, 0, 0, 25, 0 }, new[] { 0, 0, 0, 0, 8, 0 });
        Part("match_barrel", "Match Barrel", 75, "11", EquipmentSocketKind.Special,
            new[] { 0, 0, 0, 0, 0, 35 }, new[] { 0, 0, 0, 0, 0, 10 });
        Part("pistol_switch", "Pistol Switch", 40, "11", EquipmentSocketKind.Special,
            new[] { 90, 0, -25, -90, 0, 0 }, new[] { 25, 0, -8, -25, 0, 0 }, accepts: m => LightMagazine.Equals(m.MagazineType) || HeavyMagazine.Equals(m.MagazineType));
        Part("ammo_display", "Ammo Display", 70, "11", EquipmentSocketKind.Special,
            new[] { 0, 30, 15, 0, 15, 0 }, new[] { 0, 9, 5, 0, 5, 0 });
        Part("grip_gel", "Grip Gel", 70, "11", EquipmentSocketKind.Special,
            new[] { 0, 0, 0, 0, 30, 0 }, new[] { 0, 0, 0, 0, 9, 0 });
        Part("rds", "Red Dot Sight", 60, "1", EquipmentSocketKind.Rail,
            new[] { 0, 20, 0, 0, 0, 25 }, new[] { 0, 5, 0, 0, 0, 10 });
        Part("rds_makeshift", "Makeshift Red Dot Sight", 25, "1", EquipmentSocketKind.Rail,
            new[] { 0, -5, -15, 0, 0, 15 }, new[] { 0, -2, -5, 0, 0, 5 }, makeshift: true);
        Part("scope_variable", "1-8x Variable Scope", 100, "111", EquipmentSocketKind.Rail,
            new[] { 0, 30, 0, 0, -20, 40 }, new[] { 0, 10, 0, 0, -10, 20 });
        Part("scope_compact", "Compact Scope", 80, "11", EquipmentSocketKind.Rail,
            new[] { 0, 25, 0, 0, -10, 30 }, new[] { 0, 8, 0, 0, -5, 15 });
        Part("sight_ar_reflex", "HIVEMIND AR Reflex Sight", 120, "11", EquipmentSocketKind.Rail,
            new[] { 0, 30, 0, 0, 0, 30 }, new[] { 0, 15, 0, 0, 0, 15 });
        Part("grip_express", "Express Foregrip", 40, "11/11", EquipmentSocketKind.Underbarrel,
            new[] { 0, 15, 0, 10, 20, 0 }, new[] { 0, 5, 0, 3, 7, 0 }, accepts: m => m.StockMount);
        var doubleBarrelId = Id("double_barrel_shotgun");
        void DoubleBarrelStockPart(string id, string name, string shape, int[] flat)
        {
            var mod = new EquipmentAttachment(EquipmentSocketKind.Stock, null, flat, null,
                item => item.Definition.Id.Equals(doubleBarrelId), statTexts);
            Stock(w, id, name, 25, shape, StockItem.Art(id), b => b.Add<IEquipmentAttachment>(mod), "gun_mod");
        }
        DoubleBarrelStockPart("double_barrel_stock", "Double Barrel Stock", "1111/1111", new[] { 0, 0, 0, 35, 40, 0 });
        DoubleBarrelStockPart("double_barrel_pistol_grip", "Double Barrel Pistol Grip", "11/11/11", new[] { 0, 0, 0, 25, 50, 0 });
        Part("silencer", "Silencer", 55, "11", EquipmentSocketKind.Barrel,
            new[] { 0, 25, 0, 15, -5, 0 }, new[] { 0, 8, 0, 5, -2, 0 }, footprint: barrel, suppression: SuppressionLevel.Regular);
        Part("silencer_makeshift", "Makeshift Silencer", 15, "111", EquipmentSocketKind.Barrel,
            new[] { 0, -50, -35, 10, -30, 0 }, new[] { 0, -15, -10, 3, -9, 0 },
            makeshift: true, footprint: barrel, suppression: SuppressionLevel.Makeshift);
        Part("mag_10mm", "Mag 10Mm", 30, "1/1", EquipmentSocketKind.Magazine,
            new[] { 10, 0, 0, 0, 0, 0 }, new[] { 3, 0, 0, 0, 0, 0 }, HeavyMagazine);
        Part("mag_10mm_high", "Mag 10Mm High", 40, "1/1", EquipmentSocketKind.Magazine,
            new[] { 20, 10, 0, 0, -10, 0 }, new[] { 6, 3, 0, 0, -3, 0 }, HeavyMagazine);
        Part("mag_10mm_ext", "Mag 10Mm Ext", 50, "1/1/1", EquipmentSocketKind.Magazine,
            new[] { 40, 20, 0, 0, -15, 0 }, new[] { 12, 6, 0, 0, -5, 0 }, HeavyMagazine, footprint: magazine);
        Part("mag_22", "Mag 22", 15, "1/1", EquipmentSocketKind.Magazine,
            new[] { 15, 0, 0, 0, 0, 0 }, new[] { 5, 0, 0, 0, 0, 0 }, LightMagazine);
        Part("mag_22_high", "Mag 22 High", 25, "1/1", EquipmentSocketKind.Magazine,
            new[] { 30, 10, 0, 0, -10, 0 }, new[] { 9, 3, 0, 0, -3, 0 }, LightMagazine);
        Part("mag_22_ext", "Mag 22 Ext", 35, "1/1/1", EquipmentSocketKind.Magazine,
            new[] { 60, 20, 0, 0, -20, 0 }, new[] { 18, 6, 0, 0, -6, 0 }, LightMagazine, footprint: magazine);
        Part("laser", "Laser Sight", 50, "1", EquipmentSocketKind.Underbarrel,
            new[] { 0, 20, 0, 0, 20, 0 }, new[] { 0, 6, 0, 0, 6, 0 });
        Part("laser_toy", "Makeshift Toy Laser", 18, "11", EquipmentSocketKind.Underbarrel,
            new[] { 0, -10, -15, 0, 15, 0 }, new[] { 0, -3, -5, 0, 5, 0 }, makeshift: true);
        Part("internal_springs_improved", "Improved Internal Springs", 20, "1", EquipmentSocketKind.Special,
            new[] { 0, 0, 12, 0, 0, 0 }, new[] { 0, 0, 5, 0, 0, 0 }, group: SpringGroup);
    }
}
