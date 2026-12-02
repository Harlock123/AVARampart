using AVARampart.Engine;
using AVARampart.Models;

namespace AVARampart.Tests;

public sealed class GameplayTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rampart-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private GameEngine NewGame(int coast = 0, int seed = 7)
    {
        var g = new GameEngine(seed, HighScoreTable.Load(_dir)) { Silent = true };
        for (int i = 0; i < coast; i++) g.ChooseCoast(1);
        g.StartGame();
        return g;
    }

    /// <summary>A game with its home keep chosen: the ring up, in the cannon phase.</summary>
    private GameEngine WithHome(int coast = 0, int seed = 7)
    {
        var g = NewGame(coast, seed);
        Assert.True(g.ChooseKeep(AttractPilot.BestKeep(g)));
        return g;
    }

    /// <summary>On to the battle, with the incoming fleet sent away so the test decides who is at sea.</summary>
    private static void ToBattle(GameEngine g, bool clearSea = true)
    {
        g.EndPhase();
        g.Step();
        Assert.Equal(Phase.Battle, g.Phase);
        if (clearSea) g.Ships.Clear();
    }

    private static void ToRepair(GameEngine g)
    {
        ToBattle(g);
        g.EndPhase();
        g.RunPhase();
        Assert.Equal(Phase.Repair, g.Phase);
    }

    /// <summary>A sea tile some way off the shore, near the home keep.</summary>
    private static Vec SeaNearHome(GameEngine g)
    {
        var home = g.Home!.Center;
        Cell best = default;
        double bestD = double.MaxValue;
        for (int y = 0; y < Field.Rows; y++)
            for (int x = 0; x < Field.Columns; x++)
                if (!g.Coast.Land[x, y] && g.Coast.Shore[x, y] >= 3 && Vec.Distance(new Cell(x, y).Center, home) < bestD)
                {
                    bestD = Vec.Distance(new Cell(x, y).Center, home);
                    best = new Cell(x, y);
                }
        return best.Center;
    }

    private static void StepUntil(GameEngine g, Func<bool> done, int maxSteps = 60 * 30)
    {
        for (int i = 0; i < maxSteps && !done(); i++) g.Step();
        Assert.True(done());
    }

    // ----- the coasts ----------------------------------------------------------------------------

    [Fact]
    public void Every_coast_has_keeps_with_room_for_their_walls_and_a_way_in_from_the_sea()
    {
        foreach (var coast in Coast.All)
        {
            Assert.InRange(coast.Keeps.Count, 5, Coast.MaxKeeps);
            foreach (var k in coast.Keeps)
            {
                for (int y = k.Y - Coast.Clearance; y < k.Y + 2 + Coast.Clearance; y++)
                    for (int x = k.X - Coast.Clearance; x < k.X + 2 + Coast.Clearance; x++)
                        Assert.True(coast.IsLand(new Cell(x, y)), $"{coast.Name}: no land at [{x},{y}] near the keep at {k}");
                Assert.All(coast.Keeps.Where(o => o != k), o => Assert.True(Vec.Distance(o.Center, k.Center) >= 11));
            }
            Assert.NotEmpty(coast.SeaGates);
            Assert.All(coast.SeaGates, c => Assert.True(coast.IsSea(c) && (c.X == 0 || c.Y == 0 || c.X == Field.Columns - 1 || c.Y == Field.Rows - 1)));
        }
    }

    // ----- choosing a home and the ring of walls -----------------------------------------------------

    [Fact]
    public void Choosing_a_keep_raises_a_closed_ring_round_it()
    {
        var g = NewGame();
        Assert.Equal(Phase.ChooseKeep, g.Phase);
        var keep = g.Keeps[2];
        Assert.True(g.ChooseKeep(keep));
        Assert.True(keep.Home);
        Assert.True(keep.Enclosed);
        Assert.All(Coast.Ring(keep.Cell), c => Assert.True(g.IsWall(c)));
        Assert.Equal(36, Coast.Ring(keep.Cell).Count);
        Assert.Equal(64, g.TerritoryCount);
        Assert.Equal(Phase.Cannons, g.Phase);
        Assert.Equal(GameEngine.FirstCannons, g.CannonsToPlace);
    }

    [Fact]
    public void Choosing_runs_out_of_time_on_the_keep_nearest_the_cursor()
    {
        var g = NewGame();
        var keep = g.Keeps[^1];
        g.Cursor = keep.Cell + new Cell(1, 0);
        g.Idle((int)(GameEngine.ChooseSeconds * 60) + 2);
        Assert.True(keep.Home);
        Assert.Equal(Phase.Cannons, g.Phase);
    }

    [Fact]
    public void A_gap_opens_the_ring_and_walls_meeting_at_their_corners_close_it()
    {
        var g = WithHome();
        var home = g.Home!;
        var side = Coast.Ring(home.Cell)[4];          // on the top side, away from the corners
        g.SetWall(side, false);
        Assert.False(home.Enclosed);
        Assert.Equal(0, g.TerritoryCount);
        // One tile out from the gap meets the ring's walls at its corners: closed again.
        g.SetWall(side + new Cell(0, -1), true);
        Assert.True(home.Enclosed);
        Assert.True(g.InTerritory(side));
    }

    [Fact]
    public void The_edge_of_the_map_is_not_a_wall()
    {
        var g = WithHome();
        // A wall across Rocky Bay's north-east corner, with the map's edges making up the rest.
        for (int i = 0; i <= 5; i++)
        {
            g.SetWall(new Cell(54, i), true);
            g.SetWall(new Cell(54 + i, 5), true);
        }
        Assert.True(g.Coast.IsLand(new Cell(57, 2)));
        Assert.False(g.InTerritory(new Cell(57, 2)));
    }

    // ----- cannons -------------------------------------------------------------------------------

    [Fact]
    public void Cannons_go_only_on_free_ground_inside_the_walls()
    {
        var g = WithHome();
        var home = g.Home!;
        Assert.False(g.CanPlaceCannon(home.Cell + new Cell(-7, 0)));    // outside the ring
        Assert.False(g.CanPlaceCannon(home.Cell));                       // on the keep
        Assert.False(g.CanPlaceCannon(home.Cell + new Cell(-4, 0)));    // on the ring
        var spot = home.Cell + new Cell(-3, -3);
        Assert.True(g.CanPlaceCannon(spot));
        Assert.True(g.PlaceCannon(spot));
        Assert.False(g.CanPlaceCannon(spot + new Cell(1, 0)));          // overlapping it
        Assert.Equal(GameEngine.FirstCannons - 1, g.CannonsToPlace);
        Assert.True(g.PlaceCannon(home.Cell + new Cell(3, -3)));
        Assert.True(g.PlaceCannon(home.Cell + new Cell(-3, 3)));
        Assert.False(g.PlaceCannon(home.Cell + new Cell(3, 3)));        // none left to place
        Assert.Equal(3, g.Cannons.Count);
        g.Idle(60);
        Assert.Equal(Phase.Battle, g.Phase);
    }

    [Fact]
    public void The_cannon_phase_ends_when_its_time_runs_out()
    {
        var g = WithHome();
        g.Idle((int)(GameEngine.CannonSeconds * 60) + 2);
        Assert.Equal(Phase.Battle, g.Phase);
        Assert.Empty(g.Cannons);
    }

    // ----- wall pieces ---------------------------------------------------------------------------

    [Fact]
    public void Every_piece_holds_together_and_turns_back_to_itself()
    {
        foreach (var (piece, weight) in Piece.All)
        {
            Assert.True(weight > 0);
            Assert.InRange(piece.Cells.Count, 1, 5);
            var cells = piece.Cells.ToHashSet();
            // Joined edge to edge.
            var seen = new HashSet<Cell> { piece.Cells[0] };
            var queue = new Queue<Cell>(seen);
            while (queue.Count > 0)
                foreach (var n in queue.Dequeue().Neighbours())
                    if (cells.Contains(n) && seen.Add(n)) queue.Enqueue(n);
            Assert.Equal(cells.Count, seen.Count);
            var turned = piece;
            for (int i = 0; i < 4; i++) turned = turned.Turned();
            Assert.Equal(cells, turned.Cells.ToHashSet());
            Assert.Equal(piece.Width, piece.Turned().Height);
        }
    }

    [Fact]
    public void A_piece_goes_only_on_free_land()
    {
        var g = WithHome();
        ToRepair(g);
        var stone = Piece.All.First(p => p.Piece.Name == "STONE").Piece;
        g.GivePiece(stone);
        var home = g.Home!;
        var sea = Cell.At(SeaNearHome(g));
        Assert.False(g.CanPlacePiece(sea));
        Assert.False(g.CanPlacePiece(home.Cell));
        Assert.False(g.CanPlacePiece(Coast.Ring(home.Cell)[0]));
        var free = home.Cell + new Cell(-6, 0);
        Assert.True(g.CanPlacePiece(free));
        g.SetCrater(free);
        Assert.False(g.CanPlacePiece(free));
        var other = home.Cell + new Cell(-6, 2);
        g.AddRaider(other);
        Assert.False(g.CanPlacePiece(other));
        Assert.True(g.PlacePiece(home.Cell + new Cell(-6, -2)));
        Assert.True(g.IsWall(home.Cell + new Cell(-6, -2)));
    }

    [Fact]
    public void Placing_a_piece_brings_the_next_and_turning_it_changes_its_shape()
    {
        var g = WithHome();
        ToRepair(g);
        var corner = Piece.All.First(p => p.Piece.Name == "CORNER").Piece;
        g.GivePiece(corner);
        g.Rotate();
        Assert.NotEqual(corner.Cells.ToHashSet(), g.Piece!.Cells.ToHashSet());
        var next = g.NextPiece;
        var at = g.Home!.Cell + new Cell(-7, -2);
        var cells = g.Piece.At(at).ToList();
        Assert.True(g.PlacePiece(at));
        Assert.All(cells, c => Assert.True(g.IsWall(c)));
        Assert.Same(next, g.Piece);
    }

    // ----- the battle ----------------------------------------------------------------------------

    private static GameEngine Armed(GameEngine g)
    {
        var home = g.Home!.Cell;
        g.PlaceCannon(home + new Cell(-3, -3));
        g.PlaceCannon(home + new Cell(3, -3));
        g.PlaceCannon(home + new Cell(-3, 3));
        return g;
    }

    [Fact]
    public void A_cannonball_lands_where_it_was_aimed_and_sinks_a_cutter()
    {
        var g = Armed(WithHome());
        ToBattle(g);
        var ship = g.AddShip(ShipKind.Cutter, SeaNearHome(g));
        ship.Anchored = true;
        int score = g.Score;
        Assert.True(g.Fire(ship.Pos));
        var ball = Assert.Single(g.Balls);
        Assert.Equal(ship.Pos, ball.To);
        StepUntil(g, () => g.Balls.Count == 0);
        Assert.True(ship.Sunk);
        Assert.Equal(1, g.ShipsSunk);
        Assert.True(g.Score >= score + ShipSpec.All[ShipKind.Cutter].Points);
        StepUntil(g, () => g.Ships.Count == 0);
    }

    [Fact]
    public void A_galleon_takes_three_hits()
    {
        var g = Armed(WithHome());
        ToBattle(g);
        var ship = g.AddShip(ShipKind.Galleon, SeaNearHome(g));
        ship.Anchored = true;
        for (int i = 0; i < 3; i++)
        {
            Assert.False(ship.Sunk);
            Assert.True(g.Fire(ship.Pos));
        }
        StepUntil(g, () => g.Balls.Count == 0);
        Assert.True(ship.Sunk);
    }

    [Fact]
    public void Cannons_reload_and_only_those_walled_in_can_fire()
    {
        var g = Armed(WithHome());
        ToBattle(g);
        var target = SeaNearHome(g);
        for (int i = 0; i < 3; i++) Assert.True(g.Fire(target));
        Assert.False(g.Fire(target));
        g.Idle((int)(Cannon.ReloadSeconds * 60) + 1);
        Assert.True(g.Fire(target));
        g.Idle((int)(Cannon.ReloadSeconds * 60) + 1);
        foreach (var c in g.Cannons) c.Active = false;
        Assert.False(g.Fire(target));
    }

    [Fact]
    public void A_ships_shot_breaks_a_wall_damages_a_cannon_and_scorches_bare_ground()
    {
        var g = Armed(WithHome());
        ToBattle(g);
        var home = g.Home!;
        var wall = Coast.Ring(home.Cell)[5];
        var cannon = g.Cannons[0];
        var bare = home.Cell + new Cell(-7, 1);
        void Shoot(Cell at) => g.Balls.Add(new Ball { From = at.Center + new Vec(-5, 0), To = at.Center, Duration = 0.1, Enemy = true });
        Shoot(wall);
        Shoot(cannon.Cell);
        Shoot(bare);
        g.Idle(10);
        Assert.False(g.IsWall(wall));
        Assert.False(home.Enclosed);
        Assert.Equal(Cannon.Toughness - 1, cannon.Health);
        Assert.True(g.Craters[bare.X, bare.Y]);
        Shoot(cannon.Cell);
        Shoot(cannon.Cell);
        g.Idle(10);
        Assert.DoesNotContain(cannon, g.Cannons);
        Assert.All(cannon.Cells, c => Assert.True(g.Craters[c.X, c.Y]));
    }

    [Fact]
    public void Ships_stay_on_the_sea_and_fire_on_the_walls()
    {
        foreach (int coast in new[] { 0, 1, 2 })
        {
            var g = Armed(WithHome(coast));
            ToBattle(g, clearSea: false);
            Assert.Equal(Fleet.For(1).Count(), g.Ships.Count);
            int shots = 0;
            for (int i = 0; i < 60 * 19; i++)
            {
                int before = g.Balls.Count(b => b.Enemy);
                g.Step();
                shots += Math.Max(0, g.Balls.Count(b => b.Enemy) - before);
                Assert.All(g.Ships, s => Assert.True(g.Coast.IsSea(Cell.At(s.Pos)), $"a ship ran aground at {s.Pos}"));
            }
            Assert.True(shots >= 3, $"{g.Coast.Name}: the fleet fired only {shots} shots");
        }
    }

    [Fact]
    public void A_barge_puts_raiders_ashore()
    {
        var g = Armed(WithHome());
        ToBattle(g);
        Cell shore = default;
        for (int y = 0; y < Field.Rows && shore == default; y++)
            for (int x = 0; x < Field.Columns; x++)
                if (!g.Coast.Land[x, y] && g.Coast.Shore[x, y] == 1 && new Cell(x, y).Neighbours().Any(g.Free)) { shore = new Cell(x, y); break; }
        var barge = g.AddShip(ShipKind.Barge, shore.Center);
        barge.Goal = barge.Pos;
        g.Step();
        Assert.Equal(3, g.Raiders.Count);
        Assert.Equal(0, barge.Raiders);
        Assert.All(g.Raiders, r => Assert.True(g.Coast.IsLand(r.Cell)));
    }

    [Fact]
    public void Raiders_march_on_the_keeps_and_hack_at_walls_in_their_way()
    {
        var g = WithHome();
        ToBattle(g);
        var home = g.Home!;
        var raider = g.AddRaider(home.Cell + new Cell(-8, 0));
        int walls = Coast.Ring(home.Cell).Count(g.IsWall);
        g.Idle((int)((GameEngine.BattleSeconds - 1) * 60));
        Assert.True(Vec.Distance(raider.Pos, home.Center) < 6, "the raider didn't reach the walls");
        Assert.True(Coast.Ring(home.Cell).Count(g.IsWall) < walls, "the raider didn't hack a wall down");
    }

    [Fact]
    public void A_cannonball_scatters_raiders()
    {
        var g = Armed(WithHome());
        ToBattle(g);
        // At the foot of the wall, hacking at it, so standing still.
        var at = g.Home!.Cell + new Cell(-5, 0);
        g.AddRaider(at);
        Assert.True(g.Fire(at.Center));
        StepUntil(g, () => g.Balls.Count == 0);
        Assert.Empty(g.Raiders);
        Assert.Equal(1, g.RaidersSlain);
    }

    [Fact]
    public void Sinking_the_whole_fleet_ends_the_battle_early_with_a_bonus()
    {
        var g = Armed(WithHome());
        ToBattle(g);
        var ship = g.AddShip(ShipKind.Cutter, SeaNearHome(g));
        ship.Anchored = true;
        g.Fire(ship.Pos);
        int before = g.Score;
        StepUntil(g, () => ship.Sunk);
        g.Step();
        Assert.True(g.PhaseLeft <= 3);
        Assert.Equal(before + ShipSpec.All[ShipKind.Cutter].Points + GameEngine.FleetSunkBonus, g.Score);
        g.RunPhase();
        Assert.Equal(Phase.Repair, g.Phase);
    }

    [Fact]
    public void Ships_stay_at_sea_from_one_battle_to_the_next()
    {
        var g = Armed(WithHome());
        ToBattle(g, clearSea: false);
        g.EndPhase();
        g.RunPhase();
        int afloat = g.Ships.Count(s => !s.Sunk);
        Assert.True(afloat > 0);
        g.EndPhase();
        g.RunPhase();    // the count
        g.RunPhase();    // cannons
        g.EndPhase();
        g.Step();
        Assert.Equal(Phase.Battle, g.Phase);
        Assert.Equal(Math.Min(Fleet.MaxShips, afloat + Fleet.For(2).Count()), g.Ships.Count(s => !s.Sunk));
    }

    [Fact]
    public void The_fleet_grows_and_toughens_round_by_round()
    {
        Assert.Equal(new[] { ShipKind.Cutter, ShipKind.Cutter, ShipKind.Cutter }, Fleet.For(1));
        Assert.Contains(ShipKind.Barge, Fleet.For(2));
        Assert.Contains(ShipKind.Galleon, Fleet.For(3));
        for (int r = 1; r < 30; r++)
        {
            Assert.True(Fleet.For(r + 1).Count() >= Fleet.For(r).Count());
            Assert.True(Fleet.FireEvery(ShipKind.Cutter, r + 1) <= Fleet.FireEvery(ShipKind.Cutter, r));
        }
        Assert.Equal(1, Fleet.Health(ShipKind.Cutter, 1));
        Assert.Equal(2, Fleet.Health(ShipKind.Cutter, 8));
        Assert.Equal(4, Fleet.Health(ShipKind.Galleon, 6));
        Assert.Equal(25, GameEngine.RepairSeconds(1));
        Assert.Equal(15, GameEngine.RepairSeconds(21));
        Assert.Equal(15, GameEngine.RepairSeconds(40));
    }

    [Fact]
    public void Shots_from_afar_stray_further()
    {
        Assert.True(GameEngine.Scatter(30) > GameEngine.Scatter(10));
        Assert.Equal(GameEngine.Scatter(2), GameEngine.Scatter(8));
    }

    // ----- the count ------------------------------------------------------------------------------

    [Fact]
    public void Walling_in_the_home_keep_scores_and_earns_two_cannons()
    {
        var g = Armed(WithHome());
        ToRepair(g);
        int score = g.Score;
        g.EndPhase();
        g.Step();
        Assert.Equal(Phase.Tally, g.Phase);
        var t = g.LastTally!;
        Assert.Equal(1, t.Keeps);
        Assert.Equal(GameEngine.HomePoints, t.KeepPoints);
        Assert.Equal(64 * GameEngine.TerritoryPoints, t.LandPoints);
        Assert.Equal(2, t.CannonsEarned);
        Assert.Equal(score + t.KeepPoints + t.LandPoints, g.Score);
        g.RunPhase();
        Assert.Equal(2, g.Round);
        Assert.Equal(Phase.Cannons, g.Phase);
        Assert.Equal(2, g.CannonsToPlace);
    }

    [Fact]
    public void Each_other_keep_walled_in_earns_another_cannon()
    {
        var g = Armed(WithHome());
        ToRepair(g);
        var other = g.Keeps.First(k => !k.Home);
        foreach (var c in Coast.Ring(other.Cell)) if (g.Free(c)) g.SetWall(c, true);
        Assert.True(other.Enclosed);
        g.EndPhase();
        g.Step();
        Assert.Equal(2, g.LastTally!.Keeps);
        Assert.Equal(3, g.LastTally.CannonsEarned);
        Assert.Equal(GameEngine.HomePoints + GameEngine.KeepPoints, g.LastTally.KeepPoints);
    }

    [Fact]
    public void Craters_are_cleared_at_the_count_and_cannons_outside_the_walls_fall_silent()
    {
        var g = Armed(WithHome());
        ToRepair(g);
        var crater = g.Home!.Cell + new Cell(-7, 0);
        g.SetCrater(crater);
        // A cannon outside any walls.
        g.Cannons.Add(new Cannon { Cell = g.Home.Cell + new Cell(-9, -2), Active = true });
        g.EndPhase();
        g.Step();
        Assert.False(g.Craters[crater.X, crater.Y]);
        Assert.False(g.Cannons.Last().Active);
        Assert.All(g.Cannons.Take(3), c => Assert.True(c.Active));
    }

    [Fact]
    public void No_keep_walled_in_costs_a_flag_and_a_new_home_is_chosen()
    {
        var g = Armed(WithHome());
        ToRepair(g);
        g.SetWall(Coast.Ring(g.Home!.Cell)[4], false);
        g.EndPhase();
        g.Step();
        Assert.Equal(GameEngine.StartingFlags - 1, g.Flags);
        Assert.Equal(0, g.LastTally!.Keeps);
        g.RunPhase();
        Assert.Equal(Phase.ChooseKeep, g.Phase);
        Assert.Equal(2, g.Round);
        var keep = g.Keeps.First(k => !k.Home);
        Assert.True(g.ChooseKeep(keep));
        Assert.True(keep.Home);
        Assert.Equal(GameEngine.RehomeCannons, g.CannonsToPlace);
    }

    [Fact]
    public void Losing_the_last_flag_loses_the_coast()
    {
        var g = WithHome();
        for (int i = 0; i < GameEngine.StartingFlags; i++)
        {
            if (g.Phase == Phase.ChooseKeep) g.ChooseKeep(g.Keeps[i]);
            ToRepair(g);
            foreach (var k in g.Keeps.Where(k => k.Enclosed).ToList()) g.SetWall(Coast.Ring(k.Cell)[4], false);
            g.EndPhase();
            g.RunPhase();
            g.RunPhase();
        }
        Assert.Equal(0, g.Flags);
        Assert.Equal(GameState.GameOver, g.State);
    }

    // ----- whole games ---------------------------------------------------------------------------

    [Fact]
    public void The_computer_player_holds_the_coast_for_eight_rounds_on_every_coast()
    {
        for (int m = 0; m < Coast.All.Count; m++)
        {
            var g = NewGame(m, seed: 1);
            var pilot = new AttractPilot(1);
            for (int i = 0; i < 60 * 60 * 15 && g.State == GameState.Playing && g.Round <= 8; i++)
            {
                pilot.Act(g, Field.Step);
                g.Step();
            }
            Assert.True(g.Round > 8, $"{g.Coast.Name}: lost in round {g.Round}");
            Assert.True(g.ShipsSunk > 20);
        }
    }

    [Fact]
    public void The_same_seed_plays_the_same_game()
    {
        int Play()
        {
            var g = NewGame(1, seed: 42);
            var pilot = new AttractPilot(9) { Spread = 0.4 };
            for (int i = 0; i < 60 * 200; i++)
            {
                pilot.Act(g, Field.Step);
                g.Step();
            }
            return g.Score * 31 + g.Round;
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void The_demonstration_starts_by_itself_and_ends_with_the_tables()
    {
        var g = new GameEngine(5, HighScoreTable.Load(_dir)) { Silent = true };
        g.Idle((int)(GameEngine.TitleIdleSeconds * 60) + 2);
        Assert.Equal(GameState.Attract, g.State);
        Assert.NotNull(g.Pilot);
        for (int i = 0; i < 60 * 30 && g.Home is null; i++) g.Step();
        Assert.NotNull(g.Home);
        for (int i = 0; i < 60 * (GameEngine.AttractSeconds + 5) && g.State == GameState.Attract; i++) g.Step();
        Assert.Equal(GameState.HighScores, g.State);
        g.Idle((int)(GameEngine.HighScoreSeconds * 60) + 2);
        Assert.Equal(GameState.Title, g.State);
    }

    [Fact]
    public void Pause_stops_the_clock()
    {
        var g = WithHome();
        double left = g.PhaseLeft;
        g.Pause();
        Assert.Equal(GameState.Paused, g.State);
        g.Idle(120);
        Assert.Equal(left, g.PhaseLeft);
        g.Resume();
        g.Idle(60);
        Assert.True(g.PhaseLeft < left);
    }

    [Fact]
    public void The_title_chooses_the_coast()
    {
        var g = new GameEngine(5, HighScoreTable.Load(_dir)) { Silent = true };
        Assert.Equal(Coast.All[0], g.Coast);
        g.ChooseCoast(-1);
        Assert.Equal(Coast.All[^1], g.Coast);
        Assert.Equal(Coast.All[^1].Keeps.Count, g.Keeps.Count);
        g.PressStart();
        Assert.Equal(GameState.Playing, g.State);
        Assert.Equal(Coast.All[^1], g.Coast);
    }

    // ----- high scores, initials, sounds ----------------------------------------------------------

    [Fact]
    public void A_high_score_is_entered_and_kept()
    {
        var table = HighScoreTable.Load(_dir);
        Assert.Equal(HighScoreTable.Size, table.Entries.Count);
        Assert.False(table.Qualifies(table.Entries[^1].Score));
        int place = table.Insert("ZED", table.TopScore + 1, 12);
        Assert.Equal(0, place);
        table.Save();
        var again = HighScoreTable.Load(_dir);
        Assert.Equal("ZED", again.Entries[0].Initials);
        Assert.Equal(12, again.Entries[0].Round);
        Assert.Equal("ZED", again.LastInitials);
    }

    [Fact]
    public void Initials_can_be_typed_or_dialled()
    {
        var e = new InitialsEntry("AAA");
        e.Type('r');
        e.Cycle(1);
        e.Cycle(1);
        e.Cycle(-1);
        e.Advance();
        e.Type('M');
        Assert.True(e.IsDone);
        Assert.Equal("RBM", e.Initials);
    }

    [Fact]
    public void Every_sound_has_a_file()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Sounds");
        foreach (var s in Enum.GetValues<Sfx>())
            Assert.True(File.Exists(Path.Combine(folder, $"{s}.wav")), $"missing Sounds/{s}.wav");
    }
}
