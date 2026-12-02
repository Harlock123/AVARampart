using AVARampart.Models;

namespace AVARampart.Engine;

/// <summary>
/// The computer player, for the demonstration, the tests' long games and the balance probe. It chooses the keep
/// furthest from the sea, sets its cannons inside its walls clear of them, fires at raiders near the walls, then at
/// barges still carrying raiders, then at the nearest ships, leading them. It repairs its ring, building round any tile
/// that can't be built on, and sets a piece that fits no gap down out of the way so the next one comes.
/// </summary>
public sealed class AttractPilot(int seed)
{
    private readonly Random _rng = new(seed);
    private double _wait;

    /// <summary>Seconds between its moves (a person needs a moment too).</summary>
    public double Pace { get; init; } = 0.35;
    /// <summary>How far its shots stray, in tiles: 0 for perfect aim.</summary>
    public double Spread { get; init; }

    public void Act(GameEngine g, double dt)
    {
        if (!g.InGame) return;
        _wait -= dt;
        switch (g.Phase)
        {
            case Phase.ChooseKeep:
                if (_wait > 0) return;
                g.ChooseKeep(BestKeep(g));
                _wait = Pace;
                break;
            case Phase.Cannons:
                if (_wait > 0 || g.CannonsToPlace == 0) return;
                if (BestCannonSpot(g) is { } spot)
                {
                    g.Cursor = spot;
                    g.PlaceCannon(spot);
                }
                _wait = Pace;
                break;
            case Phase.Battle:
                Battle(g);
                break;
            case Phase.Repair:
                if (_wait > 0) return;
                Repair(g);
                _wait = Pace;
                break;
        }
    }

    /// <summary>The keep with the most land between it and the sea.</summary>
    public static Keep BestKeep(GameEngine g) =>
        g.Keeps.OrderByDescending(k => k.Cells.Min(c => g.Coast.Shore[c.X, c.Y])).ThenBy(k => k.Cell.X).First();

    /// <summary>A place for a cannon: as far from the walls as it can be, so the ships hit walls rather than guns.</summary>
    public static Cell? BestCannonSpot(GameEngine g)
    {
        Cell? best = null;
        double bestScore = double.MinValue;
        var home = g.Home?.Center ?? new Vec(Field.Columns / 2.0, Field.Rows / 2.0);
        for (int y = 0; y < Field.Rows - 1; y++)
            for (int x = 0; x < Field.Columns - 1; x++)
            {
                var c = new Cell(x, y);
                if (!g.CanPlaceCannon(c)) continue;
                // Keep a lane of open ground inside the walls, for patching and going round.
                if (Coast.KeepCells(c).Any(k => k.Around().Any(g.IsWall))) continue;
                double score = -Vec.Distance(new Vec(x + 1, y + 1), home) * 0.1;
                if (score > bestScore) { bestScore = score; best = c; }
            }
        return best;
    }

    private void Battle(GameEngine g)
    {
        if (!g.Firing || !g.Cannons.Any(c => c.Ready)) return;
        if (_wait > 0) return;
        var home = g.Home?.Center ?? new Vec(Field.Columns / 2.0, Field.Rows / 2.0);
        // Raiders at the walls first, then barges still carrying raiders, then the nearest ships.
        var raider = g.Raiders.Where(r => !r.Dead).OrderBy(r => Vec.Distance(r.Pos, home)).FirstOrDefault();
        Vec? target = null;
        if (raider is not null && Vec.Distance(raider.Pos, home) < 9 && !g.Balls.Any(b => !b.Enemy && Vec.Distance(b.To, raider.Pos) < 0.9))
            target = raider.Pos;
        if (target is null)
        {
            var ship = g.Ships.Where(s => !s.Sunk && Aimed(g, s) < s.Health)
                .OrderBy(s => s.Kind == ShipKind.Barge && s.Raiders > 0 ? 0 : 1)
                .ThenBy(s => Vec.Distance(s.Pos, home))
                .FirstOrDefault();
            if (ship is not null) target = Lead(g, ship);
        }
        if (target is null && raider is not null) target = raider.Pos;
        if (target is not { } t) return;
        if (Spread > 0) t += new Vec(_rng.NextDouble() - 0.5, _rng.NextDouble() - 0.5) * (2 * Spread);
        g.Aim = t;
        g.Fire(t);
        _wait = Pace * 0.6;
    }

    /// <summary>Balls already in the air that will land on this ship.</summary>
    private static int Aimed(GameEngine g, Ship s) =>
        g.Balls.Count(b => !b.Enemy && Vec.Distance(b.To, s.Pos + s.Velocity * (b.Duration - b.Age)) < s.Spec.Radius + 0.3);

    /// <summary>Where a ship will be when a ball fired now arrives.</summary>
    public static Vec Lead(GameEngine g, Ship s)
    {
        var from = g.Cannons.Where(c => c.Ready).OrderBy(c => Vec.Distance(c.Center, s.Pos)).FirstOrDefault()?.Center ?? s.Pos;
        var at = s.Pos;
        for (int i = 0; i < 3; i++)
            at = s.Pos + s.Velocity * GameEngine.BallTime(from, at);
        return at;
    }

    // ----- repairing -----------------------------------------------------------------------------

    /// <summary>
    /// The wall line to hold round the home keep: its starting ring, going round any tile that can't be built on, or
    /// the ring one tile further out if that needs less building.
    /// </summary>
    public static HashSet<Cell>? Plan(GameEngine g)
    {
        if (g.Home is not { } home) return null;
        HashSet<Cell>? best = null;
        int bestMissing = int.MaxValue;
        foreach (int gap in new[] { Coast.RingGap, Coast.RingGap + 1, Coast.RingGap - 1 })
        {
            var plan = Detour(g, home, gap);
            if (plan is null) continue;
            int missing = plan.Count(c => !g.IsWall(c));
            if (missing < bestMissing) { best = plan; bestMissing = missing; }
        }
        return best;
    }

    /// <summary>
    /// A tile the line can use: a wall already, or free ground with free ground beside it, since a gap boxed in on
    /// every side takes a single stone, which may not come in time.
    /// </summary>
    private static bool Usable(GameEngine g, Cell c) => g.IsWall(c) || (g.Free(c) && c.Neighbours().Any(g.Free));

    private static HashSet<Cell>? Detour(GameEngine g, Keep home, int gap)
    {
        var ring = Coast.Ring(home.Cell, gap);
        int x0 = home.Cell.X - gap - 1, y0 = home.Cell.Y - gap - 1, x1 = home.Cell.X + 2 + gap, y1 = home.Cell.Y + 2 + gap;
        var plan = new HashSet<Cell>();
        foreach (var c in ring)
        {
            if (Usable(g, c)) { plan.Add(c); continue; }
            bool corner = (c.X == x0 || c.X == x1) && (c.Y == y0 || c.Y == y1);
            if (corner)
            {
                // A corner: one tile just inside it meets both sides at their corners; or the two tiles outside it.
                var dx = new Cell(c.X == x0 ? -1 : 1, 0);
                var dy = new Cell(0, c.Y == y0 ? -1 : 1);
                var inner = c - dx - dy;
                if (Usable(g, inner) && KeepFree(home, inner)) { plan.Add(inner); continue; }
                if (Usable(g, c + dx) && Usable(g, c + dy)) { plan.Add(c + dx); plan.Add(c + dy); continue; }
                return null;
            }
            // Out from the ring: the side it is on.
            var n = c.Y == y0 ? new Cell(0, -1) : c.Y == y1 ? new Cell(0, 1) : c.X == x0 ? new Cell(-1, 0) : new Cell(1, 0);
            var t = new Cell(n.Y, n.X);
            // One tile out (or in) is enough: the ring's neighbours meet it at the corners.
            if (Usable(g, c + n)) { plan.Add(c + n); continue; }
            var @in = c - n;
            if (Usable(g, @in) && KeepFree(home, @in)) { plan.Add(@in); continue; }
            // Two out, with the tiles that join it back to the ring.
            var far = new[] { c + n + n, c + n - t, c + n + t };
            if (far.All(f => Usable(g, f))) { plan.UnionWith(far); continue; }
            return null;
        }
        return plan;
    }

    private static bool KeepFree(Keep home, Cell c) => !home.Covers(c);

    private void Repair(GameEngine g)
    {
        if (g.Piece is null || g.PhaseLeft <= 0) return;
        var plan = Plan(g);
        if (plan is null || g.Home is not { } home) return;
        var missing = plan.Where(c => !g.IsWall(c)).ToHashSet();
        if (missing.Count == 0) return;
        int gapOut = Math.Max(Math.Abs(plan.Max(c => c.X) - home.Cell.X), Math.Abs(plan.Min(c => c.X) - home.Cell.X)) + 3;
        var piece = g.Piece;
        Cell? bestAt = null;
        int bestTurn = 0;
        int bestScore = 0;
        for (int turn = 0; turn < 4; turn++)
        {
            for (int y = home.Cell.Y - gapOut; y <= home.Cell.Y + gapOut + 1; y++)
                for (int x = home.Cell.X - gapOut; x <= home.Cell.X + gapOut + 1; x++)
                {
                    var at = new Cell(x, y);
                    if (!g.CanPlacePiece(at, piece)) continue;
                    int score = 0;
                    foreach (var c in piece.At(at))
                    {
                        if (missing.Contains(c)) score += 20;
                        else if (Inside(plan, c)) score -= 3;
                        else score -= 1;
                    }
                    if (score > bestScore) { bestScore = score; bestAt = at; bestTurn = turn; }
                }
            piece = piece.Turned();
        }
        if (bestAt is null) (bestAt, bestTurn) = OutOfTheWay(g, plan, gapOut);
        if (bestAt is not { } spot) return;
        for (int i = 0; i < bestTurn; i++) g.Rotate();
        g.Cursor = spot;
        g.PlacePiece(spot);
    }

    /// <summary>
    /// When the piece in hand can't close a gap, it is set down out of the way (well clear of the line), so the next
    /// piece comes: the nearest such place to the line.
    /// </summary>
    private static (Cell?, int) OutOfTheWay(GameEngine g, HashSet<Cell> plan, int gapOut)
    {
        int minX = plan.Min(p => p.X) - 3, maxX = plan.Max(p => p.X) + 3, minY = plan.Min(p => p.Y) - 3, maxY = plan.Max(p => p.Y) + 3;
        var home = g.Home!.Center;
        Cell? best = null;
        int bestTurn = 0;
        double bestD = double.MaxValue;
        var piece = g.Piece!;
        for (int turn = 0; turn < 4; turn++, piece = piece.Turned())
            for (int y = minY - 6; y <= maxY + 6; y++)
                for (int x = minX - 6; x <= maxX + 6; x++)
                {
                    var at = new Cell(x, y);
                    if (!g.CanPlacePiece(at, piece)) continue;
                    var cells = piece.At(at).ToList();
                    if (cells.Any(c => c.X >= minX && c.X <= maxX && c.Y >= minY && c.Y <= maxY)) continue;
                    double d = cells.Min(c => Vec.Distance(c.Center, home));
                    if (d < bestD) { bestD = d; best = at; bestTurn = turn; }
                }
        _ = gapOut;
        return (best, bestTurn);
    }

    private static bool Inside(HashSet<Cell> plan, Cell c)
    {
        int minX = plan.Min(p => p.X), maxX = plan.Max(p => p.X), minY = plan.Min(p => p.Y), maxY = plan.Max(p => p.Y);
        return c.X > minX && c.X < maxX && c.Y > minY && c.Y < maxY;
    }
}
