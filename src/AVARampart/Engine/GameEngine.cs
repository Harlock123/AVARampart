using AVARampart.Models;

namespace AVARampart.Engine;

/// <summary>The game's screens, from the title through a game to the high-score table.</summary>
public enum GameState { Title, Attract, Playing, Paused, GameOver, EnterInitials, HighScores }

/// <summary>The parts of a round: choose a home keep (first round, or after a lost flag), set cannons, fight, repair, count.</summary>
public enum Phase { ChooseKeep, Cannons, Battle, Repair, Tally }

/// <summary>Sounds the engine asks for; the host decides how they sound.</summary>
public enum Sfx
{
    Select, Denied, Place, Rotate, CannonSet, Fire, EnemyFire, Splash, Thud, WallHit, CannonLost, ShipHit, Sink,
    RaiderLand, RaiderDie, Hack, Enclose, Tick, BattleStart, RepairStart, FleetSunk, FlagLost, GameOver,
}

/// <summary>
/// The whole game, with no UI: call <see cref="Update"/> with the elapsed time and draw what it exposes; the player's
/// moves are methods (<see cref="ChooseKeep"/>, <see cref="PlaceCannon"/>, <see cref="Fire"/>, <see cref="PlacePiece"/>,
/// <see cref="Rotate"/>). It runs in fixed 60 Hz steps, so it plays the same at any frame rate, and a given seed always
/// plays the same way.
/// </summary>
public sealed partial class GameEngine
{
    public const int StartingFlags = 3;
    public const int FirstCannons = 3;
    /// <summary>Cannons to set down after choosing a new home when a flag is lost.</summary>
    public const int RehomeCannons = 2;
    public const int MaxCannons = 12;
    public const double ChooseSeconds = 15;
    public const double CannonSeconds = 15;
    public const double BattleSeconds = 20;
    public const double TallySeconds = 3.5;
    public const int KeepPoints = 400;
    public const int HomePoints = 800;
    public const int TerritoryPoints = 5;
    public const double TitleIdleSeconds = 15;
    public const double AttractSeconds = 90;
    public const double AttractSpeed = 1.5;
    public const double HighScoreSeconds = 9;
    /// <summary>The player's cannonballs fly this many tiles a second.</summary>
    public const double BallSpeed = 12;

    /// <summary>Seconds to repair: 25 at first, half a second less each round, never under 15.</summary>
    public static double RepairSeconds(int round) => Math.Max(15, 25 - (round - 1) * 0.5);

    private readonly Random _rng;
    private double _accumulator;

    public GameEngine(int seed = 2026, HighScoreTable? table = null)
    {
        _rng = new Random(seed);
        HighScores = table ?? HighScoreTable.Load();
        Coast = Coast.All[0];
        LoadCoast();
    }

    public event Action<Sfx>? Sound;

    public GameState State { get; private set; } = GameState.Title;
    public double StateTime { get; private set; }
    public HighScoreTable HighScores { get; }
    public InitialsEntry? Initials { get; private set; }
    /// <summary>The place in the table just earned (flashes on the high-score screen), or −1.</summary>
    public int NewEntryIndex { get; private set; } = -1;

    public int CoastIndex { get; private set; }
    public Coast Coast { get; private set; }

    public Phase Phase { get; private set; }
    /// <summary>Seconds left in this phase.</summary>
    public double PhaseLeft { get; private set; }
    public double PhaseLength { get; private set; } = 1;
    public int Round { get; private set; }
    public int Flags { get; private set; }
    public int Score { get; private set; }
    public int CannonsToPlace { get; private set; }
    public int ShipsSunk { get; private set; }
    public int RaidersSlain { get; private set; }
    public double PlayTime { get; private set; }

    public bool[,] Walls { get; } = new bool[Field.Columns, Field.Rows];
    /// <summary>Scorched ground where a ship's shot fell: nothing can be built there until the round's count.</summary>
    public bool[,] Craters { get; } = new bool[Field.Columns, Field.Rows];
    /// <summary>Land walled in from the sea and the map's edge, as it stands now.</summary>
    public bool[,] Territory { get; } = new bool[Field.Columns, Field.Rows];
    public int TerritoryCount { get; private set; }

    public List<Keep> Keeps { get; } = [];
    public List<Cannon> Cannons { get; } = [];
    public List<Ship> Ships { get; } = [];
    public List<Raider> Raiders { get; } = [];
    public List<Ball> Balls { get; } = [];
    public List<Effect> Effects { get; } = [];

    public Keep? Home => Keeps.Find(k => k.Home);
    /// <summary>The wall piece in hand while repairing, and the one after it.</summary>
    public Piece? Piece { get; private set; }
    public Piece? NextPiece { get; private set; }
    /// <summary>The grid cursor, for choosing, setting cannons and placing walls.</summary>
    public Cell Cursor { get; set; } = new(Field.Columns / 2, Field.Rows / 2);
    /// <summary>The crosshair in battle, in tiles.</summary>
    public Vec Aim { get; set; } = new(Field.Columns / 2.0, Field.Rows / 2.0);

    /// <summary>A message across the coast ("BATTLE!", "ROUND 3") and how long it has been up.</summary>
    public string Banner { get; private set; } = "";
    public string Banner2 { get; private set; } = "";
    public double BannerTime { get; private set; }

    /// <summary>What the last count found, for the tally screen.</summary>
    public TallyResult? LastTally { get; private set; }

    public bool Silent { get; set; }

    /// <summary>The computer player, while the demonstration plays.</summary>
    public AttractPilot? Pilot { get; private set; }

    public bool InGame => State is GameState.Playing or GameState.Attract;
    public bool Firing => InGame && Phase == Phase.Battle && PhaseLeft > 0;

    private bool _territoryDirty;
    private bool _firstChoice;
    private Phase _afterTally;

    private void Play(Sfx s)
    {
        if (!Silent && State != GameState.Attract) Sound?.Invoke(s);
    }

    /// <summary>Advances the game by real time; the work is done in fixed steps.</summary>
    public void Update(double dt)
    {
        _accumulator += Math.Min(dt, 0.25) * (State == GameState.Attract ? AttractSpeed : 1);
        while (_accumulator >= Field.Step)
        {
            _accumulator -= Field.Step;
            Step();
        }
    }

    /// <summary>One 1/60 s step.</summary>
    public void Step()
    {
        double dt = Field.Step;
        StateTime += dt;
        BannerTime += dt;
        switch (State)
        {
            case GameState.Title:
                if (StateTime > TitleIdleSeconds) StartAttract();
                break;
            case GameState.Attract:
                Pilot!.Act(this, dt);
                Simulate(dt);
                if (State == GameState.Attract && StateTime > AttractSeconds) ShowHighScores(-1);
                break;
            case GameState.Playing:
                Simulate(dt);
                break;
            case GameState.Paused:
                break;
            case GameState.GameOver:
                UpdateEffects(dt);
                SinkShips(dt);
                if (StateTime > 4)
                {
                    if (HighScores.Qualifies(Score))
                    {
                        State = GameState.EnterInitials;
                        StateTime = 0;
                        Initials = new InitialsEntry(HighScores.LastInitials);
                    }
                    else ShowHighScores(-1);
                }
                break;
            case GameState.EnterInitials:
                if (Initials is { IsDone: true } done)
                {
                    int place = HighScores.Insert(done.Initials, Score, Round);
                    HighScores.Save();
                    ShowHighScores(place);
                }
                break;
            case GameState.HighScores:
                if (StateTime > HighScoreSeconds) ReturnToTitle();
                break;
        }
    }

    /// <summary>"Press start" from the title or the tables: start a game on the chosen coast.</summary>
    public void PressStart()
    {
        switch (State)
        {
            case GameState.Title or GameState.HighScores or GameState.Attract:
                if (State != GameState.Title) ReturnToTitle();
                StartGame();
                break;
            case GameState.Paused:
                Resume();
                break;
        }
    }

    /// <summary>On the title: choose the coast.</summary>
    public void ChooseCoast(int delta)
    {
        if (State != GameState.Title) return;
        CoastIndex = (CoastIndex + delta + Coast.All.Count) % Coast.All.Count;
        Coast = Coast.All[CoastIndex];
        LoadCoast();
        StateTime = 0;
        Play(Sfx.Select);
    }

    public void StartGame()
    {
        Pilot = null;
        Begin(GameState.Playing);
    }

    private void StartAttract()
    {
        Pilot = new AttractPilot(_rng.Next()) { Spread = 0.35 };
        Coast = Coast.All[_rng.Next(Coast.All.Count)];
        Begin(GameState.Attract);
    }

    private void Begin(GameState state)
    {
        State = state;
        StateTime = 0;
        Score = 0;
        Round = 1;
        Flags = StartingFlags;
        ShipsSunk = RaidersSlain = 0;
        PlayTime = 0;
        NewEntryIndex = -1;
        LastTally = null;
        LoadCoast();
        _firstChoice = true;
        StartChoosing();
    }

    /// <summary>Clears the coast back to its keeps, with no walls, cannons or enemies.</summary>
    private void LoadCoast()
    {
        Array.Clear(Walls);
        Array.Clear(Craters);
        Array.Clear(Territory);
        TerritoryCount = 0;
        Keeps.Clear();
        Keeps.AddRange(Coast.Keeps.Select(k => new Keep { Cell = k }));
        Cannons.Clear();
        Ships.Clear();
        Raiders.Clear();
        Balls.Clear();
        Effects.Clear();
        Piece = NextPiece = null;
        _fieldsDirty = true;
    }

    public void ReturnToTitle()
    {
        State = GameState.Title;
        StateTime = 0;
        Pilot = null;
        Coast = Coast.All[CoastIndex];
        LoadCoast();
        Banner = Banner2 = "";
    }

    private void ShowHighScores(int place)
    {
        State = GameState.HighScores;
        StateTime = 0;
        NewEntryIndex = place;
        Pilot = null;
        Banner = Banner2 = "";
    }

    public void Pause()
    {
        if (State == GameState.Playing) State = GameState.Paused;
    }

    public void Resume()
    {
        if (State == GameState.Paused) State = GameState.Playing;
    }

    private void SetBanner(string a, string b = "")
    {
        Banner = a;
        Banner2 = b;
        BannerTime = 0;
    }

    private void SetPhase(Phase phase, double seconds)
    {
        Phase = phase;
        PhaseLeft = PhaseLength = seconds;
    }

    // ----- the phases ----------------------------------------------------------------------------

    private void StartChoosing()
    {
        SetPhase(Phase.ChooseKeep, ChooseSeconds);
        var near = Keeps.OrderBy(k => Vec.Distance(k.Center, Cursor.Center)).FirstOrDefault();
        if (near is not null) Cursor = near.Cell;
        SetBanner(_firstChoice ? Coast.Name : "CHOOSE A NEW HOME", "CHOOSE YOUR HOME KEEP");
    }

    private void StartCannons(int count)
    {
        CannonsToPlace = Math.Max(0, Math.Min(count, MaxCannons - Cannons.Count));
        SetPhase(Phase.Cannons, CannonSeconds);
        SetBanner($"ROUND {Round}", CannonsToPlace switch
        {
            0 => "NO NEW CANNONS",
            1 => "PLACE 1 CANNON",
            _ => $"PLACE {CannonsToPlace} CANNONS",
        });
        if (CannonsToPlace == 0) PhaseLeft = 1.2;
    }

    private void StartRepair()
    {
        Balls.Clear();
        SetPhase(Phase.Repair, RepairSeconds(Round));
        Piece = Piece.Random(_rng);
        NextPiece = Piece.Random(_rng);
        Cursor = Cell.At(Aim);
        SetBanner("REPAIR!", "WALL IN A KEEP");
        Play(Sfx.RepairStart);
    }

    /// <summary>The end of the repair: count the keeps walled in, score them, and earn cannons for the next round.</summary>
    private void Tally()
    {
        Piece = NextPiece = null;
        CountTerritory();
        Array.Clear(Craters);
        foreach (var c in Cannons) c.Active = c.Cells.All(InTerritory);
        var enclosed = Keeps.Where(k => k.Enclosed).ToList();
        int keepPoints = enclosed.Sum(k => k.Home ? HomePoints : KeepPoints);
        int landPoints = TerritoryCount * TerritoryPoints;
        int earned = (Home is { Enclosed: true } ? 2 : 0) + enclosed.Count(k => !k.Home);
        LastTally = new TallyResult(Round, enclosed.Count, TerritoryCount, keepPoints, landPoints, earned);
        SetPhase(Phase.Tally, TallySeconds);
        if (enclosed.Count == 0)
        {
            Flags--;
            Play(Sfx.FlagLost);
            _afterTally = Flags > 0 ? Phase.ChooseKeep : Phase.Tally;
            SetBanner("NO KEEP WALLED IN", Flags > 0 ? $"A FLAG IS LOST  -  {Flags} LEFT" : "THE LAST FLAG IS LOST");
            return;
        }
        AddScore(keepPoints + landPoints);
        foreach (var k in enclosed)
            Effects.Add(new Effect { Kind = EffectKind.Enclose, Pos = k.Center, Life = 1.6, Size = k.Home ? 1.4 : 1 });
        Play(Sfx.Enclose);
        _afterTally = Phase.Cannons;
        SetBanner($"ROUND {Round} HELD", $"{enclosed.Count} {(enclosed.Count == 1 ? "KEEP" : "KEEPS")} WALLED IN  +{keepPoints + landPoints}");
    }

    private void AfterTally()
    {
        if (_afterTally == Phase.Tally)
        {
            Defeat();
            return;
        }
        Round++;
        if (_afterTally == Phase.ChooseKeep) StartChoosing();
        else StartCannons(LastTally?.CannonsEarned ?? 0);
    }

    private void Defeat()
    {
        Play(Sfx.GameOver);
        if (State == GameState.Attract)
        {
            ShowHighScores(-1);
            return;
        }
        State = GameState.GameOver;
        StateTime = 0;
        Piece = NextPiece = null;
        SetBanner("THE COAST IS LOST", $"YOU HELD {Round - 1} {(Round - 1 == 1 ? "ROUND" : "ROUNDS")}");
    }

    private void Simulate(double dt)
    {
        PlayTime += dt;
        double before = PhaseLeft;
        PhaseLeft = Math.Max(0, PhaseLeft - dt);
        // The last few seconds of a timed phase tick.
        if (Phase is Phase.Repair or Phase.Cannons or Phase.ChooseKeep && Math.Ceiling(PhaseLeft) < Math.Ceiling(before) && PhaseLeft is > 0 and < 5)
            Play(Sfx.Tick);
        switch (Phase)
        {
            case Phase.ChooseKeep:
                if (PhaseLeft <= 0)
                    ChooseKeep(Keeps.OrderBy(k => Vec.Distance(k.Center, Cursor.Center)).First());
                break;
            case Phase.Cannons:
                if (PhaseLeft <= 0) StartBattle();
                break;
            case Phase.Battle:
                RunBattle(dt);
                break;
            case Phase.Repair:
                if (PhaseLeft <= 0) Tally();
                break;
            case Phase.Tally:
                if (PhaseLeft <= 0) AfterTally();
                break;
        }
        foreach (var c in Cannons)
        {
            c.Recoil = Math.Max(0, c.Recoil - dt * 3);
            c.Flash = Math.Max(0, c.Flash - dt);
        }
        UpdateEffects(dt);
        if (_territoryDirty) CountTerritory();
    }

    internal void AddScore(int points) => Score += points;

    private void UpdateEffects(double dt)
    {
        foreach (var e in Effects) e.Age += dt;
        Effects.RemoveAll(e => e.Done);
    }

    // ----- the player's moves ------------------------------------------------------------------

    /// <summary>The keep standing on (or nearest to) a cell.</summary>
    public Keep? KeepAt(Cell c) => Keeps.Find(k => k.Covers(c));

    public Cannon? CannonAt(Cell c) => Cannons.Find(k => k.Covers(c));

    /// <summary>What the main button does at the cursor in each phase: choose, set a cannon, fire, or place the piece.</summary>
    public bool Act()
    {
        if (!InGame) return false;
        return Phase switch
        {
            Phase.ChooseKeep => ChooseKeep(KeepAt(Cursor) ?? Keeps.OrderBy(k => Vec.Distance(k.Center, Cursor.Center)).First()),
            Phase.Cannons => PlaceCannon(Cursor),
            Phase.Battle => Fire(Aim),
            Phase.Repair => PlacePiece(Cursor),
            _ => false,
        };
    }

    /// <summary>Makes a keep home: its ring of walls goes up round it, and the cannons can be set.</summary>
    public bool ChooseKeep(Keep keep)
    {
        if (!InGame || Phase != Phase.ChooseKeep || !Keeps.Contains(keep)) return false;
        foreach (var k in Keeps) k.Home = false;
        keep.Home = true;
        foreach (var c in Coast.Ring(keep.Cell))
        {
            if (!Coast.IsLand(c) || KeepAt(c) is not null) continue;
            if (CannonAt(c) is { } cannon) Cannons.Remove(cannon);
            foreach (var r in Raiders.Where(r => r.Cell == c || r.Next == c)) r.Dead = true;
            Walls[c.X, c.Y] = true;
            Craters[c.X, c.Y] = false;
        }
        Raiders.RemoveAll(r => r.Dead);
        _fieldsDirty = true;
        CountTerritory();
        foreach (var c in Cannons) c.Active = c.Cells.All(InTerritory);
        Effects.Add(new Effect { Kind = EffectKind.Enclose, Pos = keep.Center, Life = 1.2, Size = 1.4 });
        Play(Sfx.Place);
        Cursor = keep.Cell + new Cell(-2, -2);
        StartCannons(_firstChoice ? FirstCannons : RehomeCannons);
        _firstChoice = false;
        return true;
    }

    /// <summary>A cannon fits with its top-left here: four tiles of walled-in land with nothing on them.</summary>
    public bool CanPlaceCannon(Cell at) => Coast.KeepCells(at).All(c => InTerritory(c) && Free(c));

    public bool PlaceCannon(Cell at)
    {
        if (!InGame || Phase != Phase.Cannons || CannonsToPlace <= 0 || !CanPlaceCannon(at))
        {
            Play(Sfx.Denied);
            return false;
        }
        Cannons.Add(new Cannon { Cell = at, Active = true });
        CannonsToPlace--;
        _fieldsDirty = true;
        Effects.Add(new Effect { Kind = EffectKind.Dust, Pos = new Vec(at.X + 1, at.Y + 1), Life = 0.5, Size = 1.3 });
        Play(Sfx.CannonSet);
        if (CannonsToPlace == 0) PhaseLeft = Math.Min(PhaseLeft, 0.8);
        return true;
    }

    /// <summary>Nothing stands on the cell: no wall, keep, cannon, raider or crater, and it is land.</summary>
    public bool Free(Cell c) =>
        Coast.IsLand(c) && !Walls[c.X, c.Y] && !Craters[c.X, c.Y] && KeepAt(c) is null && CannonAt(c) is null
        && !Raiders.Any(r => r.Cell == c || r.Next == c);

    public bool InTerritory(Cell c) => Field.Inside(c) && Territory[c.X, c.Y];

    public bool IsWall(Cell c) => Field.Inside(c) && Walls[c.X, c.Y];

    /// <summary>The piece in hand fits here: every cell free land.</summary>
    public bool CanPlacePiece(Cell at, Piece? piece = null)
    {
        piece ??= Piece;
        return piece is not null && piece.At(at).All(Free);
    }

    public bool PlacePiece(Cell at)
    {
        if (!InGame || Phase != Phase.Repair || PhaseLeft <= 0 || Piece is null || !CanPlacePiece(at))
        {
            Play(Sfx.Denied);
            return false;
        }
        var enclosedBefore = Keeps.Where(k => k.Enclosed).ToHashSet();
        foreach (var c in Piece.At(at)) Walls[c.X, c.Y] = true;
        _fieldsDirty = true;
        Piece = NextPiece;
        NextPiece = Piece.Random(_rng);
        CountTerritory();
        var newly = Keeps.Where(k => k.Enclosed && !enclosedBefore.Contains(k)).ToList();
        foreach (var k in newly)
            Effects.Add(new Effect { Kind = EffectKind.Enclose, Pos = k.Center, Life = 1.2, Size = k.Home ? 1.4 : 1 });
        Play(newly.Count > 0 ? Sfx.Enclose : Sfx.Place);
        return true;
    }

    /// <summary>Turns the piece in hand a quarter clockwise.</summary>
    public void Rotate()
    {
        if (!InGame || Phase != Phase.Repair || Piece is null) return;
        Piece = Piece.Turned();
        Play(Sfx.Rotate);
    }

    /// <summary>
    /// Fires the ready cannon nearest the target, if any. The ball flies in an arc and lands where it was aimed: on a
    /// ship it holes it, on raiders it scatters them. Only cannons walled in at the last count can fire.
    /// </summary>
    public bool Fire(Vec target)
    {
        if (!Firing) return false;
        target = new Vec(Math.Clamp(target.X, 0, Field.Columns - 0.01), Math.Clamp(target.Y, 0, Field.Rows - 0.01));
        var cannon = Cannons.Where(c => c.Ready).OrderBy(c => Vec.Distance(c.Center, target)).FirstOrDefault();
        if (cannon is null) return false;
        cannon.Reload = Cannon.ReloadSeconds;
        cannon.Heading = (target - cannon.Center).Angle;
        cannon.Recoil = 1;
        cannon.Flash = 0.15;
        Balls.Add(new Ball { From = cannon.Center, To = target, Duration = BallTime(cannon.Center, target) });
        Play(Sfx.Fire);
        return true;
    }

    /// <summary>How long a player's ball takes between two points.</summary>
    public static double BallTime(Vec from, Vec to) => Vec.Distance(from, to) / BallSpeed + 0.25;

    // ----- walls and territory -------------------------------------------------------------------

    /// <summary>
    /// Works out the walled-in land: everything that can't be reached from the map's edge without crossing a wall,
    /// moving between tiles that share an edge (so walls joined only at their corners still hold). Then which keeps
    /// are walled in.
    /// </summary>
    public void CountTerritory()
    {
        _territoryDirty = false;
        var outside = new bool[Field.Columns, Field.Rows];
        var queue = new Queue<Cell>();
        void Seed(int x, int y)
        {
            if (Walls[x, y] || outside[x, y]) return;
            outside[x, y] = true;
            queue.Enqueue(new Cell(x, y));
        }
        for (int x = 0; x < Field.Columns; x++) { Seed(x, 0); Seed(x, Field.Rows - 1); }
        for (int y = 0; y < Field.Rows; y++) { Seed(0, y); Seed(Field.Columns - 1, y); }
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            foreach (var n in c.Neighbours())
                if (Field.Inside(n) && !Walls[n.X, n.Y] && !outside[n.X, n.Y])
                {
                    outside[n.X, n.Y] = true;
                    queue.Enqueue(n);
                }
        }
        int count = 0;
        for (int y = 0; y < Field.Rows; y++)
            for (int x = 0; x < Field.Columns; x++)
            {
                bool t = Coast.Land[x, y] && !Walls[x, y] && !outside[x, y];
                Territory[x, y] = t;
                if (t) count++;
            }
        TerritoryCount = count;
        foreach (var k in Keeps) k.Enclosed = k.Cells.All(InTerritory);
    }

    private void BreakWall(Cell c)
    {
        Walls[c.X, c.Y] = false;
        _territoryDirty = true;
        _fieldsDirty = true;
        Effects.Add(new Effect { Kind = EffectKind.Rubble, Pos = c.Center, Life = 0.9 });
    }

    // ----- for the tests ------------------------------------------------------------------------

    /// <summary>Runs some steps with no input.</summary>
    public void Idle(int steps)
    {
        for (int i = 0; i < steps; i++) Step();
    }

    /// <summary>Runs until the phase changes (or the game leaves play), at most <paramref name="maxSteps"/> steps.</summary>
    public void RunPhase(int maxSteps = 60 * 60)
    {
        var p = Phase;
        int r = Round;
        for (int i = 0; i < maxSteps && InGame && Phase == p && Round == r; i++) Step();
    }

    /// <summary>Ends the current phase now (as if its time ran out).</summary>
    public void EndPhase() => PhaseLeft = 0;

    /// <summary>Puts a wall on a cell, or takes it away (for the tests).</summary>
    public void SetWall(Cell c, bool wall)
    {
        Walls[c.X, c.Y] = wall;
        _fieldsDirty = true;
        CountTerritory();
    }

    public void SetCrater(Cell c) => Craters[c.X, c.Y] = true;

    /// <summary>Sets the piece in hand (for the tests).</summary>
    public void GivePiece(Piece piece) => Piece = piece;

    /// <summary>Skips the round counter ahead (for the tests and screenshots).</summary>
    public void SetRound(int round) => Round = round;

    internal Ship AddShip(ShipKind kind, Vec pos)
    {
        var s = new Ship
        {
            Kind = kind, Pos = pos, Health = Fleet.Health(kind, Round), MaxHealth = Fleet.Health(kind, Round),
            FireTimer = 2.5 + _rng.NextDouble() * 2, Raiders = kind == ShipKind.Barge ? 3 : 0,
            Heading = (new Vec(Field.Columns / 2.0, Field.Rows / 2.0) - pos).Angle,
        };
        Ships.Add(s);
        return s;
    }

    internal Raider AddRaider(Cell c)
    {
        var r = new Raider { Cell = c, Pos = c.Center };
        Raiders.Add(r);
        _fieldsDirty = true;
        return r;
    }
}

/// <summary>What a round's count found.</summary>
public sealed record TallyResult(int Round, int Keeps, int Territory, int KeepPoints, int LandPoints, int CannonsEarned);
