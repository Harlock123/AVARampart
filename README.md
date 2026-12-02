# AVARampart

[![Build](https://github.com/Harlock123/AVARampart/actions/workflows/build.yml/badge.svg)](https://github.com/Harlock123/AVARampart/actions/workflows/build.yml)

A castle-and-cannon game in the style of the 1990 arcade game Rampart, built with .NET 10 and Avalonia UI. Choose a
keep on the coast and a ring of walls goes up round it. Set your cannons inside the walls, then fight the fleet that
sails in: cutters, galleons, and barges that put raiders ashore. When the shooting stops, the walls are full of holes,
and you have a few seconds to fit wall pieces into the gaps and close the ring before the count. A keep still walled
in at the count holds the coast for another round; none, and a flag is lost.

## Features

- **Three coasts**: **Rocky Bay**, with the sea to the west and a rock offshore; **The Narrows**, a strait between
  two shores, so ships can reach you from either side; and **Lone Isle**, an island with sea all round.
- **Every round has three phases**:
  - **Set cannons** inside your walls.
  - **Battle**: aim and fire on the fleet, leading the ships as they sail.
  - **Repair**: place wall pieces to close the ring, against the clock.
- **Thirteen wall pieces**, from a single stone to crosses, cups and corners. Each can be turned. The next piece is
  shown, so you can plan ahead.
- **Three kinds of ship**: quick **cutters**; **galleons** with a two-gun broadside that take three hits or more;
  and **barges** that land **raiders**, who march on your keep and hack down any wall in their way.
- **Walls that meet at their corners still hold**, as they should. The edge of the map is not a wall.
- **More cannons for more keeps**: your home keep walled in earns two cannons each round, and every other keep you
  wall in earns one more.
- **Ships' shots stray further from afar**, so a keep inland is safer, but no keep is out of range.
- **Craters**: a ship's shot that lands on bare ground scorches it, and nothing can be built there until the count.
- **Three flags**: lose a flag when no keep is walled in, then choose a new home and go on. Lose all three and the
  coast is lost.
- **Attract mode**: leave the title alone for 15 seconds and a computer player defends the coast for you.
- **Top-ten high-score table** with arcade-style initials entry.
- **Mouse, keyboard or gamepad**. **Any window size**: the screen scales to fit, letterboxed.
  **Ctrl+S** saves a screenshot.
- **Synthesised sound**, mixed by OpenAL: cannon booms, splashes, crumbling stone, timber cracking, raiders' horns,
  and short original tunes for the battle, the repair, a lost flag and a lost coast.
- **One self-contained executable** per platform: Windows, macOS and Linux on Intel/AMD and ARM.

## Screenshots

| Title screen | Choosing a home | Setting cannons |
|:------------:|:---------------:|:---------------:|
| ![Title screen](Images/AVARampart-title.png) | ![Choosing a home keep on The Narrows](Images/AVARampart-choose.png) | ![Setting the cannons](Images/AVARampart-cannons.png) |
| The three phases, and the choice of coast. | The ring that will go up, dotted round the chosen keep. | Green where a cannon fits inside the walls. |

| Battle | Raiders ashore | Repair |
|:------:|:--------------:|:------:|
| ![A battle on Rocky Bay](Images/AVARampart-battle.png) | ![Raiders hacking at the walls](Images/AVARampart-raiders.png) | ![Repairing the walls on The Narrows](Images/AVARampart-repair.png) |
| Round 5: balls in the air, both ways, and a galleon to sink. | Raiders at the foot of the wall, hacking at it. | Gaps, craters, and a piece in hand that fits. |

| The count | Defeat | A new high score | The table |
|:---------:|:------:|:----------------:|:---------:|
| ![The count on Lone Isle](Images/AVARampart-tally.png) | ![The coast is lost](Images/AVARampart-defeat.png) | ![Entering initials](Images/AVARampart-initials.png) | ![The high-score table](Images/AVARampart-high-scores.png) |
| Round 3 held: the keep, the land, and two cannons earned. | No keep walled in, and no flags left. | Three initials for a top-ten score. | The new entry flashes. |

The screenshots are made by the tests, which play the game in a real (headless) window; see [Tests](#tests).

## Download and run

Ready-to-run builds for Windows, macOS and Linux, on both Intel/AMD and ARM, are on the
[Releases page](https://github.com/Harlock123/AVARampart/releases/tag/latest). **Latest build** is rebuilt on every
push to `main`. Each download is one self-contained executable: no .NET install is needed.

| Platform | Archive |
|---|---|
| Windows | `AVARampart-win-x64.zip`, `AVARampart-win-x86.zip`, `AVARampart-win-arm64.zip` |
| macOS | `AVARampart-osx-arm64.tar.gz` (Apple silicon), `AVARampart-osx-x64.tar.gz` (Intel) |
| Linux | `AVARampart-linux-x64.tar.gz`, `AVARampart-linux-arm64.tar.gz`, `AVARampart-linux-arm.tar.gz` |

```bash
tar -xzf AVARampart-linux-x64.tar.gz     # or linux-arm64, linux-arm, osx-arm64, osx-x64
./AVARampart
```

On Windows, unzip and run `AVARampart.exe`. On macOS, if Gatekeeper refuses to open it, run
`xattr -d com.apple.quarantine AVARampart` once. Run with `--no-audio` for silence.

**Sound** comes through OpenAL Soft, which is built in for every platform: nothing to install. In a virtual machine
the game detects it and uses a larger audio buffer, so the sound doesn't break up.

**Gamepads** use SDL2, which is bundled for Windows, macOS and Intel/AMD Linux. ARM Linux builds need it installed;
without it the keyboard and mouse still work:

```bash
sudo apt install libsdl2-dev            # Debian / Ubuntu / Raspberry Pi OS
sudo pacman -S --needed sdl2-compat     # Arch / Omarchy
```

## Controls

| Mouse | Action |
|-------|--------|
| **Click** a keep | Make it your home (while choosing) |
| **Click** inside your walls | Set a cannon there (its top-left corner) |
| **Move** and **click** | Aim and fire (in battle): the nearest ready cannon fires |
| **Click** | Place the wall piece (in repair) |
| **Right-click** | Turn the wall piece a quarter |

| Key | Action |
|-----|--------|
| **Arrows** | Move the cursor; in battle, steer the crosshair |
| **Enter**, **Space** or **Z** | Choose, set a cannon, fire, or place the piece |
| **R**, **X** or **Shift** | Turn the wall piece |
| **P** / **Esc** | Pause (Esc while paused quits) |
| **M** | Mute |
| **Ctrl+S** / **Cmd+S** | Save a screenshot to the Pictures folder |

On the title, **Left** / **Right** choose the coast and **Enter** starts.

**Gamepad** (Xbox/PlayStation/Switch Pro): the left stick or D-pad moves the cursor and steers the crosshair; **A**
(or the right trigger) chooses, sets, places and fires, and holding it in battle keeps firing as cannons come ready;
**B**, **X** or **RB** turn the piece; **Start** starts and pauses; **Back** (while paused) quits.

**Entering initials**: type letters, or dial with **Up**/**Down** and accept with **Space**; **Left** / **Backspace** go
back; **Enter** finishes. Gamepad: the D-pad dials and moves, **A** accepts, **Start** finishes.

## The rules

**Choosing** (15 seconds): pick a keep. A square ring of walls goes up round it, three tiles out on every side.

**Setting cannons** (15 seconds): each cannon is 2×2 tiles and must sit on walled-in ground with nothing on it. You
set 3 in the first round, then whatever the last count earned, up to 12 cannons in all. A cannon fires only if it
was walled in at the last count.

**Battle** (20 seconds): the fleet sails in and fires on your walls and cannons. Each click fires the ready cannon
nearest the crosshair. The ball flies in an arc and lands where you aimed it, so lead a moving ship. A cannon
reloads in 2 seconds, and takes three hits before it is destroyed. Sink the whole fleet, raiders and all, and the
battle ends early with a bonus.

| Ship | Hits to sink | Speed | Guns | Points | Arrives from |
|------|:-----------:|------:|------|-------:|--------------|
| Cutter | 1 (2 from round 8) | 2.2 | one shot every 4.5 s | 150 | round 1 |
| Galleon | 3 (+1 every five rounds) | 1.3 | a two-shot broadside every 5.5 s | 400 | round 3 |
| Barge | 2 | 1.8 | one shot every 6.5 s, and three raiders to land | 250 | round 2 |

Speeds are in tiles per second. Ships fire faster each round, and a few more join the fleet. Ships that survive a
battle stay for the next, up to 14 at sea at once. Points rise by 10 a round.

**Raiders** march on your home keep and any keep you hold. When walls are in the way, they hack at the nearest one
and knock out a stone every 4 seconds. A cannonball within a tile of them kills them (75 points). They block
building wherever they stand.

**Repair** (25 seconds, half a second less each round, never under 15): place wall pieces on free land: not on
water, walls, keeps, cannons, raiders or craters. Close a ring round any keep and it lights up.

**The count**: each keep walled in scores 400 (800 for home), and each tile of land inside the walls scores 5. Your
home earns 2 cannons and every other keep 1. Craters are cleared. If no keep is walled in, you lose a flag and choose a
new home, which gets a fresh ring and 2 cannons. Lose all three flags and the game is over.

## Tests

```bash
dotnet test AVARampart.slnx
```

The engine has no UI and runs in fixed 60 Hz steps, so it plays the same at any frame rate, and a seed always plays
the same game. The tests check:
- The coasts: keeps with room for their walls, and sea gates for the ships.
- The ring and the territory count, including walls meeting at their corners and the map's edge not counting.
- Where cannons and wall pieces may go, and that every piece holds together and turns back to itself.
- The cannonballs: hitting where they're aimed, sinking cutters and galleons, scattering raiders, and reloading.
- Ships' shots breaking walls, wrecking cannons and scorching the ground.
- Ships staying on the sea and staying from round to round.
- Barges landing raiders, and raiders marching and hacking.
- The count's points and cannons, lost flags, and the end of the game.
- The attract mode, the high-score table, initials, and the sound files.

A computer player plays whole games in them and must hold every coast for eight rounds.

The screenshot tests draw the real screen in a headless window, and check that clicks choose, set, fire and build.
To refresh the README's pictures:

```bash
RAMPART_SHOTS=$PWD/Images dotnet test tests/AVARampart.Tests --filter ScreenshotTests
```

`RAMPART_BALANCE=1 dotnet test tests/AVARampart.Tests --filter BalanceProbe --logger "console;verbosity=detailed"`
prints how the computer player fares on each coast, round by round. Add `RAMPART_SPREAD=0.6` for a gunner whose shots
stray, as a person's do.

## Building

```bash
dotnet build AVARampart.slnx
dotnet run --project src/AVARampart
```

Needs the .NET 10 SDK. The sounds are made by `tools/make_sounds.py` (standard-library Python):
`python3 tools/make_sounds.py` rewrites `src/AVARampart/Sounds`.

## Project structure

```
AVARampart/
├── AVARampart.slnx
├── src/AVARampart/
│   ├── Engine/
│   │   ├── GameEngine.cs          # States, phases, the player's moves, walls and the territory count
│   │   ├── GameEngine.Battle.cs   # Ships sailing and firing, barges and raiders, cannonballs landing
│   │   ├── Coasts.cs              # The three coasts, their keeps and the starting ring
│   │   ├── Units.cs               # Wall pieces, keeps, cannons, ships, raiders, balls, effects, the fleet
│   │   ├── AttractPilot.cs        # The computer player (demonstration and tests)
│   │   ├── HighScoreTable.cs, InitialsEntry.cs
│   │   ├── InputHandler.cs, ControllerManager.cs  # SDL2 gamepads
│   │   └── SoundManager.cs        # Effects and tunes through OpenAL
│   ├── Audio/                     # The OpenAL engine (from the author's AVABand)
│   ├── Models/Geometry.cs         # The grid, cells and vectors
│   ├── Views/                     # The screen: the coast, ships and walls, the bars, title and tables
│   └── Sounds/                    # The synthesised effects and tunes
├── tests/AVARampart.Tests/        # Gameplay and screenshot tests, and the balance probe
├── tools/make_sounds.py
└── Images/                        # Screenshots
```

## About and licence

AVARampart © 2026 Lonnie Watson, under the [MIT License](LICENSE). It is a fan-made game in the style of an arcade
classic. Its coasts, ships, drawings, sounds and tunes are its own. It is not affiliated with or endorsed by the
owners of the original.

Bundled components keep their own licences: the VT323 font (SIL Open Font License 1.1, by Peter Hull;
`src/AVARampart/Assets/Fonts/VT323-OFL.txt`), OpenAL Soft (LGPL-2.0-or-later; loaded as a separate library;
`src/AVARampart/Audio/native/COPYING-openal-soft.txt`), and the MIT-licensed Avalonia, Silk.NET, NVorbis, NLayer and
SDL2-CS (with SDL2 under the zlib licence).
