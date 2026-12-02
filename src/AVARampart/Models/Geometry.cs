namespace AVARampart.Models;

/// <summary>
/// The coast is a grid of square tiles. The engine works in tile units (a tile is 1 wide, its centre at x + 0.5); the
/// view scales a tile to <see cref="TilePixels"/> screen pixels.
/// </summary>
public static class Field
{
    public const int Columns = 60;
    public const int Rows = 40;
    public const double TilePixels = 16;

    /// <summary>The fixed step the game runs at: 60 updates a second.</summary>
    public const double Step = 1.0 / 60;

    public static bool Inside(Cell c) => c.X >= 0 && c.Y >= 0 && c.X < Columns && c.Y < Rows;
    public static bool Inside(Vec v) => v.X >= 0 && v.Y >= 0 && v.X < Columns && v.Y < Rows;
}

/// <summary>A tile of the grid.</summary>
public readonly record struct Cell(int X, int Y)
{
    public Vec Center => new(X + 0.5, Y + 0.5);
    public static Cell At(Vec p) => new((int)Math.Floor(p.X), (int)Math.Floor(p.Y));
    public static Cell operator +(Cell a, Cell b) => new(a.X + b.X, a.Y + b.Y);
    public static Cell operator -(Cell a, Cell b) => new(a.X - b.X, a.Y - b.Y);

    /// <summary>The four cells that share an edge with this one.</summary>
    public IEnumerable<Cell> Neighbours()
    {
        yield return new Cell(X + 1, Y);
        yield return new Cell(X - 1, Y);
        yield return new Cell(X, Y + 1);
        yield return new Cell(X, Y - 1);
    }

    /// <summary>The eight cells around this one.</summary>
    public IEnumerable<Cell> Around()
    {
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (dx != 0 || dy != 0) yield return new Cell(X + dx, Y + dy);
    }

    public override string ToString() => $"[{X},{Y}]";
}

/// <summary>A 2D point or vector, in tiles.</summary>
public readonly record struct Vec(double X, double Y)
{
    public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec operator -(Vec a, Vec b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec operator *(Vec a, double k) => new(a.X * k, a.Y * k);
    public double Length => Math.Sqrt(X * X + Y * Y);
    public Vec Normalized => Length < 1e-9 ? new Vec(0, 0) : this * (1 / Length);
    public static Vec FromAngle(double radians) => new(Math.Cos(radians), Math.Sin(radians));
    public double Angle => Math.Atan2(Y, X);
    public static double Distance(Vec a, Vec b) => (a - b).Length;
    public static Vec Lerp(Vec a, Vec b, double t) => a + (b - a) * t;

    // The derived properties are Vecs too, so the record's own ToString would recurse forever.
    public override string ToString() => $"({X:0.##}, {Y:0.##})";
}
