using System;
using System.Collections.Generic;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity.Visuals;
using UnityEngine;

namespace ProbablyOverhaul.Manufacturing;

internal sealed class EquipmentStatTexts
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

    internal string StatName(EquipmentRating stat) => stats[(int)stat].Value;
    internal static EquipmentStatTexts Bind(TextCatalog texts) => new(texts);
    internal static EquipmentStatTexts CreateFallback() => new(new I18n.I18n().ForSource(ResourceId.VanillaSource));
}

/// <summary>Positions an installed part relative to the unrotated body's top left in sprite pixels
/// (right and up positive). A rear attachment may also shift the body within its expanded footprint.</summary>
public readonly struct EquipmentSpritePlacement
{
    public ResourceId Sprite { get; }
    public Vector2 Offset { get; }
    public float BodyOffsetX { get; }

    public EquipmentSpritePlacement(ResourceId sprite, Vector2 offset, float bodyOffsetX = 0)
    {
        if (sprite.Kind != "sprite") throw new ArgumentException("Expected a sprite ID.", nameof(sprite));
        Sprite = sprite;
        Offset = offset;
        BodyOffsetX = bodyOffsetX;
    }
}

/// <summary>Optional inventory art for an attachment. Declare its sprite with the layer source during registration.</summary>
public interface IEquipmentAttachmentArtwork : IItemComponent
{
    bool TryLocate(ResourceId equipment, out EquipmentSpritePlacement placement);
}

internal static class EquipmentArtwork
{
    private sealed class AttachmentArt : IEquipmentAttachmentArtwork, ISharableComponent
    {
        internal ResourceId Sprite { get; }
        internal AttachmentArt(ResourceId sprite) { Sprite = sprite; }
        internal readonly Dictionary<ResourceId, EquipmentSpritePlacement> Positions = new();
        public bool TryLocate(ResourceId equipment, out EquipmentSpritePlacement placement) =>
            Positions.TryGetValue(equipment, out placement);
    }
    private static readonly Dictionary<ResourceId, AttachmentArt> Attachments = BuildOverlays();
    private static Dictionary<ResourceId, AttachmentArt> BuildOverlays()
    {
        var map = new Dictionary<ResourceId, AttachmentArt>();
        void Position(string body, string part, float x, float y)
        {
            var id = StockItem.Item(part);
            if (!map.TryGetValue(id, out var art)) map.Add(id, art = new AttachmentArt(StockItem.Art(part, "installed").Id));
            float shift = part switch { "stock" => 32, "short_stock" => 16, _ => 0 };
            art.Positions.Add(StockItem.Item(body), new EquipmentSpritePlacement(art.Sprite, new Vector2(x, y), shift));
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
        AddAll("rds", 16, 4, 16, 5, 16, 4, 16, 4, 32, 5, 32, 4);
        AddAll("rds_makeshift", 17, 5, 16, 7, 16, 5, 20, 5, 32, 5, 38, 5);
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
        return map;
    }

    internal static IEquipmentAttachmentArtwork BindPart(ResourceId part, ISpriteLayerSource sprites)
    {
        if (!Attachments.TryGetValue(part, out var art)) return null;
        sprites?.Prepare(art.Sprite);
        return art;
    }

    internal static IRenderAssets BindGun(ISpriteLayerSource sprites, ResourceId bodySprite)
    {
        sprites.Prepare(bodySprite);
        var visual = new ItemVisualBuilder();
        visual.AddLayer("stock", new SocketLayer(sprites, 0));
        visual.Layer("stock").BindState(item => item.Get<EquipmentVisualState>());
        visual.AddLayer("body", new BodyLayer(sprites, bodySprite));
        visual.Layer("body").BindState(item => item.Get<EquipmentVisualState>());
        AddAttachment("rail", 1);
        AddAttachment("magazine", 2);
        AddAttachment("underbarrel", 3);
        AddAttachment("barrel", 4);
        return visual.Build();

        void AddAttachment(string id, int socketIndex)
        {
            visual.AddLayer(id, new SocketLayer(sprites, socketIndex));
            visual.Layer(id).BindState(item => item.Get<EquipmentVisualState>());
        }
    }

    private static RenderLayerContent Place(ISpriteLayerSource sprites, ResourceId id, IGameItem item, float offsetX, float offsetY)
    {
        var layer = sprites.GetLayer(id);
        if (ReferenceEquals(layer.Texture, null)) return default;
        var shape = item.Shape.Grid;
        float totalW = shape.Width * 16f, totalH = shape.Height * 16f;
        var trim = layer.Bounds ?? new Rect(0, 0, 1, 1);
        float spriteW = layer.Uv.width * layer.Texture.width / trim.width;
        float spriteH = layer.Uv.height * layer.Texture.height / trim.height;
        float stockShift = TryLocate(item, 0, out var rear) ? rear.BodyOffsetX : 0;
        float xMin = stockShift + offsetX;
        float yTop = totalH + offsetY;
        var rect = new Rect(
            (xMin + trim.x * spriteW) / totalW,
            (yTop - spriteH + trim.y * spriteH) / totalH,
            trim.width * spriteW / totalW,
            trim.height * spriteH / totalH);
        return new RenderLayerContent(layer.Texture, rect, layer.Material, layer.Uv).WithTint(layer.Tint);
    }

    private static bool TryLocate(IGameItem body, int index, out EquipmentSpritePlacement placement)
    {
        placement = default;
        return body.TryGet<IItemSockets>(out var sockets) && (uint)index < (uint)sockets.Sockets.Count &&
            sockets.Sockets[index].Installed?.TryGet<IEquipmentAttachmentArtwork>(out var art) == true &&
            art.TryLocate(body.Definition.Id, out placement);
    }

    private sealed class BodyLayer : IRenderable
    {
        private readonly ISpriteLayerSource sprites;
        private readonly ResourceId bodySprite;
        internal BodyLayer(ISpriteLayerSource sprites, ResourceId bodySprite) { this.sprites = sprites; this.bodySprite = bodySprite; }
        public RenderLayerContent Resolve(IGameItem item, IRenderState state) => Place(sprites, bodySprite, item, 0, 0);
    }

    private sealed class SocketLayer : IRenderable
    {
        private readonly ISpriteLayerSource sprites;
        private readonly int index;
        internal SocketLayer(ISpriteLayerSource sprites, int index) { this.sprites = sprites; this.index = index; }
        public RenderLayerContent Resolve(IGameItem item, IRenderState state)
        {
            return TryLocate(item, index, out var placement)
                ? Place(sprites, placement.Sprite, item, placement.Offset.x, placement.Offset.y) : default;
        }
    }
}

internal sealed class EquipmentVisualState : ItemComponent, IRenderState, IReplacesBaseSprite
{
    public event Action Changed;
    private int version = -1;
    protected override void OnCreated()
    {
        Owner.Components.InformationChanged += Refresh;
        Refresh();
    }
    protected override void OnDestroyed() { if (Owner != null) Owner.Components.InformationChanged -= Refresh; }
    private void Refresh()
    {
        int next = Owner.Components.InformationVersion;
        if (next == version) return;
        version = next;
        Changed?.Invoke();
    }
}
