using System;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Items;

/// <summary>Shared, immutable unrotated 0/1 grid. Rotation queries do not allocate or mutate it.</summary>
public sealed class ShapeGrid
{
    public static ShapeGrid SingleCell { get; } = Rectangle(1, 1);
    private readonly byte[] cells;
    public int Width { get; }
    public int Height { get; }
    public int OccupiedCount { get; }

    public ShapeGrid(int width, int height, byte[] cells)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (cells == null || cells.Length != checked(width * height)) throw new ArgumentException("Invalid shape grid.", nameof(cells));
        this.cells = (byte[])cells.Clone();
        Width = width; Height = height;
        foreach (byte cell in cells)
        {
            if (cell > 1) throw new ArgumentException("Shape cells must be 0 or 1.", nameof(cells));
            if (cell != 0) OccupiedCount++;
        }
        if (OccupiedCount == 0) throw new ArgumentException("Shape must occupy a cell.", nameof(cells));
    }

    private ShapeGrid mirrored;
    /// <summary>Returns the horizontally mirrored unrotated footprint.</summary>
    public ShapeGrid Mirrored()
    {
        if (mirrored != null) return mirrored;
        if (OccupiedCount == cells.Length) return this;
        var copy = new byte[cells.Length];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++) copy[y * Width + x] = cells[y * Width + Width - 1 - x];
        mirrored = new ShapeGrid(Width, Height, copy) { mirrored = this };
        return mirrored;
    }

    public static ShapeGrid Rectangle(int width, int height)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        var cells = new byte[checked(width * height)];
        for (int i = 0; i < cells.Length; i++) cells[i] = 1;
        return new ShapeGrid(width, height, cells);
    }

    public ShapeGrid WithRectangle(int x, int y, int width, int height)
    {
        if (x < 0 || y < 0 || width <= 0 || height <= 0) throw new ArgumentOutOfRangeException();
        int w = Math.Max(Width, checked(x + width)), h = Math.Max(Height, checked(y + height));
        var combined = new byte[checked(w * h)];
        for (int row = 0; row < Height; row++) Array.Copy(cells, row * Width, combined, row * w, Width);
        for (int row = y; row < y + height; row++) Array.Fill(combined, (byte)1, row * w + x, width);
        return new ShapeGrid(w, h, combined);
    }

    public int GetWidth(int rotation) { ValidateRotation(rotation); return (rotation & 1) == 0 ? Width : Height; }
    public int GetHeight(int rotation) { ValidateRotation(rotation); return (rotation & 1) == 0 ? Height : Width; }
    public bool Contains(int x, int y, int rotation = 0)
    {
        if (x < 0 || y < 0 || x >= GetWidth(rotation) || y >= GetHeight(rotation)) return false;
        int originalX, originalY;
        switch (rotation)
        {
            case 0: originalX = x; originalY = y; break;
            case 1: originalX = y; originalY = Height - 1 - x; break;
            case 2: originalX = Width - 1 - x; originalY = Height - 1 - y; break;
            default: originalX = Width - 1 - y; originalY = x; break;
        }
        return cells[originalY * Width + originalX] != 0;
    }

    internal static void ValidateRotation(int rotation)
    {
        if ((uint)rotation > 3) throw new ArgumentOutOfRangeException(nameof(rotation));
    }
}

public interface IItemShape : IItemComponent
{
    ShapeGrid Grid { get; }
    /// <summary>Optional horizontal mirror control for this footprint.</summary>
    IItemFlip Flip { get; }
    int Rotation { get; set; }
}

/// <summary>A footprint selected by persistent instance state, such as growth stage or module form.</summary>
public interface IDynamicItemShape : IItemShape, IItemStateComponent { }

public interface IItemFlip
{
    bool Flipped { get; set; }
}

public sealed class ItemShape : ItemComponent, IItemShape, IItemFlip, IDefaultItemStateComponent
{
    private static readonly ItemStateSchema schema = new ItemStateSchema(new JObject { ["rotation"] = 0, ["flipped"] = false });
    private int rotation;
    private readonly ShapeGrid original;
    public IItemFlip Flip => this;
    public bool Flipped { get; set; }
    public ShapeGrid Grid => Flipped ? original.Mirrored() : original;
    public int Rotation { get => rotation; set { ShapeGrid.ValidateRotation(value); rotation = value; } }
    /// <summary>Stable identity of the built-in shape component, including when used by a Mod's item.</summary>
    public string StateKey => "probablystolen::component/item_shape";
    public int SchemaVersion => 1;
    public ItemStateSchema DataSchema => schema;
    public ItemShape(ShapeGrid grid) { original = grid ?? throw new ArgumentNullException(nameof(grid)); }
    public JObject SaveData() => new JObject { ["rotation"] = Rotation, ["flipped"] = Flipped };
    public void ReadData(JObject data, int schemaVersion)
    {
        if (schemaVersion != SchemaVersion) throw new ArgumentException("Unsupported shape schema version.", nameof(schemaVersion));
        if (!schema.TryReadDataWithDefault(data, out var current, false)) throw new ArgumentException("Invalid shape state.", nameof(data));
        Rotation = current.Value<int>("rotation");
        Flipped = current.Value<bool>("flipped");
    }
}
