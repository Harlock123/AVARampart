# AGENTS.md

Notes for anyone, human or AI agent, changing this code. `README.md` covers playing the game, its controls and what
the tests check; this file covers how the code is put together and the rules that keep it working.

## What this is

A castle-and-cannon game in C# on .NET 10 and Avalonia 12, in the style of the 1990 arcade game Rampart. It has three
coasts. Each round you set cannons, fight a fleet, and repair your walls against the clock with turning wall pieces.
One self-contained executable per platform (Windows, macOS and Linux, x64 and ARM). Everything is drawn in code
(`Views/`), and the sounds are synthesised by `tools/make_sounds.py`.

## Commands

```bash
dotnet build AVARampart.slnx           # the SDK version is in global.json (10.0.400 or later)
dotnet test AVARampart.slnx            # every test runs headless: no window opens
dotnet run --project src/AVARampart    # play it; --no-audio for silence
RAMPART_SHOTS=$PWD/Images dotnet test tests/AVARampart.Tests --filter ScreenshotTests   # refresh the README's pictures
RAMPART_BALANCE=1 RAMPART_SPREAD=0.6 dotnet test tests/AVARampart.Tests --filter BalanceProbe --logger "console;verbosity=detailed"
python3 tools/make_sounds.py           # rebuild src/AVARampart/Sounds (standard-library Python only)
```

`Directory.Build.props` sets `TreatWarningsAsErrors`, nullable reference types and implicit usings for every project:
a warning fails the build, so keep it at zero (the xUnit analyzers count too).

## Layout

- `src/AVARampart/Engine/`: the game, with no Avalonia drawing in it.
  - `GameEngine.cs` runs the states (title, attract mode, play, high scores), the phases of a round (`ChooseKeep`,
    `Cannons`, `Battle`, `Repair`, `Tally`) and the fixed-step loop. It holds the walls, craters, territory, keeps
    and cannons, and the player's moves: `ChooseKeep`, `PlaceCannon`, `Fire`, `PlacePiece`, `Rotate`, and `Act`
    (whichever of those the phase calls for). `CountTerritory` is the flood fill that decides what is walled in.
  - `GameEngine.Battle.cs`: the fleet sailing in, ships choosing where to go and firing (with scatter growing over
    distance), barges unloading, raiders marching by distance fields and hacking walls, and balls landing.
  - `Coasts.cs`: `Coast` (land and sea from a shape function, the keeps spread over the land, the distance to the
    shore, the sea gates ships enter by) and `Coast.Ring`, the starting walls. The three coasts are in `Coast.All`.
  - `Units.cs`: `Piece` (the wall pieces and turning), `Keep`, `Cannon`, `ShipSpec` and `Ship`, `Raider`, `Ball`,
    `Effect`, and `Fleet` (who sails in each round, and how tough and how quick to fire).
  - `AttractPilot.cs` is the computer player: the demonstration, the tests' long games and the balance probe. Its
    `Plan` is the wall line it repairs, the home ring with detours round tiles that can't be built on.
  - `InputHandler.cs` reads the gamepad through `ControllerManager.cs` (SDL2). The keyboard and mouse are handled
    event by event in `Views/GameCanvas.cs`.
  - `HighScoreTable.cs`, `InitialsEntry.cs` and `SoundManager.cs` do what their names say.
- `src/AVARampart/Models/Geometry.cs`: the grid (`Field`, 60×40 tiles), `Cell` and `Vec`. The engine works in tiles.
- `src/AVARampart/Views/`:
  - `GameCanvas` fits the fixed 1024×768 screen to the window, runs the 60 Hz timer, and turns clicks, keys and pad
    presses into moves.
  - `GameCanvas.Draw.cs` draws the coast, walls, keeps, cannons, ships, raiders, balls, effects and the cursor for
    each phase.
  - `GameCanvas.Screens.cs` draws the top bar, the footer (help, next piece, the count), the banner, the title, the
    tables and initials.
- `src/AVARampart/Audio/`: the OpenAL Soft audio engine, shared with the author's other AVA games.
- `tests/AVARampart.Tests/`: xUnit v3 with `Avalonia.Headless.XUnit`: gameplay and screenshot tests, and
  `BalanceProbe` (does nothing unless `RAMPART_BALANCE=1`).

## Rules that keep it working

- **Fixed steps.** `GameEngine.Update` runs the game in fixed 1/60 s steps (`Field.Step`), so a seed always plays the
  same game. Draw random numbers from the engine's seeded `_rng`, never `Random.Shared`.
- **Engine first, drawing second.** Gameplay belongs in `Engine/` and `Models/`, where tests reach it without a
  window. `Views/` only reads the game, draws it, and calls the engine's move methods.
- **Walled in means cut off from the edge.** `CountTerritory` floods from every border tile that isn't a wall,
  moving between tiles that share an edge. Walls touching only at their corners still hold, and the map's edge is
  never a wall. Keeps are walled in when all four of their tiles are.
- **Keeps need room.** Every keep has 5 tiles of land on every side (`Coast.Clearance`). The starting ring sits 3
  out, and the computer player can go one tile further round a crater. A test checks every coast.
- **Cannons fire only if walled in at the last count.** `Cannon.Active` is set when a home is chosen and at each
  count, not as walls fall during a battle.
- **Ships stay on the sea.** They sail in straight lines over water (`ClearWater`) and stop rather than run aground.
  A test sails every coast's first fleet and checks it.
- **Balance with the probe.** After changing a number in `Units.cs` (`ShipSpec`, `Fleet`) or the phase lengths, run
  the balance probe with and without `RAMPART_SPREAD`. The gameplay test needs the computer player to hold every
  coast for eight rounds.
- **SDL under one lock.** `ControllerManager` starts, polls and stops SDL only inside `lock (Sdl)`. The tests create
  many handlers in parallel, and unlocked SDL calls corrupt its heap.
- **Audio.** OpenAL Soft through Silk.NET. `Directory.Build.targets` swaps in the official Windows `soft_oal.dll` from
  `Audio/native/`, which needs no Visual C++ runtime. Every `Sfx` needs a `Sounds/<name>.wav` (a test checks), and
  `SoundManager` holds back an effect that played a moment ago. `SoundManager.IsTune` lists the ones played as music.
- **Tests never touch the player's files.** High scores live in the app-data folder (`AVARampart`); tests load the
  table from a fresh folder under the system temp path, and use a silent `SoundManager`.
- **Line endings.** Keep each file's existing line endings (`Engine/ControllerManager.cs` is CRLF).

## Making a change

- Add or update tests with every gameplay change. `dotnet test` must pass, with no warnings.
- If the change shows on screen, refresh the screenshots with the command above, and look at them.
- Update `README.md` (features, controls, the rules and its table, the test list) to match.
- New sounds go into `tools/make_sounds.py`, not as hand-edited WAV files.

## CI and releases

`.github/workflows/build.yml` builds and tests every push. It then publishes self-contained single-file builds for
win-x64/x86/arm64, linux-x64/arm64/arm and osx-x64/arm64. Every run keeps the builds as workflow artifacts. Only pushes
to `main` replace the assets of the `latest` pre-release, and a `v*` tag makes a proper release. After a release it
asks the portfolio site (Harlock123.github.io) to rebuild, if the `SITE_REFRESH_TOKEN` secret is set.
