using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using AVARampart.Engine;
using AVARampart.Models;
using AVARampart.Views;

namespace AVARampart.Tests;

/// <summary>
/// Draws the game in a real (headless) window at the moments worth showing. Set RAMPART_SHOTS to a folder to save
/// them as PNGs: the README's screenshots come from here.
/// </summary>
public sealed class ScreenshotTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rampart-ui-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private (Window W, GameCanvas Canvas, GameEngine G) Open(int seed = 11, int coast = 0)
    {
        var g = new GameEngine(seed, HighScoreTable.Load(_dir)) { Silent = true };
        for (int i = 0; i < coast; i++) g.ChooseCoast(1);
        var canvas = new GameCanvas(g, new SoundManager(silent: true), startTimer: false);
        var w = new Window { Width = 1024, Height = 768, Content = canvas };
        w.Show();
        Pump();
        return (w, canvas, g);
    }

    private static void Pump()
    {
        for (int i = 0; i < 10; i++) Dispatcher.UIThread.RunJobs();
    }

    private static void Shot(Window w, GameCanvas c, string name, double clock = 0.2)
    {
        c.SetClock(clock);
        c.InvalidateVisual();
        Pump();
        var dir = Environment.GetEnvironmentVariable("RAMPART_SHOTS");
        var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        frame.Save(Path.Combine(dir, $"AVARampart-{name}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    /// <summary>The computer player plays until the condition holds (or the game ends).</summary>
    private static void PlayUntil(GameEngine g, AttractPilot pilot, Func<bool> done, int maxSeconds = 1500)
    {
        for (int i = 0; i < 60 * maxSeconds && g.State == GameState.Playing && !done(); i++)
        {
            pilot.Act(g, Field.Step);
            g.Step();
        }
        Assert.True(done() || g.State != GameState.Playing);
    }

    [AvaloniaFact]
    public void The_title_screen()
    {
        var (w, c, g) = Open();
        g.Idle(30);
        Shot(w, c, "title");
        w.Close();
    }

    [AvaloniaFact]
    public void Choosing_a_home_keep()
    {
        var (w, c, g) = Open(coast: 1);
        g.StartGame();
        g.Idle(200);
        g.Cursor = AttractPilot.BestKeep(g).Cell;
        Shot(w, c, "choose");
        w.Close();
    }

    [AvaloniaFact]
    public void Setting_the_cannons()
    {
        var (w, c, g) = Open();
        g.StartGame();
        g.ChooseKeep(AttractPilot.BestKeep(g));
        g.Idle(150);
        var spot = AttractPilot.BestCannonSpot(g)!.Value;
        g.PlaceCannon(spot);
        g.Cursor = AttractPilot.BestCannonSpot(g)!.Value;
        Shot(w, c, "cannons");
        w.Close();
    }

    [AvaloniaFact]
    public void A_battle_with_balls_in_the_air()
    {
        var (w, c, g) = Open(seed: 3);
        g.StartGame();
        var pilot = new AttractPilot(3) { Spread = 0.5 };
        PlayUntil(g, pilot, () => g.Round >= 4 && g.Phase == Phase.Battle && g.PhaseLeft < 15
            && g.Balls.Count(b => b.Enemy) >= 2 && g.Balls.Count(b => !b.Enemy) >= 2 && g.Ships.Any(s => s.Kind == ShipKind.Galleon && !s.Sunk));
        Assert.Equal(Phase.Battle, g.Phase);
        g.Aim = g.Balls.First(b => !b.Enemy).To;
        Shot(w, c, "battle", clock: 3.1);
        w.Close();
    }

    [AvaloniaFact]
    public void Repairing_the_walls()
    {
        var (w, c, g) = Open(seed: 5, coast: 1);
        g.StartGame();
        var pilot = new AttractPilot(5) { Spread = 0.6 };
        PlayUntil(g, pilot, () => g.Round >= 5 && g.Phase == Phase.Repair);
        Assert.Equal(Phase.Repair, g.Phase);
        // A moment of no building, to show the gaps, the craters, and the piece in hand over a gap it fits.
        g.Idle(160);
        var plan = AttractPilot.Plan(g)!;
        var gaps = plan.Where(p => !g.IsWall(p)).ToHashSet();
        Assert.NotEmpty(gaps);
        var fits = Enumerable.Range(-8, 18).SelectMany(dy => Enumerable.Range(-8, 18).Select(dx => g.Home!.Cell + new Cell(dx, dy)))
            .Where(at => g.CanPlacePiece(at)).ToList();
        g.Cursor = fits.FirstOrDefault(at => g.Piece!.At(at).Any(gaps.Contains), fits.First());
        Shot(w, c, "repair", clock: 0.1);
        w.Close();
    }

    [AvaloniaFact]
    public void The_count_at_the_end_of_a_round()
    {
        var (w, c, g) = Open(seed: 6, coast: 2);
        g.StartGame();
        var pilot = new AttractPilot(6) { Spread = 0.3 };
        PlayUntil(g, pilot, () => g.Round >= 3 && g.Phase == Phase.Tally && g.LastTally is { Keeps: > 0 });
        g.Idle(70);
        Shot(w, c, "tally");
        w.Close();
    }

    [AvaloniaFact]
    public void Raiders_ashore()
    {
        var (w, c, g) = Open(seed: 8, coast: 0);
        g.StartGame();
        var pilot = new AttractPilot(8) { Spread = 0.5 };
        PlayUntil(g, pilot, () => g.Round >= 3 && g.Phase == Phase.Battle && g.PhaseLeft < 17);
        // A barge's worth of raiders, come ashore beside the walls.
        var home = g.Home!.Cell;
        foreach (var at in new[] { new Cell(-5, -1), new Cell(-5, 2), new Cell(-1, -5), new Cell(-7, 0) }.Select(d => home + d))
            if (g.Free(at)) g.AddRaider(at);
        for (int i = 0; i < 90; i++) { pilot.Act(g, Field.Step); g.Step(); }
        Assert.Contains(g.Raiders, r => r.Hack > 0);
        g.Aim = g.Raiders[0].Pos;
        Shot(w, c, "raiders", clock: 1.3);
        w.Close();
    }

    [AvaloniaFact]
    public void Defeat_initials_and_the_high_scores()
    {
        var (w, c, g) = Open(seed: 4);
        g.StartGame();
        var pilot = new AttractPilot(2);
        PlayUntil(g, pilot, () => g.Round >= 3 && g.Phase == Phase.Repair);
        // Then nothing more is built, and each count finds no keep walled in.
        for (int i = 0; i < 60 * 60 * 10 && g.State == GameState.Playing; i++)
        {
            if (g.Phase == Phase.ChooseKeep) g.ChooseKeep(g.Keeps[i % g.Keeps.Count]);
            if (g.Phase == Phase.Repair && g.PhaseLeft > 1)
                foreach (var k in g.Keeps.Where(k => k.Enclosed).ToList())
                    foreach (var r in Coast.Ring(k.Cell).Where(g.IsWall).Take(3).ToList()) g.SetWall(r, false);
            g.Step();
        }
        Assert.Equal(GameState.GameOver, g.State);
        g.Idle(60);
        Shot(w, c, "defeat");
        // The tables start with scores to beat; this one earns a place only if it beat the lowest of them.
        if (!g.HighScores.Qualifies(g.Score)) g.AddScore(g.HighScores.Entries[^1].Score);
        g.Idle(60 * 4);
        Assert.Equal(GameState.EnterInitials, g.State);
        g.Initials!.Type('A');
        g.Initials.Type('V');
        Shot(w, c, "initials");
        g.Initials.Type('A');
        g.Idle(5);
        Assert.Equal(GameState.HighScores, g.State);
        Assert.Equal("AVA", g.HighScores.Entries[g.NewEntryIndex].Initials);
        g.Idle(20);
        Shot(w, c, "high-scores");
        w.Close();
    }

    [AvaloniaFact]
    public void Clicks_choose_a_keep_set_cannons_fire_and_build()
    {
        var (w, c, g) = Open();
        g.StartGame();
        var keep = g.Keeps[3];
        c.Click(GameCanvas.ToScreen(keep.Center));
        Assert.True(keep.Home);
        Assert.Equal(Phase.Cannons, g.Phase);
        var spot = keep.Cell + new Cell(-3, -3);
        c.Click(GameCanvas.ToScreen(spot.Center));
        Assert.Single(g.Cannons);
        c.Click(GameCanvas.ToScreen((keep.Cell + new Cell(-9, -9)).Center));   // outside the walls: refused
        Assert.Single(g.Cannons);
        g.EndPhase();
        g.Step();
        Assert.Equal(Phase.Battle, g.Phase);
        var target = keep.Center + new Vec(-8, 0);
        c.Click(GameCanvas.ToScreen(target));
        var ball = Assert.Single(g.Balls, b => !b.Enemy);
        Assert.True(Vec.Distance(ball.To, target) < 0.01);
        g.Ships.Clear();
        g.EndPhase();
        g.RunPhase();
        Assert.Equal(Phase.Repair, g.Phase);
        g.GivePiece(Piece.All.First(p => p.Piece.Name == "STONE").Piece);
        var at = keep.Cell + new Cell(-5, 0);
        Assert.True(g.CanPlacePiece(at));
        c.Click(GameCanvas.ToScreen(at.Center));
        Assert.True(g.IsWall(at));
        w.Close();
    }
}
