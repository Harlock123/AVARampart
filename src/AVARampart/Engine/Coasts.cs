using AVARampart.Models;

namespace AVARampart.Engine;

/// <summary>
/// A battlefield: land and sea on the grid, and the keeps standing on the land. Each keep is 2×2 tiles, and every keep
/// has a 12×12 square of land around it, so the starting ring of walls (10×10) always fits with room to spare.
/// </summary>
public sealed class Coast
{
    /// <summary>How far the starting ring sits from a keep: the keep's 2×2 plus three tiles each side inside it.</summary>
    public const int RingGap = 3;
    /// <summary>Land needed around a keep: the ring and one more tile beyond it, for going round a crater.</summary>
    public const int Clearance = RingGap + 2;
    public const int MaxKeeps = 7;

    public string Name { get; }
    public string Blurb { get; }
    public bool[,] Land { get; } = new bool[Field.Columns, Field.Rows];
    /// <summary>Top-left cells of the keeps.</summary>
    public IReadOnlyList<Cell> Keeps { get; }
    /// <summary>For sea: tiles to the nearest land (1 next to the shore). For land: tiles to the nearest sea.</summary>
    public int[,] Shore { get; } = new int[Field.Columns, Field.Rows];
    /// <summary>Sea tiles on the edge of the map, well away from land, where ships sail in.</summary>
    public IReadOnlyList<Cell> SeaGates { get; }

    private Coast(string name, string blurb, Func<double, double, bool> land, int seed)
    {
        Name = name;
        Blurb = blurb;
        for (int y = 0; y < Field.Rows; y++)
            for (int x = 0; x < Field.Columns; x++)
                Land[x, y] = land(x + 0.5, y + 0.5);
        MeasureShore();
        Keeps = PlaceKeeps(seed);
        var gates = new List<Cell>();
        for (int x = 0; x < Field.Columns; x++) { Gate(gates, new Cell(x, 0)); Gate(gates, new Cell(x, Field.Rows - 1)); }
        for (int y = 1; y < Field.Rows - 1; y++) { Gate(gates, new Cell(0, y)); Gate(gates, new Cell(Field.Columns - 1, y)); }
        SeaGates = gates;
    }

    private void Gate(List<Cell> gates, Cell c)
    {
        if (!Land[c.X, c.Y] && Shore[c.X, c.Y] >= 4) gates.Add(c);
    }

    public bool IsLand(Cell c) => Field.Inside(c) && Land[c.X, c.Y];
    public bool IsSea(Cell c) => Field.Inside(c) && !Land[c.X, c.Y];

    /// <summary>The four cells of the keep whose top-left is <paramref name="keep"/>.</summary>
    public static IEnumerable<Cell> KeepCells(Cell keep)
    {
        yield return keep;
        yield return keep + new Cell(1, 0);
        yield return keep + new Cell(0, 1);
        yield return keep + new Cell(1, 1);
    }

    /// <summary>
    /// The square ring of walls <paramref name="gap"/> tiles out from a keep, in order round it: the starting walls when
    /// it is chosen as home, and the line the computer player repairs.
    /// </summary>
    public static List<Cell> Ring(Cell keep, int gap = RingGap)
    {
        int x0 = keep.X - gap - 1, y0 = keep.Y - gap - 1, x1 = keep.X + 2 + gap, y1 = keep.Y + 2 + gap;
        var ring = new List<Cell>();
        for (int x = x0; x < x1; x++) ring.Add(new Cell(x, y0));
        for (int y = y0; y < y1; y++) ring.Add(new Cell(x1, y));
        for (int x = x1; x > x0; x--) ring.Add(new Cell(x, y1));
        for (int y = y1; y > y0; y--) ring.Add(new Cell(x0, y));
        return ring;
    }

    private void MeasureShore()
    {
        // Two breadth-first searches at once: sea from the land, land from the sea.
        var queue = new Queue<Cell>();
        for (int y = 0; y < Field.Rows; y++)
            for (int x = 0; x < Field.Columns; x++)
            {
                Shore[x, y] = int.MaxValue;
                var c = new Cell(x, y);
                if (c.Neighbours().Any(n => Field.Inside(n) && Land[n.X, n.Y] != Land[x, y]))
                {
                    Shore[x, y] = 1;
                    queue.Enqueue(c);
                }
            }
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            foreach (var n in c.Neighbours())
            {
                if (!Field.Inside(n) || Land[n.X, n.Y] != Land[c.X, c.Y] || Shore[n.X, n.Y] <= Shore[c.X, c.Y] + 1) continue;
                Shore[n.X, n.Y] = Shore[c.X, c.Y] + 1;
                queue.Enqueue(n);
            }
        }
        for (int y = 0; y < Field.Rows; y++)
            for (int x = 0; x < Field.Columns; x++)
                if (Shore[x, y] == int.MaxValue) Shore[x, y] = 99;
    }

    /// <summary>Spreads the keeps over the land: each with its clearance of land, and well apart from the others.</summary>
    private List<Cell> PlaceKeeps(int seed)
    {
        var rng = new Random(seed);
        var spots = new List<Cell>();
        for (int y = Clearance; y + 2 + Clearance <= Field.Rows; y++)
            for (int x = Clearance; x + 2 + Clearance <= Field.Columns; x++)
                if (Clear(new Cell(x, y))) spots.Add(new Cell(x, y));
        // Shuffled, so the keeps spread rather than packing from the top-left corner.
        for (int i = spots.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (spots[i], spots[j]) = (spots[j], spots[i]);
        }
        var keeps = new List<Cell>();
        foreach (var s in spots)
        {
            if (keeps.Count == MaxKeeps) break;
            if (keeps.All(k => Vec.Distance(k.Center, s.Center) >= 11)) keeps.Add(s);
        }
        keeps.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        return keeps;
    }

    private bool Clear(Cell keep)
    {
        for (int y = keep.Y - Clearance; y < keep.Y + 2 + Clearance; y++)
            for (int x = keep.X - Clearance; x < keep.X + 2 + Clearance; x++)
                if (!IsLand(new Cell(x, y))) return false;
        return true;
    }

    // ----- the three coasts ----------------------------------------------------------------------

    public static readonly IReadOnlyList<Coast> All =
    [
        new("ROCKY BAY", "THE SEA TO THE WEST, A ROCK OFFSHORE", (x, y) =>
        {
            double coast = 21 + 5 * Math.Sin(y * 0.21) + 2.5 * Math.Sin(y * 0.63 + 1.3);
            bool rock = Math.Pow((x - 8) / 3.2, 2) + Math.Pow((y - 11) / 2.4, 2) < 1;
            return x > coast || rock;
        }, 7),
        new("THE NARROWS", "A STRAIT BETWEEN TWO SHORES", (x, y) =>
        {
            double mid = 30 + 4 * Math.Sin(y * 0.17 + 0.4);
            double half = 5.5 + 1.6 * Math.Sin(y * 0.39 + 2);
            return Math.Abs(x - mid) > half;
        }, 11),
        new("LONE ISLE", "AN ISLAND, WITH SEA ALL ROUND", (x, y) =>
        {
            double dx = (x - 30) / 26.5, dy = (y - 20) / 17.0;
            double a = Math.Atan2(dy, dx);
            return dx * dx + dy * dy < 1 + 0.13 * Math.Sin(3 * a + 0.5) + 0.07 * Math.Sin(5 * a + 1);
        }, 5),
    ];
}
