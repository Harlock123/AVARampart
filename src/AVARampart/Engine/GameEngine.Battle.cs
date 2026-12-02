using AVARampart.Models;

namespace AVARampart.Engine;

public sealed partial class GameEngine
{
    /// <summary>Ships come within this many tiles of the home keep when they can: their aim worsens with distance.</summary>
    public const double ApproachRange = 16;
    public const double EnemyBallSpeed = 8;
    public const int FleetSunkBonus = 250;

    // Distance fields the raiders march by: to the nearest keep, and (when walls bar the way) to the nearest wall.
    private int[,] _toKeep = new int[Field.Columns, Field.Rows];
    private int[,] _toWall = new int[Field.Columns, Field.Rows];
    private bool _fieldsDirty = true;
    private bool _fleetSunk;

    private void StartBattle()
    {
        SetPhase(Phase.Battle, BattleSeconds);
        Aim = Cursor.Center;
        _fleetSunk = false;
        foreach (var s in Ships) s.FireTimer = 1.5 + _rng.NextDouble() * 2;
        foreach (var kind in Fleet.For(Round))
        {
            if (Ships.Count(s => !s.Sunk) >= Fleet.MaxShips || Coast.SeaGates.Count == 0) break;
            var gate = Coast.SeaGates[_rng.Next(Coast.SeaGates.Count)];
            AddShip(kind, gate.Center + new Vec(_rng.NextDouble() - 0.5, _rng.NextDouble() - 0.5) * 0.5);
        }
        foreach (var c in Cannons) c.Reload = 0;
        SetBanner("BATTLE!", "FIRE ON THE FLEET");
        Play(Sfx.BattleStart);
    }

    private void RunBattle(double dt)
    {
        bool firing = PhaseLeft > 0;
        foreach (var c in Cannons) c.Reload -= dt;
        foreach (var s in Ships.Where(s => !s.Sunk).ToList())
        {
            SailShip(s, dt);
            s.Hit = Math.Max(0, s.Hit - dt);
            if (!firing) continue;
            s.FireTimer -= dt;
            if (s.FireTimer <= 0)
            {
                EnemyFire(s);
                s.FireTimer = Fleet.FireEvery(s.Kind, Round) + _rng.NextDouble() * 1.5;
            }
        }
        SinkShips(dt);
        if (firing)
        {
            if (_fieldsDirty) MapFields();
            foreach (var r in Raiders) MarchRaider(r, dt);
        }
        foreach (var b in Balls) b.Age += dt;
        foreach (var b in Balls.Where(b => b.Landed).ToList())
        {
            Balls.Remove(b);
            Land(b);
        }
        Raiders.RemoveAll(r => r.Dead);

        if (firing && !_fleetSunk && PhaseLeft > 3 && Ships.All(s => s.Sunk) && Raiders.Count == 0)
        {
            _fleetSunk = true;
            int bonus = FleetSunkBonus * Round;
            AddScore(bonus);
            PhaseLeft = 3;
            SetBanner("THE FLEET IS SUNK", $"+{bonus}");
            Play(Sfx.FleetSunk);
        }
        if (PhaseLeft <= 0 && Balls.Count == 0) StartRepair();
    }

    private void SinkShips(double dt)
    {
        foreach (var s in Ships.Where(s => s.Sunk)) s.Sinking += dt / 1.6;
        Ships.RemoveAll(s => s.Sunk && s.Sinking >= 1);
    }

    // ----- ships ---------------------------------------------------------------------------------

    private void SailShip(Ship s, double dt)
    {
        if (s.Anchored)
        {
            s.Velocity = new Vec(0, 0);
            return;
        }
        if (s.Goal is not { } goal || Vec.Distance(s.Pos, goal) < 0.35)
        {
            if (s.Goal is not null && s.Kind == ShipKind.Barge && s.Raiders > 0) Unload(s);
            s.Goal = ChooseGoal(s);
            if (s.Goal is null)
            {
                s.Velocity = new Vec(0, 0);
                return;
            }
            goal = s.Goal.Value;
        }
        // Turn toward the goal, a little at a time, and sail on the way it faces.
        double want = (goal - s.Pos).Angle;
        double turn = Math.IEEERemainder(want - s.Heading, 2 * Math.PI);
        double maxTurn = 2.2 * dt;
        s.Heading += Math.Clamp(turn, -maxTurn, maxTurn);
        double speed = s.Spec.Speed * (Math.Abs(turn) > 1.2 ? 0.4 : 1);
        var v = Vec.FromAngle(s.Heading) * speed;
        var next = s.Pos + v * dt;
        if (!Coast.IsSea(Cell.At(next)))
        {
            // About to run aground: stop, and pick somewhere else to go.
            s.Velocity = new Vec(0, 0);
            s.Heading = want;
            s.Goal = Coast.IsSea(Cell.At(s.Pos + Vec.FromAngle(want) * 0.5)) ? s.Goal : null;
            return;
        }
        s.Velocity = v;
        s.Pos = next;
    }

    /// <summary>
    /// Where a ship heads next: a barge with raiders aboard makes for the shore nearest the home keep; everyone else
    /// for open water within gun range of the walls, in a straight line over sea.
    /// </summary>
    private Vec? ChooseGoal(Ship s)
    {
        var home = Home?.Center ?? new Vec(Field.Columns / 2.0, Field.Rows / 2.0);
        if (s.Kind == ShipKind.Barge && s.Raiders > 0)
        {
            var landing = new List<(Cell C, double D)>();
            for (int y = 0; y < Field.Rows; y++)
                for (int x = 0; x < Field.Columns; x++)
                {
                    var c = new Cell(x, y);
                    if (Coast.Land[x, y] || Coast.Shore[x, y] != 1 || !c.Neighbours().Any(Free)) continue;
                    landing.Add((c, Vec.Distance(c.Center, home) + _rng.NextDouble() * 4));
                }
            foreach (var (c, _) in landing.OrderBy(l => l.D).Take(40))
                if (ClearWater(s.Pos, c.Center)) return c.Center;
        }
        Vec? fallback = null;
        for (int i = 0; i < 60; i++)
        {
            var c = new Cell(_rng.Next(1, Field.Columns - 1), _rng.Next(1, Field.Rows - 1));
            if (Coast.Land[c.X, c.Y] || Coast.Shore[c.X, c.Y] is < 2 or > 8) continue;
            var p = c.Center + new Vec(_rng.NextDouble() - 0.5, _rng.NextDouble() - 0.5) * 0.6;
            if (!ClearWater(s.Pos, p)) continue;
            if (Vec.Distance(p, home) < ApproachRange) return p;
            fallback ??= p;
        }
        return fallback;
    }

    /// <summary>Whether a straight line between two points stays on the sea.</summary>
    public bool ClearWater(Vec a, Vec b)
    {
        double d = Vec.Distance(a, b);
        int n = Math.Max(1, (int)(d / 0.3));
        for (int i = 1; i <= n; i++)
            if (!Coast.IsSea(Cell.At(Vec.Lerp(a, b, (double)i / n)))) return false;
        return true;
    }

    /// <summary>How far a ship's shot may stray from its mark, in tiles: more the further it has to fly.</summary>
    public static double Scatter(double distance) => 0.25 + Math.Max(0, distance - 8) * 0.05;

    /// <summary>A ship fires at the walls and cannons, nearer ones more often: one shot, or a galleon's pair.</summary>
    private void EnemyFire(Ship s)
    {
        var targets = new List<Cell>();
        var weights = new List<double>();
        for (int y = 0; y < Field.Rows; y++)
            for (int x = 0; x < Field.Columns; x++)
            {
                var c = new Cell(x, y);
                if (!Walls[x, y] && CannonAt(c) is null) continue;
                targets.Add(c);
                weights.Add(1 / (1 + Math.Pow(Vec.Distance(c.Center, s.Pos) / 12, 2)));
            }
        if (targets.Count == 0) return;
        double roll = _rng.NextDouble() * weights.Sum();
        int pick = 0;
        while (pick < targets.Count - 1 && (roll -= weights[pick]) > 0) pick++;
        var first = targets[pick];
        double scatter = Scatter(Vec.Distance(first.Center, s.Pos));
        for (int i = 0; i < s.Spec.Volley; i++)
        {
            var aim = i == 0 ? first : first + new Cell(_rng.Next(-1, 2), _rng.Next(-1, 2));
            var to = aim.Center + Vec.FromAngle(_rng.NextDouble() * Math.PI * 2) * (scatter * Math.Sqrt(_rng.NextDouble()));
            to = new Vec(Math.Clamp(to.X, 0, Field.Columns - 0.01), Math.Clamp(to.Y, 0, Field.Rows - 0.01));
            var from = s.Pos + Vec.FromAngle(s.Heading + Math.PI / 2 * (i == 0 ? 1 : -1)) * 0.3;
            Balls.Add(new Ball { From = from, To = to, Duration = Vec.Distance(from, to) / EnemyBallSpeed + 0.4 + i * 0.15, Enemy = true });
        }
        Play(Sfx.EnemyFire);
    }

    private void Unload(Ship barge)
    {
        var shore = Cell.At(barge.Pos);
        var spots = new List<Cell>();
        foreach (var c in shore.Around().Concat(shore.Around().SelectMany(a => a.Neighbours())).Distinct())
            if (Free(c) && !spots.Contains(c)) spots.Add(c);
        spots.Sort((a, b) => Vec.Distance(a.Center, barge.Pos).CompareTo(Vec.Distance(b.Center, barge.Pos)));
        int landed = 0;
        foreach (var c in spots)
        {
            if (landed == barge.Raiders) break;
            AddRaider(c);
            landed++;
        }
        if (landed == 0) return;
        barge.Raiders = 0;
        Effects.Add(new Effect { Kind = EffectKind.Popup, Pos = barge.Pos, Life = 1.2, Text = "RAIDERS!", Color = 0xFFFF6A4A });
        Play(Sfx.RaiderLand);
    }

    // ----- cannonballs landing -------------------------------------------------------------------

    private void Land(Ball b)
    {
        var cell = Cell.At(b.To);
        if (!b.Enemy)
        {
            var ship = Ships.Where(s => !s.Sunk && Vec.Distance(s.Pos, b.To) <= s.Spec.Radius + 0.45)
                .OrderBy(s => Vec.Distance(s.Pos, b.To)).FirstOrDefault();
            bool slew = false;
            foreach (var r in Raiders.Where(r => !r.Dead && Vec.Distance(r.Pos, b.To) <= 0.9))
            {
                r.Dead = true;
                slew = true;
                RaidersSlain++;
                AddScore(75);
                Effects.Add(new Effect { Kind = EffectKind.Popup, Pos = r.Pos, Life = 0.8, Text = "75", Color = 0xFFFFD84A });
            }
            if (slew)
            {
                _fieldsDirty = true;
                Play(Sfx.RaiderDie);
            }
            if (ship is not null)
            {
                Effects.Add(new Effect { Kind = EffectKind.Blast, Pos = b.To, Life = 0.5 });
                HitShip(ship);
            }
            else if (Coast.IsSea(cell))
            {
                Effects.Add(new Effect { Kind = EffectKind.Splash, Pos = b.To, Life = 0.6 });
                if (!slew) Play(Sfx.Splash);
            }
            else
            {
                Effects.Add(new Effect { Kind = EffectKind.Dust, Pos = b.To, Life = 0.5 });
                if (!slew) Play(Sfx.Thud);
            }
            return;
        }

        // A ship's shot: it breaks a wall, damages a cannon, or scorches the ground.
        foreach (var r in Raiders.Where(r => r.Cell == cell)) r.Dead = true;
        if (!Coast.IsLand(cell))
        {
            Effects.Add(new Effect { Kind = EffectKind.Splash, Pos = b.To, Life = 0.6, Size = 0.8 });
            return;
        }
        if (Walls[cell.X, cell.Y])
        {
            BreakWall(cell);
            Play(Sfx.WallHit);
        }
        else if (CannonAt(cell) is { } cannon)
        {
            cannon.Health--;
            Effects.Add(new Effect { Kind = EffectKind.Blast, Pos = b.To, Life = 0.4, Size = 0.8 });
            if (cannon.Health <= 0)
            {
                Cannons.Remove(cannon);
                foreach (var c in cannon.Cells) Craters[c.X, c.Y] = true;
                _fieldsDirty = true;
                Effects.Add(new Effect { Kind = EffectKind.Blast, Pos = cannon.Center, Life = 0.8, Size = 1.6 });
                Play(Sfx.CannonLost);
            }
            else Play(Sfx.WallHit);
        }
        else if (KeepAt(cell) is not null)
        {
            Effects.Add(new Effect { Kind = EffectKind.Dust, Pos = b.To, Life = 0.5 });
        }
        else
        {
            Craters[cell.X, cell.Y] = true;
            Effects.Add(new Effect { Kind = EffectKind.Smoke, Pos = b.To, Life = 0.9 });
            Play(Sfx.Thud);
        }
    }

    private void HitShip(Ship s)
    {
        s.Health--;
        s.Hit = 0.3;
        if (!s.Sunk)
        {
            Play(Sfx.ShipHit);
            return;
        }
        s.Raiders = 0;
        s.Velocity = new Vec(0, 0);
        ShipsSunk++;
        int points = s.Spec.Points + 10 * (Round - 1);
        AddScore(points);
        Effects.Add(new Effect { Kind = EffectKind.Popup, Pos = s.Pos, Life = 1, Text = points.ToString(), Color = 0xFFFFD84A });
        Effects.Add(new Effect { Kind = EffectKind.Splash, Pos = s.Pos, Life = 1.2, Size = 1.8 });
        Play(Sfx.Sink);
    }

    // ----- raiders -------------------------------------------------------------------------------

    private bool RaiderCanStand(Cell c) =>
        Coast.IsLand(c) && !Walls[c.X, c.Y] && KeepAt(c) is null && CannonAt(c) is null;

    /// <summary>Distances over open land: to the tiles beside a keep, and to the tiles beside a wall.</summary>
    private void MapFields()
    {
        _fieldsDirty = false;
        // They march on the keeps the player holds: home and any walled in (any keep at all if there are none).
        var held = Keeps.Where(k => k.Home || k.Enclosed).ToList();
        if (held.Count == 0) held = Keeps;
        Flood(_toKeep, c => c.Neighbours().Any(n => held.Any(k => k.Covers(n))));
        Flood(_toWall, c => c.Neighbours().Any(IsWall));
    }

    private void Flood(int[,] field, Func<Cell, bool> goal)
    {
        var queue = new Queue<Cell>();
        for (int y = 0; y < Field.Rows; y++)
            for (int x = 0; x < Field.Columns; x++)
            {
                var c = new Cell(x, y);
                field[x, y] = int.MaxValue;
                if (RaiderCanStand(c) && goal(c))
                {
                    field[x, y] = 0;
                    queue.Enqueue(c);
                }
            }
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            foreach (var n in c.Neighbours())
            {
                if (!RaiderCanStand(n) || field[n.X, n.Y] <= field[c.X, c.Y] + 1) continue;
                field[n.X, n.Y] = field[c.X, c.Y] + 1;
                queue.Enqueue(n);
            }
        }
    }

    /// <summary>
    /// A raider marches on the nearest keep the player holds. When walls bar every way there, it goes to the nearest wall and hacks it
    /// down, a stone every few seconds.
    /// </summary>
    private void MarchRaider(Raider r, double dt)
    {
        if (r.Dead) return;
        if (r.Next is { } next)
        {
            var to = next.Center;
            var d = to - r.Pos;
            double step = Raider.Speed * dt;
            r.Step += dt;
            if (d.Length <= step)
            {
                r.Pos = to;
                r.Cell = next;
                r.Next = null;
            }
            else r.Pos += d.Normalized * step;
            return;
        }
        var c = r.Cell;
        var field = _toKeep[c.X, c.Y] != int.MaxValue ? _toKeep : _toWall;
        if (field[c.X, c.Y] == int.MaxValue) return;
        if (field[c.X, c.Y] == 0)
        {
            if (field == _toKeep) return;
            // At a wall: hack at it.
            r.Hack += dt;
            if (r.Hack >= Raider.HackSeconds)
            {
                r.Hack = 0;
                var home = Home?.Center ?? r.Pos;
                var wall = c.Neighbours().Where(IsWall).OrderBy(w => Vec.Distance(w.Center, home)).First();
                BreakWall(wall);
                Play(Sfx.Hack);
            }
            return;
        }
        r.Hack = 0;
        Cell? best = null;
        foreach (var n in c.Neighbours())
        {
            if (!Field.Inside(n) || field[n.X, n.Y] >= field[c.X, c.Y]) continue;
            if (Raiders.Any(o => o != r && (o.Cell == n || o.Next == n))) continue;
            if (best is null || field[n.X, n.Y] < field[best.Value.X, best.Value.Y]) best = n;
        }
        r.Next = best;
    }
}
