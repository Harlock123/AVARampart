using AVARampart.Engine;
using AVARampart.Models;

namespace AVARampart.Tests;

/// <summary>
/// Not a test: prints how far the computer player gets on each coast, round by round, for tuning. Run with
/// RAMPART_BALANCE=1, and RAMPART_SPREAD=0.6 for a player whose shots stray (as a person's do).
/// </summary>
public sealed class BalanceProbe(ITestOutputHelper output)
{
    [Fact]
    public void Report()
    {
        if (Environment.GetEnvironmentVariable("RAMPART_BALANCE") != "1") return;
        double spread = Environment.GetEnvironmentVariable("RAMPART_SPREAD") is { } sp ? double.Parse(sp, System.Globalization.CultureInfo.InvariantCulture) : 0;
        var dir = Path.Combine(Path.GetTempPath(), "rampart-balance-" + Guid.NewGuid().ToString("N"));
        for (int m = 0; m < Coast.All.Count; m++)
            foreach (int seed in new[] { 1, 2 })
            {
                var g = new GameEngine(seed, HighScoreTable.Load(dir)) { Silent = true };
                for (int i = 0; i < m; i++) g.ChooseCoast(1);
                g.StartGame();
                var pilot = new AttractPilot(seed) { Spread = spread };
                var log = new List<string>();
                int wallsAtBattle = 0, broken = 0;
                for (int i = 0; i < 60 * 60 * 30 && g.State == GameState.Playing && g.Round <= 25; i++)
                {
                    var phase = g.Phase;
                    pilot.Act(g, Field.Step);
                    g.Step();
                    if (phase != Phase.Battle && g.Phase == Phase.Battle) wallsAtBattle = Walls(g);
                    if (phase == Phase.Battle && g.Phase == Phase.Repair) broken = wallsAtBattle - Walls(g);
                    if (phase == Phase.Repair && g.Phase == Phase.Tally && g.LastTally is { } t)
                        log.Add($"r{t.Round,-2} broke {broken,2} keeps {t.Keeps} land {t.Territory,3} cannons {g.Cannons.Count,2} ships {g.Ships.Count(s => !s.Sunk),2} raiders {g.Raiders.Count,2} flags {g.Flags} score {g.Score}");
                }
                output.WriteLine($"== {g.Coast.Name} seed {seed}: round {g.Round} flags {g.Flags} {g.State} score {g.Score} sunk {g.ShipsSunk}");
                foreach (var l in log) output.WriteLine("   " + l);
            }
    }

    private static int Walls(GameEngine g)
    {
        int n = 0;
        foreach (var w in g.Walls) if (w) n++;
        return n;
    }
}
