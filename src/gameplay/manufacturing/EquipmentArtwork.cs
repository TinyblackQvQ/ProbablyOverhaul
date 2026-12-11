using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity.Visuals;
using UnityEngine;

namespace ProbablyOverhaul.Manufacturing;

/// <summary>Localized display names for equipment ratings and suppression status.</summary>
public sealed class EquipmentStatTexts
{
    private static readonly (EquipmentRating Stat, string Field, string Fallback)[] StatKeys =
    {
        (EquipmentRating.Firepower, "firepower", "Firepower"),
        (EquipmentRating.Style, "style", "Style"),
        (EquipmentRating.Reliability, "reliability", "Reliability"),
        (EquipmentRating.Recoil, "recoil", "Recoil Control"),
        (EquipmentRating.Ergonomics, "ergonomics", "Ergonomics"),
        (EquipmentRating.Accuracy, "accuracy", "Accuracy")
    };

    private readonly TextRef[] stats = new TextRef[StatKeys.Length];
    internal readonly TextRef Suppressed;

    private EquipmentStatTexts(TextCatalog texts)
    {
        var orderUi = new ResourceId(ResourceId.VanillaSource, "interface", "equipment_order");
        foreach (var (stat, field, fallback) in StatKeys)
            stats[(int)stat] = texts.Bind(orderUi, field, fallback);
        Suppressed = texts.Bind(orderUi, "suppressed", "Suppressed");
    }

    public string StatName(EquipmentRating stat) => stats[(int)stat].Value;
    public string SuppressedText => Suppressed.Value;
    public static EquipmentStatTexts Bind(TextCatalog texts) => new(texts ?? throw new ArgumentNullException(nameof(texts)));
    public static EquipmentStatTexts Bind(I18n.I18n texts) => new((texts ?? throw new ArgumentNullException(nameof(texts))).ForSource(ResourceId.VanillaSource));
    public static EquipmentStatTexts CreateFallback() => new(new I18n.I18n().ForSource(ResourceId.VanillaSource));
}

/// <summary>Positions an installed part relative to the unrotated body's top left in sprite pixels
/// (right and up positive). A rear attachment may also shift the body within its expanded footprint.</summary>
public readonly struct EquipmentSpritePlacement
{
    public ResourceId Sprite { get; }
    public Vector2 Offset { get; }
    public float BodyOffsetX { get; }
    public float BodyOffsetY { get; }
    public int Orientation { get; }
    public bool Flip { get; }
    public int? Layer { get; }

    public EquipmentSpritePlacement(ResourceId sprite, Vector2 offset, float bodyOffsetX = 0,
        float bodyOffsetY = 0, int orientation = 0, bool flip = false, int? layer = null)
    {
        if (sprite.Kind != "sprite") throw new ArgumentException("Expected a sprite ID.", nameof(sprite));
        Sprite = sprite;
        Offset = offset;
        BodyOffsetX = bodyOffsetX;
        BodyOffsetY = bodyOffsetY;
        Orientation = GunModPlacement.NormalizeOrientation(orientation);
        Flip = flip;
        Layer = layer;
    }
}

/// <summary>Optional inventory art for an attachment. Declare its sprite with the layer source during registration.</summary>
public interface IEquipmentAttachmentArtwork : IItemComponent
{
    bool TryLocate(ResourceId equipment, out EquipmentSpritePlacement placement);
}

/// <summary>Optional socket-anchored inventory art for an attachment, composed with the host slot's pixel anchor.</summary>
public interface IEquipmentAttachmentOverlay : IItemComponent
{
    bool TryGetOverlay(IGameItem equipment, EquipmentSlotSpec slot, out EquipmentSpritePlacement overlay);
}

internal readonly struct PlacementData
{
    internal ResourceId Sprite { get; }
    internal float OffsetX { get; }
    internal float OffsetY { get; }
    internal float BodyOffsetX { get; }
    internal float BodyOffsetY { get; }
    internal int Orientation { get; }
    internal bool Flip { get; }
    internal int? Layer { get; }

    internal PlacementData(ResourceId sprite, float offsetX, float offsetY, float bodyOffsetX = 0,
        float bodyOffsetY = 0, int orientation = 0, bool flip = false, int? layer = null)
    {
        if (sprite.Kind != "sprite") throw new ArgumentException("Expected a sprite asset ID.", nameof(sprite));
        Sprite = sprite;
        OffsetX = offsetX;
        OffsetY = offsetY;
        BodyOffsetX = bodyOffsetX;
        BodyOffsetY = bodyOffsetY;
        Orientation = GunModPlacement.NormalizeOrientation(orientation);
        Flip = flip;
        Layer = layer;
    }

    internal PlacementData(EquipmentSpritePlacement placement)
        : this(placement.Sprite, placement.Offset.x, placement.Offset.y, placement.BodyOffsetX,
            placement.BodyOffsetY, placement.Orientation, placement.Flip, placement.Layer) { }

    internal EquipmentSpritePlacement ToPlacement() =>
        new(Sprite, new Vector2(OffsetX, OffsetY), BodyOffsetX, BodyOffsetY, Orientation, Flip, Layer);
}

/// <summary>Sharable attachment artwork supporting a socket-anchored default placement and per-equipment overrides.</summary>
public sealed class EquipmentAttachmentArtwork : IEquipmentAttachmentArtwork, IEquipmentAttachmentOverlay, ISharableComponent
{
    private readonly PlacementData? defaultPlacement;
    private readonly Dictionary<ResourceId, PlacementData> perEquipment;

    public EquipmentAttachmentArtwork(EquipmentSpritePlacement defaultPlacement, IReadOnlyDictionary<ResourceId, EquipmentSpritePlacement> perEquipment = null)
        : this(new PlacementData(defaultPlacement), ConvertMap(perEquipment)) { }

    public EquipmentAttachmentArtwork(ResourceId sprite, Vector2 localOffset = default, float bodyOffsetX = 0,
        IReadOnlyDictionary<ResourceId, EquipmentSpritePlacement> perEquipment = null)
        : this(new PlacementData(sprite, localOffset.x, localOffset.y, bodyOffsetX), ConvertMap(perEquipment))
    { }

    public EquipmentAttachmentArtwork(IReadOnlyDictionary<ResourceId, EquipmentSpritePlacement> perEquipment)
        : this((PlacementData?)null, ConvertMap(perEquipment ?? throw new ArgumentNullException(nameof(perEquipment)))) { }

    internal EquipmentAttachmentArtwork(PlacementData? defaultPlacement, Dictionary<ResourceId, PlacementData> perEquipment)
    {
        this.defaultPlacement = defaultPlacement;
        this.perEquipment = perEquipment;
    }

    private static Dictionary<ResourceId, PlacementData> ConvertMap(IReadOnlyDictionary<ResourceId, EquipmentSpritePlacement> source)
    {
        if (source == null) return null;
        var map = new Dictionary<ResourceId, PlacementData>(source.Count);
        foreach (var entry in source) map[entry.Key] = new PlacementData(entry.Value);
        return map;
    }

    public bool TryLocate(ResourceId equipment, out EquipmentSpritePlacement placement)
    {
        if (perEquipment != null && perEquipment.TryGetValue(equipment, out var exact))
        { placement = exact.ToPlacement(); return true; }
        if (defaultPlacement.HasValue) { placement = defaultPlacement.Value.ToPlacement(); return true; }
        placement = default;
        return false;
    }

    public bool TryGetOverlay(IGameItem equipment, EquipmentSlotSpec slot, out EquipmentSpritePlacement overlay)
    {
        if (equipment != null && perEquipment != null && perEquipment.TryGetValue(equipment.Definition.Id, out var exact))
        { overlay = exact.ToPlacement(); return true; }
        if (defaultPlacement.HasValue)
        {
            var baseArt = defaultPlacement.Value;
            overlay = new EquipmentSpritePlacement(baseArt.Sprite, new Vector2(slot.Anchor.X + baseArt.OffsetX, slot.Anchor.Y + baseArt.OffsetY), baseArt.BodyOffsetX);
            return true;
        }
        overlay = default;
        return false;
    }
}

/// <summary>Writer for declaring default attachment overlay sprites and per-equipment placement overrides before publish.</summary>
public sealed class EquipmentArtworkWriter
{
    private readonly Dictionary<ResourceId, PlacementData> defaults = new();
    private readonly Dictionary<(ResourceId Attachment, ResourceId Equipment), PlacementData> overrides = new();
    private bool frozen;

    private void RequireEditable()
    {
        if (frozen) throw new InvalidOperationException("Equipment artwork registration has closed.");
    }

    private static void ValidateItemId(ResourceId id, string name)
    {
        if (id.Kind != "item") throw new ArgumentException("Expected an item ID.", name);
    }

    public EquipmentArtworkWriter SetDefault(ResourceId attachment, EquipmentSpritePlacement placement)
    {
        RequireEditable();
        ValidateItemId(attachment, nameof(attachment));
        defaults[attachment] = new PlacementData(placement);
        return this;
    }

    public EquipmentArtworkWriter SetDefault(ResourceId attachment, ResourceId sprite, Vector2 localOffset = default, float bodyOffsetX = 0) =>
        SetDefault(attachment, sprite, localOffset.x, localOffset.y, bodyOffsetX);

    public EquipmentArtworkWriter SetDefault(ResourceId attachment, ResourceId sprite, float offsetX, float offsetY, float bodyOffsetX = 0)
    {
        RequireEditable();
        ValidateItemId(attachment, nameof(attachment));
        defaults[attachment] = new PlacementData(sprite, offsetX, offsetY, bodyOffsetX);
        return this;
    }

    public EquipmentArtworkWriter SetPlacement(ResourceId attachment, ResourceId equipment, EquipmentSpritePlacement placement)
    {
        RequireEditable();
        ValidateItemId(attachment, nameof(attachment));
        ValidateItemId(equipment, nameof(equipment));
        overrides[(attachment, equipment)] = new PlacementData(placement);
        return this;
    }

    public EquipmentArtworkWriter SetPlacement(ResourceId attachment, ResourceId equipment, ResourceId sprite, Vector2 offset, float bodyOffsetX = 0) =>
        SetPlacement(attachment, equipment, sprite, offset.x, offset.y, bodyOffsetX);

    public EquipmentArtworkWriter SetPlacement(ResourceId attachment, ResourceId equipment, ResourceId sprite, float offsetX, float offsetY, float bodyOffsetX = 0)
    {
        RequireEditable();
        ValidateItemId(attachment, nameof(attachment));
        ValidateItemId(equipment, nameof(equipment));
        overrides[(attachment, equipment)] = new PlacementData(sprite, offsetX, offsetY, bodyOffsetX);
        return this;
    }

    internal EquipmentArtworkCatalog Freeze()
    {
        RequireEditable();
        frozen = true;
        return new EquipmentArtworkCatalog(
            new Dictionary<ResourceId, PlacementData>(defaults),
            new Dictionary<(ResourceId Attachment, ResourceId Equipment), PlacementData>(overrides));
    }
}

/// <summary>Published read-only registry of attachment overlay defaults and exact per-equipment overrides.</summary>
public sealed class EquipmentArtworkCatalog
{
    private readonly Dictionary<ResourceId, PlacementData> defaults;
    private readonly Dictionary<(ResourceId Attachment, ResourceId Equipment), PlacementData> overrides;

    internal EquipmentArtworkCatalog(
        Dictionary<ResourceId, PlacementData> defaults,
        Dictionary<(ResourceId Attachment, ResourceId Equipment), PlacementData> overrides)
    {
        this.defaults = defaults;
        this.overrides = overrides;
    }

    public bool TryGetDefault(ResourceId attachment, out EquipmentSpritePlacement placement)
    {
        if (defaults.TryGetValue(attachment, out var data)) { placement = data.ToPlacement(); return true; }
        placement = default;
        return false;
    }

    public bool TryGetPlacement(ResourceId attachment, ResourceId equipment, out EquipmentSpritePlacement placement)
    {
        if (overrides.TryGetValue((attachment, equipment), out var data)) { placement = data.ToPlacement(); return true; }
        placement = default;
        return false;
    }

    public IEquipmentAttachmentArtwork CreatePartArtwork(ResourceId attachment)
    {
        Dictionary<ResourceId, PlacementData> exact = null;
        foreach (var entry in overrides)
            if (entry.Key.Attachment.Equals(attachment))
                (exact ??= new Dictionary<ResourceId, PlacementData>())[entry.Key.Equipment] = entry.Value;
        if (defaults.TryGetValue(attachment, out var def))
            return new EquipmentAttachmentArtwork(def, exact);
        return exact != null ? new EquipmentAttachmentArtwork(null, exact) : null;
    }

    public void PrepareSprites(ISpriteLayerSource sprites)
    {
        if (sprites == null) return;
        foreach (var placement in defaults.Values) sprites.Prepare(placement.Sprite);
        foreach (var placement in overrides.Values) sprites.Prepare(placement.Sprite);
    }
}

public static class EquipmentArtwork
{
    public static readonly ContentFlow<EquipmentArtworkWriter, EquipmentArtworkCatalog> Placements =
        new(new ResourceId(ResourceId.VanillaSource, "flow", "equipment_artwork_placements"));

    internal static FlowOrdering DefineFlow(RegistrationPlan plan)
    {
        var writer = new EquipmentArtworkWriter();
        return plan.Define(Placements,
            _ => writer,
            () => writer.Freeze());
    }

    internal static void RegisterVanilla(EquipmentArtworkWriter writer)
    {
        void Position(string body, string part, float x, float y)
        {
            var id = StockItem.Item(part);
            var sprite = StockItem.Art(part, "installed").Id;
            float shift = part switch { "stock" => 32, "short_stock" => 16, _ => 0 };
            writer.SetDefault(id, sprite, 0f, 0f, shift);
            writer.SetPlacement(id, StockItem.Item(body), sprite, x, y, shift);
        }
        void AddAll(string mod, float pgX, float pgY, float hpX, float hpY, float hhpX, float hhpY, float glockX, float glockY, float smgX, float smgY, float sgX, float sgY)
        {
            Position("printed_gun", mod, pgX, pgY);
            Position("handmade_pistol", mod, hpX, hpY);
            Position("heavy_handmade_pistol", mod, hhpX, hhpY);
            Position("glock_receiver", mod, glockX, glockY);
            Position("smg", mod, smgX, smgY);
            Position("shotgun", mod, sgX, sgY);
        }
        AddAll("rds", 15, 4, 15, 5, 15, 4, 15, 4, 31, 5, 31, 4);
        AddAll("rds_makeshift", 17, 5, 16, 6, 16, 5, 20, 5, 32, 6, 38, 5);
        AddAll("silencer", 62, -3, 60, -1, 62, -3, 63, -4, 109, -6, 109, -4);
        AddAll("silencer2", 62, -5, 60, -2, 61, -4, 62, -5, 109, -6, 109, -5);
        AddAll("silencer_makeshift", 62, -2, 61, -1, 62, -2, 62, -3, 109, -3, 109, -3);
        AddAll("compensator", 63, -5, 61, -4, 62, -5, 63, -5, 109, -6, 109, -5);
        AddAll("laser", 43, -18, 37, -15, 42, -19, 43, -21, 88, -18, 91, -19);
        AddAll("laser2", 43, -18, 37, -15, 42, -19, 43, -21, 88, -18, 91, -19);
        AddAll("laser_toy", 36, -14, 34, -10, 34, -14, 35, -17, 88, -12, 77, -20);

        Position("smg", "barrel", 109, -3);
        Position("smg", "bipod", 58, -17);
        Position("smg", "gl", 54, -17);
        Position("smg", "grip", 58, -17);
        Position("shotgun", "grip", 45, -18);

        void Dual(string mod, string a, float ax, float ay, string b, float bx, float by)
        {
            Position(a, mod, ax, ay);
            Position(b, mod, bx, by);
        }
        Dual("mag_10mm", "heavy_handmade_pistol", -2, -40, "glock_receiver", -2, -36);
        Dual("mag_10mm_high", "heavy_handmade_pistol", -2, -40, "glock_receiver", -2, -36);
        Dual("mag_10mm_ext", "heavy_handmade_pistol", -3, -34, "glock_receiver", -2, -31);
        Dual("mag_22", "printed_gun", -2, -38, "handmade_pistol", 0, -37);
        Dual("mag_22_high", "printed_gun", -2, -38, "handmade_pistol", 0, -37);
        Dual("mag_22_ext", "printed_gun", -1, -39, "handmade_pistol", 1, -38);
        Dual("stock", "shotgun", -36, -4, "smg", -40, -3);
        Dual("short_stock", "shotgun", -21, -4, "smg", -24, -4);

        Position("smg", "mag_10mm_smg", 40, -27);
        Position("smg", "mag_10mm_smg_high", 41, -27);
        Position("smg", "mag_10mm_smg_box", 33, -25);
    }

    public static IEquipmentAttachmentArtwork BindPart(ResourceId part, ISpriteLayerSource sprites, EquipmentArtworkCatalog catalog = null)
    {
        if (catalog == null) return null;
        var art = catalog.CreatePartArtwork(part);
        if (sprites != null)
        {
            if (catalog.TryGetDefault(part, out var def)) sprites.Prepare(def.Sprite);
        }
        return art;
    }

    public static IRenderAssets BindGun(ISpriteLayerSource sprites, ResourceId bodySprite,
        IReadOnlyList<EquipmentSlotSpec> layout = null, EquipmentArtworkCatalog catalog = null,
        GunModPlacementRegistry placements = null)
    {
        if (sprites == null) throw new ArgumentNullException(nameof(sprites));
        sprites.Prepare(bodySprite);
        catalog?.PrepareSprites(sprites);
        var slots = layout ?? EquipmentSlotSpec.VanillaDefault;
        var visual = new ItemVisualBuilder();
        if (placements != null)
        {
            if (placements.VanillaSource != null)
                for (int i = 0; i < placements.VanillaSource.Placements.Count; i++)
                    if (placements.VanillaSource.Placements[i].ToSpriteResourceId() is { } spriteId)
                        sprites.Prepare(spriteId);
            for (int r = 0; r < slots.Count; r++)
            {
                string id = "back_" + r;
                visual.AddLayer(id, new DynamicSocketLayer(sprites, front: false, r, slots, catalog, placements));
                visual.Layer(id).BindState(item => item.Get<EquipmentVisualState>());
            }
            AddBody();
            for (int r = 0; r < slots.Count; r++)
            {
                string id = "front_" + r;
                visual.AddLayer(id, new DynamicSocketLayer(sprites, front: true, r, slots, catalog, placements));
                visual.Layer(id).BindState(item => item.Get<EquipmentVisualState>());
            }
            return visual.Build();
        }
        var ordered = new List<(int Order, int Index)>(slots.Count);
        for (int i = 0; i < slots.Count; i++) ordered.Add((slots[i].LayerOrder, i));
        ordered.Sort((a, b) =>
        {
            int byOrder = a.Order.CompareTo(b.Order);
            return byOrder != 0 ? byOrder : a.Index.CompareTo(b.Index);
        });

        bool addedBody = false;
        foreach (var (order, index) in ordered)
        {
            if (!addedBody && order >= 0)
            {
                AddBody();
                addedBody = true;
            }
            string layerId = "socket_" + index;
            visual.AddLayer(layerId, new SocketLayer(sprites, index, slots, catalog));
            visual.Layer(layerId).BindState(item => item.Get<EquipmentVisualState>());
        }
        if (!addedBody) AddBody();
        return visual.Build();

        void AddBody()
        {
            visual.AddLayer("body", new BodyLayer(sprites, bodySprite, slots, catalog, placements));
            visual.Layer("body").BindState(item => item.Get<EquipmentVisualState>());
        }
    }

    private static RenderLayerContent Place(ISpriteLayerSource sprites, ResourceId id, IGameItem item, float offsetX, float offsetY,
        IReadOnlyList<EquipmentSlotSpec> layout, EquipmentArtworkCatalog catalog, GunModPlacementRegistry placements,
        int orientation = 0, bool flip = false)
    {
        var layer = sprites.GetLayer(id);
        if (ReferenceEquals(layer.Texture, null)) return default;
        var shape = item.Shape.Grid;
        float totalW = shape.Width * 16f, totalH = shape.Height * 16f;
        var trim = layer.Bounds ?? new Rect(0, 0, 1, 1);
        float spriteW = layer.Uv.width * layer.Texture.width / trim.width;
        float spriteH = layer.Uv.height * layer.Texture.height / trim.height;
        int rot = GunModPlacement.NormalizeOrientation(orientation);
        var (shiftX, shiftY) = ResolveBodyShift(item, layout, catalog, placements);
        var visualTrim = TransformTrim(trim, rot, flip);
        float drawW = (rot & 1) == 1 ? spriteH : spriteW;
        float drawH = (rot & 1) == 1 ? spriteW : spriteH;
        float xMin = shiftX + offsetX;
        float yTop = totalH - shiftY + offsetY;
        var rect = new Rect(
            (xMin + visualTrim.x * drawW) / totalW,
            (yTop - drawH + visualTrim.y * drawH) / totalH,
            visualTrim.width * drawW / totalW,
            visualTrim.height * drawH / totalH);
        var content = new RenderLayerContent(layer.Texture, rect, layer.Material, layer.Uv).WithTint(layer.Tint);
        return rot != 0 || flip ? content.WithTransform(rot, flip) : content;
    }

    internal static Rect TransformTrim(Rect trim, int orientation, bool flip)
    {
        float x0 = flip ? 1f - trim.xMax : trim.xMin;
        float x1 = flip ? 1f - trim.xMin : trim.xMax;
        float y0 = trim.yMin;
        float y1 = trim.yMax;
        return GunModPlacement.NormalizeOrientation(orientation) switch
        {
            1 => new Rect(1f - y1, x0, y1 - y0, x1 - x0),
            2 => new Rect(1f - x1, 1f - y1, x1 - x0, y1 - y0),
            3 => new Rect(y0, 1f - x1, y1 - y0, x1 - x0),
            _ => new Rect(x0, y0, x1 - x0, y1 - y0)
        };
    }

    internal static (float X, float Y) ResolveBodyShift(IGameItem item, IReadOnlyList<EquipmentSlotSpec> layout,
        EquipmentArtworkCatalog catalog, GunModPlacementRegistry placements)
    {
        if (item.TryGet<EquipmentSockets>(out var socketsComp))
        {
            var (cx, cy) = socketsComp.BodyCellOffset;
            float sx = cx != 0 ? cx * 16f : BodyShiftX(item, layout, catalog, placements);
            return (sx, cy * 16f);
        }
        return (BodyShiftX(item, layout, catalog, placements), 0f);
    }

    private static float BodyShiftX(IGameItem item, IReadOnlyList<EquipmentSlotSpec> layout, EquipmentArtworkCatalog catalog,
        GunModPlacementRegistry placements = null)
    {
        var slots = ResolveLayout(item, layout);
        float shift = 0;
        for (int i = 0; i < slots.Count; i++)
            if (slots[i].ShiftBody && TryLocate(catalog, placements, null, slots, item, i, out var placement))
                shift += placement.BodyOffsetX;
        return shift;
    }

    internal static IReadOnlyList<EquipmentSlotSpec> ResolveLayout(IGameItem item, IReadOnlyList<EquipmentSlotSpec> layout) =>
        layout ?? (item.TryGet<EquipmentSockets>(out var sockets) ? sockets.Layout : EquipmentSlotSpec.VanillaDefault);

    internal static bool TryLocate(EquipmentArtworkCatalog catalog, GunModPlacementRegistry placements, ISpriteLayerSource sprites,
        IReadOnlyList<EquipmentSlotSpec> layout, IGameItem body, int index, out EquipmentSpritePlacement placement)
    {
        placement = default;
        if (!body.TryGet<IItemSockets>(out var sockets) || (uint)index >= (uint)sockets.Sockets.Count) return false;
        var part = sockets.Sockets[index].Installed;
        if (part == null) return false;
        var partId = part.Definition.Id;
        var bodyId = body.Definition.Id;
        if (placements != null && placements.Find(GunModPlacementCodec.FormatItemKey(bodyId), GunModPlacementCodec.FormatItemKey(partId)) is { } row)
        {
            if (row.ToSpriteResourceId() is not { } spriteId) return false;
            placement = new EquipmentSpritePlacement(spriteId, new Vector2(row.X, row.Y), 0f, 0f, row.NormalizedOrientation, row.Flip, row.Layer);
            return true;
        }
        var slot = (uint)index < (uint)layout.Count ? layout[index] : default;
        if (catalog != null && catalog.TryGetPlacement(partId, bodyId, out placement)) return true;
        if (part.TryGet<IEquipmentAttachmentOverlay>(out var overlay) && overlay.TryGetOverlay(body, slot, out placement)) return true;
        if (part.TryGet<IEquipmentAttachmentArtwork>(out var art) && art.TryLocate(bodyId, out placement)) return true;
        if (catalog != null && catalog.TryGetDefault(partId, out var fallback))
        {
            placement = new EquipmentSpritePlacement(fallback.Sprite, new Vector2(slot.Anchor.X, slot.Anchor.Y) + fallback.Offset, fallback.BodyOffsetX);
            return true;
        }
        return false;
    }

    private sealed class BodyLayer : IRenderable
    {
        private readonly ISpriteLayerSource sprites;
        private readonly ResourceId bodySprite;
        private readonly IReadOnlyList<EquipmentSlotSpec> layout;
        private readonly EquipmentArtworkCatalog catalog;
        private readonly GunModPlacementRegistry placements;
        internal BodyLayer(ISpriteLayerSource sprites, ResourceId bodySprite, IReadOnlyList<EquipmentSlotSpec> layout,
            EquipmentArtworkCatalog catalog, GunModPlacementRegistry placements)
        {
            this.sprites = sprites;
            this.bodySprite = bodySprite;
            this.layout = layout;
            this.catalog = catalog;
            this.placements = placements;
        }
        public RenderLayerContent Resolve(IGameItem item, IRenderState state) =>
            Place(sprites, bodySprite, item, 0, 0, layout, catalog, placements);
    }

    private sealed class SocketLayer : IRenderable
    {
        private readonly ISpriteLayerSource sprites;
        private readonly int index;
        private readonly IReadOnlyList<EquipmentSlotSpec> layout;
        private readonly EquipmentArtworkCatalog catalog;
        internal SocketLayer(ISpriteLayerSource sprites, int index, IReadOnlyList<EquipmentSlotSpec> layout, EquipmentArtworkCatalog catalog)
        {
            this.sprites = sprites;
            this.index = index;
            this.layout = layout;
            this.catalog = catalog;
        }
        public RenderLayerContent Resolve(IGameItem item, IRenderState state)
        {
            var slots = ResolveLayout(item, layout);
            return TryLocate(catalog, null, sprites, slots, item, index, out var placement)
                ? Place(sprites, placement.Sprite, item, placement.Offset.x, placement.Offset.y, slots, catalog, null, placement.Orientation, placement.Flip) : default;
        }
    }

    private sealed class DynamicSocketLayer : IRenderable
    {
        private readonly ISpriteLayerSource sprites;
        private readonly bool front;
        private readonly int rank;
        private readonly IReadOnlyList<EquipmentSlotSpec> layout;
        private readonly EquipmentArtworkCatalog catalog;
        private readonly GunModPlacementRegistry placements;
        internal DynamicSocketLayer(ISpriteLayerSource sprites, bool front, int rank, IReadOnlyList<EquipmentSlotSpec> layout,
            EquipmentArtworkCatalog catalog, GunModPlacementRegistry placements)
        {
            this.sprites = sprites;
            this.front = front;
            this.rank = rank;
            this.layout = layout;
            this.catalog = catalog;
            this.placements = placements;
        }
        public RenderLayerContent Resolve(IGameItem item, IRenderState state)
        {
            var slots = ResolveLayout(item, layout);
            var visual = state as EquipmentVisualState;
            if (visual == null || !visual.TryGetOrderedLayer(front, rank, item, slots, catalog, placements, sprites, out var placement))
                return default;
            return Place(sprites, placement.Sprite, item, placement.Offset.x, placement.Offset.y, slots, catalog, placements, placement.Orientation, placement.Flip);
        }
    }
}

/// <summary>Notifies composite gun render layers whenever attached parts or gun mod placement tables change.</summary>
public sealed class EquipmentVisualState : ItemComponent, IRenderState, IReplacesBaseSprite
{
    private readonly GunModPlacementRegistry placements;
    private readonly List<(int Order, int Index, EquipmentSpritePlacement Placement)> back = new();
    private readonly List<(int Order, int Index, EquipmentSpritePlacement Placement)> front = new();
    public event Action Changed;
    private int version = -1;
    private int placementVersion = -1;
    private int cacheInfoVersion = -1;
    private int cachePlacementVersion = -1;
    private bool cacheBypass;

    public EquipmentVisualState(GunModPlacementRegistry placements = null) => this.placements = placements;

    protected override void OnCreated()
    {
        Owner.Components.InformationChanged += Refresh;
        if (placements != null) placements.Changed += Refresh;
        Refresh();
    }
    protected override void OnDestroyed()
    {
        if (Owner != null) Owner.Components.InformationChanged -= Refresh;
        if (placements != null) placements.Changed -= Refresh;
    }

    internal bool TryGetOrderedLayer(bool isFront, int rank, IGameItem body, IReadOnlyList<EquipmentSlotSpec> slots,
        EquipmentArtworkCatalog catalog, GunModPlacementRegistry registry, ISpriteLayerSource sprites, out EquipmentSpritePlacement placement)
    {
        int infoVer = body.Components.InformationVersion;
        int tableVer = registry?.Version ?? 0;
        bool bypass = registry?.Bypass == true;
        if (cacheInfoVersion != infoVer || cachePlacementVersion != tableVer || cacheBypass != bypass)
        {
            back.Clear();
            front.Clear();
            for (int i = 0; i < slots.Count; i++)
            {
                if (!EquipmentArtwork.TryLocate(catalog, registry, sprites, slots, body, i, out var resolved)) continue;
                int order = resolved.Layer ?? slots[i].LayerOrder;
                (order < 0 ? back : front).Add((order, i, resolved));
            }
            static int Compare((int Order, int Index, EquipmentSpritePlacement Placement) a, (int Order, int Index, EquipmentSpritePlacement Placement) b)
            {
                int byOrder = a.Order.CompareTo(b.Order);
                return byOrder != 0 ? byOrder : a.Index.CompareTo(b.Index);
            }
            back.Sort(Compare);
            front.Sort(Compare);
            cacheInfoVersion = infoVer;
            cachePlacementVersion = tableVer;
            cacheBypass = bypass;
        }
        var bucket = isFront ? front : back;
        if ((uint)rank < (uint)bucket.Count)
        {
            placement = bucket[rank].Placement;
            return true;
        }
        placement = default;
        return false;
    }

    private void Refresh()
    {
        int next = Owner.Components.InformationVersion;
        int nextTable = placements?.Version ?? 0;
        if (next == version && nextTable == placementVersion) return;
        version = next;
        placementVersion = nextTable;
        Changed?.Invoke();
    }
}
