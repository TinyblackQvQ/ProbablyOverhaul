using System;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Shop;

/// <summary>Projects the occupied cells of a selection about the grabbed cell without editing any mounted shape.</summary>
internal readonly struct ShopFormation
{
    internal int PivotX { get; }
    internal int PivotY { get; }
    internal int Turns { get; }
    internal bool Flip { get; }
    internal bool Centered { get; }
    internal bool Changed => Flip || Turns != 0;
    internal ShopFormation(int x, int y, int turns, bool flip, bool centered = false)
    { PivotX = x; PivotY = y; Turns = turns & 3; Flip = flip; Centered = centered; }
    private (int X, int Y) Point(int x, int y)
    {
        x -= PivotX; y -= PivotY;
        if (Flip) x = -x;
        return Turns switch { 1 => (-y, x), 2 => (-x, -y), 3 => (y, -x), _ => (x, y) };
    }
    internal (int X, int Y, ShapeGrid Grid, int Rotation, bool Flipped) Project(IItemShape shape, int x, int y, int dx = 0, int dy = 0)
    {
        var grid = shape.Grid;
        int rot = shape.Rotation;
        int rotation = (Turns + (Flip ? -rot : rot)) & 3;
        var projected = Flip ? grid.Mirrored() : grid;
        bool flipped = (shape.Flip?.Flipped == true) ^ Flip;
        if (Centered) return (PivotX + dx - projected.GetWidth(rotation)/2, PivotY + dy - projected.GetHeight(rotation)/2, projected, rotation, flipped);
        var a = Point(x,y);
        var b = Point(x + grid.GetWidth(rot) - 1, y + grid.GetHeight(rot) - 1);
        return (PivotX + dx + Math.Min(a.X, b.X), PivotY + dy + Math.Min(a.Y, b.Y),
            projected, rotation, flipped);
    }
}
