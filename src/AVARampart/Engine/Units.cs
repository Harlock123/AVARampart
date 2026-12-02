using AVARampart.Models;

namespace AVARampart.Engine;

/// <summary>A piece of wall to place while repairing: a few cells, which can be turned a quarter at a time.</summary>
public sealed record Piece(string Name, IReadOnlyList<Cell> Cells)
{
    public int Width => Cells.Max(c => c.X) + 1;
    public int Height => Cells.Max(c => c.Y) + 1;

    /// <summary>The piece turned a quarter clockwise, moved back to start at (0, 0).</summary>
    public Piece Turned()
    {
        var turned = Cells.Select(c => new Cell(-c.Y, c.X)).ToList();
        int mx = turned.Min(c => c.X), my = turned.Min(c => c.Y);
        return this with { Cells = turned.Select(c => new Cell(c.X - mx, c.Y - my)).OrderBy(c => c.Y).ThenBy(c => c.X).ToList() };
    }

    /// <summary>Where its cells land when it is held over <paramref name="at"/> (the cursor sits at its middle).</summary>
    public IEnumerable<Cell> At(Cell at)
    {
        var o = new Cell(at.X - (Width - 1) / 2, at.Y - (Height - 1) / 2);
        return Cells.Select(c => c + o);
    }

    private static Piece P(string name, params (int X, int Y)[] cells) => new(name, cells.Select(c => new Cell(c.X, c.Y)).ToList());

    /// <summary>The pieces, with how often each turns up.</summary>
    public static readonly IReadOnlyList<(Piece Piece, int Weight)> All =
    [
        (P("STONE", (0, 0)), 2),
        (P("PAIR", (0, 0), (1, 0)), 3),
        (P("BAR", (0, 0), (1, 0), (2, 0)), 3),
        (P("ELBOW", (0, 0), (1, 0), (0, 1)), 3),
        (P("ANGLE", (0, 0), (0, 1), (0, 2), (1, 2)), 2),
        (P("HOOK", (1, 0), (1, 1), (1, 2), (0, 2)), 2),
        (P("TEE", (0, 0), (1, 0), (2, 0), (1, 1)), 2),
        (P("STEP", (1, 0), (2, 0), (0, 1), (1, 1)), 1),
        (P("STAIR", (0, 0), (1, 0), (1, 1), (2, 1)), 1),
        (P("BLOCK", (0, 0), (1, 0), (0, 1), (1, 1)), 1),
        (P("CUP", (0, 0), (2, 0), (0, 1), (1, 1), (2, 1)), 1),
        (P("CROSS", (1, 0), (0, 1), (1, 1), (2, 1), (1, 2)), 1),
        (P("CORNER", (0, 0), (0, 1), (0, 2), (1, 2), (2, 2)), 2),
    ];

    public static Piece Random(Random rng)
    {
        int total = All.Sum(p => p.Weight);
        int roll = rng.Next(total);
        foreach (var (piece, weight) in All)
        {
            if (roll < weight) return piece;
            roll -= weight;
        }
        return All[0].Piece;
    }
}

/// <summary>A keep standing on the coast; one of them is the player's home.</summary>
public sealed class Keep
{
    public Cell Cell { get; init; }
    public bool Home { get; set; }
    /// <summary>Walled in at the last count.</summary>
    public bool Enclosed { get; set; }
    public Vec Center => new(Cell.X + 1, Cell.Y + 1);
    public IEnumerable<Cell> Cells => Coast.KeepCells(Cell);
    public bool Covers(Cell c) => c.X >= Cell.X && c.Y >= Cell.Y && c.X < Cell.X + 2 && c.Y < Cell.Y + 2;
}

/// <summary>A cannon: 2×2 tiles, set down inside the walls. It fires only if it was walled in at the last count.</summary>
public sealed class Cannon
{
    public const int Toughness = 3;
    public const double ReloadSeconds = 2.0;

    public Cell Cell { get; init; }
    public int Health { get; set; } = Toughness;
    public double Reload { get; set; }
    public bool Active { get; set; }
    /// <summary>Which way the barrel points (radians), toward the last thing it aimed at.</summary>
    public double Heading { get; set; } = -Math.PI / 2;
    public double Recoil { get; set; }
    public double Flash { get; set; }
    public Vec Center => new(Cell.X + 1, Cell.Y + 1);
    public IEnumerable<Cell> Cells => Coast.KeepCells(Cell);
    public bool Covers(Cell c) => c.X >= Cell.X && c.Y >= Cell.Y && c.X < Cell.X + 2 && c.Y < Cell.Y + 2;
    public bool Ready => Active && Reload <= 0;
}

public enum ShipKind { Cutter, Galleon, Barge }

public sealed record ShipSpec(string Name, int Health, double Speed, double Radius, int Points, int Volley, double FireEvery)
{
    public static readonly IReadOnlyDictionary<ShipKind, ShipSpec> All = new Dictionary<ShipKind, ShipSpec>
    {
        // A quick one-master that fires single shots.
        [ShipKind.Cutter] = new("CUTTER", 1, 2.2, 0.8, 150, 1, 4.5),
        // A slow three-master with a two-gun broadside.
        [ShipKind.Galleon] = new("GALLEON", 3, 1.3, 1.15, 400, 2, 5.5),
        // A flat landing barge that puts raiders ashore, and has one small gun.
        [ShipKind.Barge] = new("BARGE", 2, 1.8, 0.9, 250, 1, 6.5),
    };
}

/// <summary>An enemy ship on the sea.</summary>
public sealed class Ship
{
    public ShipKind Kind { get; init; }
    public ShipSpec Spec => ShipSpec.All[Kind];
    public Vec Pos { get; set; }
    public Vec Velocity { get; set; }
    public double Heading { get; set; }
    public Vec? Goal { get; set; }
    public int Health { get; set; }
    public int MaxHealth { get; init; }
    public double FireTimer { get; set; }
    /// <summary>Raiders still aboard (barges only).</summary>
    public int Raiders { get; set; }
    public double Hit { get; set; }
    /// <summary>Sinking: how far down it has gone (0 to 1); it is gone at 1.</summary>
    public double Sinking { get; set; }
    public bool Sunk => Health <= 0;
    /// <summary>Lies at anchor and doesn't sail (for the tests).</summary>
    public bool Anchored { get; set; }
}

/// <summary>A raider put ashore: it marches for the keeps, gets in the way of building, and hacks at walls it can't pass.</summary>
public sealed class Raider
{
    public const double Speed = 1.2;
    public const double HackSeconds = 4;

    public Cell Cell { get; set; }
    public Vec Pos { get; set; }
    public Cell? Next { get; set; }
    public double Hack { get; set; }
    public double Step { get; set; }
    public bool Dead { get; set; }
}

/// <summary>A cannonball in flight, the player's or a ship's, landing where it was aimed.</summary>
public sealed class Ball
{
    public Vec From { get; init; }
    public Vec To { get; init; }
    public double Duration { get; init; }
    public double Age { get; set; }
    public bool Enemy { get; init; }
    public double T => Math.Clamp(Age / Duration, 0, 1);
    public Vec Pos => Vec.Lerp(From, To, T);
    /// <summary>Height above the ground in tiles, for drawing the arc.</summary>
    public double Height => 4 * Math.Min(3.5, Vec.Distance(From, To) * 0.18) * T * (1 - T);
    public bool Landed => Age >= Duration;
}

public enum EffectKind { Blast, Splash, Rubble, Smoke, Popup, Dust, Enclose }

/// <summary>Something brief to draw: a burst, a splash, a puff, a score.</summary>
public sealed class Effect
{
    public EffectKind Kind { get; init; }
    public Vec Pos { get; init; }
    public double Life { get; init; } = 0.5;
    public double Age { get; set; }
    public double Size { get; init; } = 1;
    public string Text { get; init; } = "";
    public uint Color { get; init; } = 0xFFFFFFFF;
    public double T => Math.Clamp(Age / Life, 0, 1);
    public bool Done => Age >= Life;
}

/// <summary>Who sails in each round.</summary>
public static class Fleet
{
    public const int MaxShips = 14;

    public static IEnumerable<ShipKind> For(int round)
    {
        int cutters = Math.Min(6, 3 + (round - 1) / 3);
        int barges = round >= 2 ? Math.Min(3, 1 + (round - 2) / 3) : 0;
        int galleons = round >= 3 ? Math.Min(4, (round - 1) / 2) : 0;
        for (int i = 0; i < cutters; i++) yield return ShipKind.Cutter;
        for (int i = 0; i < galleons; i++) yield return ShipKind.Galleon;
        for (int i = 0; i < barges; i++) yield return ShipKind.Barge;
    }

    /// <summary>A ship's health in a given round: cutters toughen from round 8, galleons every five rounds.</summary>
    public static int Health(ShipKind kind, int round) => kind switch
    {
        ShipKind.Cutter => round >= 8 ? 2 : 1,
        ShipKind.Galleon => 3 + (round - 1) / 5,
        _ => ShipSpec.All[kind].Health,
    };

    /// <summary>Seconds between a ship's shots: shorter every round.</summary>
    public static double FireEvery(ShipKind kind, int round) =>
        Math.Max(ShipSpec.All[kind].FireEvery * 0.5, ShipSpec.All[kind].FireEvery - 0.15 * (round - 1));
}
