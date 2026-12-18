# Paddock Master

Paddock Master is a deterministic, single-player motorsport management
simulation inspired by modern management games and racing strategy.

Build a racing team, recruit drivers, manage staff and facilities, develop car
components, negotiate with sponsors, and compete across a championship season.
The simulation is reproducible: the same seed and command history produce the
same race and management outcomes.

Paddock Master is designed in layers:

- **Core**: domain models, commands, events, seeded random generation, race
  simulation, season state, finances, and persistence.
- **CLI**: a Spectre.Console dashboard and interactive race pit wall.
- **Harness**: repeatable race simulations and SQLite-backed statistical runs.
- **Tests**: deterministic, save/load, race, season, finance, market, and
  management regression coverage.

## Getting started

### Requirements

## System requirements

- **Operating system:** Windows or Linux
- **Architecture:** 64-bit x64
- **.NET:** .NET 8 SDK for building from source or running with `dotnet run`
- **Runtime:** A compatible .NET runtime (the CLI supports major runtime roll-forward to a newer installed runtime)
- **Terminal:** An interactive terminal with ANSI color support for the complete TUI experience
- **Shell scripts:** Bash on Linux or macOS; Command Prompt or PowerShell on Windows

### Run from Windows Command Prompt or PowerShell

From the repository root:

```powershell
.\run.cmd
```

The game opens on the title screen. Choose **Start** and type a team name to
begin a new career, **Load** to pick a saved career, or **Continue** (shown when
you have a save) to resume the most recent one. Press any key to skip the
lights-out intro.

### Run from Linux or macOS

From the repository root:

```bash
./run.sh
```

Pass CLI startup options after the script name, for example:

```bash
./run.sh --ascii
```

### Saved games

Each career is saved in its own slot, named after the team, in
`%APPDATA%\PaddockMaster\saves` on Windows (`~/.config/PaddockMaster/saves` on
Linux). The game saves when you choose **Save team** and autosaves after every
race. Choosing **Exit** in-game asks whether to save if anything has changed
since the last save, then returns to the title screen.

A save is written in full before it replaces the old one, so a crash or power
cut while saving never damages a career. The save before the latest one is
kept beside it as `<team>.json.bak`.

If the game hits an error it can't recover from, it puts any unsaved progress
in a new slot, `<team> (recovered)`, and leaves your last save untouched. It
also writes a crash report to the `logs` folder next to `saves`.

### Run with .NET directly

```powershell
dotnet run --project src/PaddockMaster.Cli/PaddockMaster.Cli.csproj
dotnet run --project src/PaddockMaster.Harness/PaddockMaster.Harness.csproj
dotnet test PaddockMaster.sln
```

The solution contains the Core, CLI, Harness, and test projects.

## Commands

### CLI startup options

| Option | Description | Default |
|---|---|---|
| `--no-color` | Disable ANSI colors in the racing pit wall | Off |
| `--ascii` | Use the ASCII-compatible racing display theme | Off |

Example:

```powershell
.\run.cmd --ascii
```

### Management menu

Management runs in one fixed amber frame the size of your terminal, redrawn
in place so nothing scrolls away. The top bar shows the screen, your team and
budget; under it are the calendar strip, a short team summary, and the action
menu in two columns. Results of each action appear on the status line near the
bottom, typed out like an old terminal.

| Key | Action |
|---|---|
| Arrow keys | Move through the menu (Left/Right jump between columns) |
| Enter | Choose |
| `?` | Help |
| Esc | Back, or jump to Exit on the home screen |

Menu colours tell options apart: bright amber for screens to look at, green
for moves that push the season on (start season, practice, race), plain amber
for team decisions, and dim for save and exit. Choices and numbers (R&D split,
salary, contract length) are picked inside the frame; Esc cancels.

Use **View** to open a screen. Long screens scroll with Up/Down and
PageUp/PageDown, and Left/Right move to the previous or next screen:

- Team Overview
- Season Calendar
- Drivers
- Driver Market
- Staff
- Car Ratings
- Facilities
- Component Development
- Finances
- Sponsors
- Objectives
- Championship

**Season calendar** in the menu jumps straight to the calendar. It lists
each round's circuit, country, laps, status (DONE / NEXT / UPCOMING), your
drivers' finishes, the winner, and the points your team scored. Before the
season starts it shows a preview of the rounds ahead. The home screen shows a
two-line calendar strip: circuit codes on top, your best finish (or NEXT)
beneath, and your season points on the left.

After a race the classification opens as a page with your drivers marked and
the points each place scored; the career is saved automatically.

The race screen and help use the same amber look. Colours that carry meaning
stay: tyre compounds, flags, sector colours, and green/red for good and bad.
`--no-color` turns all colour off.

Management actions include advancing game phases, allocating R&D, upgrading
facilities, starting or advancing development, signing and releasing drivers,
running practice, and starting or completing season events.

### Racing pit-wall commands

The race display accepts typed commands. Press Enter to submit a command.

| Command | Purpose |
|---|---|
| `pit [1\|2] now [tyre]` | Call a car for an immediate pit stop |
| `pit [1\|2] in <laps> [tyre]` | Schedule a pit stop |
| `pit cancel [1\|2]` | Cancel a pending pit call |
| `pace [1\|2] <mode>` | Set push, standard, conserve, tyre-save, or fuel-save pace |
| `batt [1\|2] <mode>` | Set harvest, balanced, attack, or defend battery deployment |
| `fuel [1\|2] <mode>` | Set lean, standard, or rich fuel mixture |
| `attack [1\|2]` | Set battle mode to attack |
| `defend [1\|2]` | Set battle mode to defend |
| `orders <swap\|hold\|letthrough>` | Configure team orders |
| `radio <1\|2> <option>` | Reply to a driver radio prompt |
| `speed <1\|2\|4\|8>` | Change race simulation speed |
| `pause` / `resume` | Freeze or restart the race clock (type in full) |
| `skip` | Skip to the race finish |
| `help [topic]` or `? [topic]` | Open the help overlay (pauses the race) |

Examples:

```text
pit 1 now hard
pace 1 push
fuel 2 lean
orders hold
speed 4
```

### Racing display keys

Commands are typed. Letters are never shortcuts, so typing a command can't
trigger anything by accident. When the car number (`[1|2]`) is left out of a
command, it applies to the selected car, shown in the prompt as `CAR 1 >`.

These keys work at any time:

| Key | Action |
|---|---|
| `F1` | Focus Pit Wall |
| `F2` | Focus Timing |
| `F3` | Focus Telemetry |
| `F4` | Focus Strategy |
| `F5` | Focus Weather |
| `F6` | Pause or resume the race |
| `Tab` | Switch display focus |
| `Up` / `Down` | Recall previous commands |
| `Esc` | Clear typed command |

These keys only act on an empty command line; while you are typing they are
ordinary characters:

| Key | Action |
|---|---|
| `1` / `2` | Select car |
| `+` (or `=`) / `-` | Step the selected car's pace up or down (conserve, standard, push) |
| `Space` | Pause or resume the race |
| `?` | Open the help overlay |

### Help

Help is available from the management menu (**Help**) and during a race
(`?` on an empty command line, or `help <topic>`). It covers the race keys
and commands, every pit-wall panel and timing column, strategy terms such as
the pit window and undercut, the management screens, the calendar, scoring,
and a glossary. In a race, help pauses the clock and closing it puts the
pause back the way it was. Inside help: Up/Down to choose or scroll, Enter to
open, Backspace for the topic list, Esc to close. `help gap` or `help tyre
age` jumps straight to a glossary term.

The text lives in `content/help.json`; each line is at most 74 characters so
it fits an 80-column screen.

## Racing TUI

### Race pacing

The race advances one sector at a time, three sectors per lap. At `speed 1`
each sector takes 10 seconds (30 seconds per lap); `speed 2`, `4`, and `8`
divide that. Commands take effect from the next sector. A pit call made with
`pit now` is served when the car completes the lap it is on, so a call made
before the car finishes sector 3 still boxes this lap. `pit in <n>` boxes at
the end of the lap `n` laps after that one. Once the next sector begins, a
call cannot be cancelled.

The racing interface is a live terminal display with timing, telemetry,
strategy, weather, race controls, and commentary. It supports normal color
rendering and `--ascii` or `--no-color` modes for constrained terminals.

```text
+---------------- PADDOCK MASTER PIT WALL ----------------+
| LAP 12 / 20        STATUS: GREEN        SPEED: 4x       |
|                                                         |
| POS  DRIVER / TEAM                 GAP     TYRE  PACE   |
|  1  Northstar #1                  LEAD    MEDIUM PUSH  |
|  2  Apex Racing #8               +1.2     HARD STD     |
|  3  Silverline #3                +3.8     SOFT PUSH    |
|                                                         |
| TIMING | TELEMETRY | STRATEGY | WEATHER                 |
| Tyres: 61%  Fuel: 28%  Battery: BALANCED                |
| Next pit: LAP 16  Compound: HARD                         |
|                                                         |
| > pit 1 in 4 hard                                       |
+---------------------------------------------------------+
F1 Pit Wall  F2 Timing  F3 Telemetry  F4 Strategy  F5 Weather
```

### Terminal sizes

The pit wall picks a layout from the terminal size:

| Size | Layout |
|---|---|
| 140x42 and larger | Wide: every panel, including battles |
| 110x32 and larger | Standard: timing, car, strategy, weather, telemetry, commentary, radio |
| 80x24 and larger | Compact: status bar, timing, selected car, strategy, radio, command line |
| Smaller than 80x24 | A message asking you to resize |

In the compact layout the timing table always shows the leader and your cars,
then the cars nearest yours. The F2–F5 focus screens give the full timing,
telemetry, strategy, and weather views at any size.


The schematic above shows the layout concept. The live TUI adapts to terminal
width and uses the active race's real timing and telemetry data.

## Current features

- Seeded, reproducible Core simulation independent of the CLI
- Team creation and JSON persistence
- Deterministic 20-car qualifying and race simulation
- Tyre degradation, fuel, pace, battery, failures, and overtaking models
- Live pit-wall race display with replayable command history
- Ten-event championship calendar, points, standings, and season evaluation
- Team objectives and constructors' championship targets
- Budgets, transaction history, recurring costs, sponsors, and bankruptcy
  detection
- Staff attributes, facility levels, R&D allocation, and attributed car
  modifiers
- Practice sessions with deterministic race-weekend bonuses
- Driver contracts, market recruitment, releases, wages, and expiry
- AI-controlled league teams with deterministic finances, R&D, recruitment,
  lineups, and race entries
- Harness runs for race and R&D win-rate comparisons

## Upcoming features

The next development priorities are:

- Multi-season progression and changing regulations
- Deeper staff progression, facility management, and contract negotiations
- Expanded sponsor objectives and financial strategy
- Additional race-weekend decisions beyond the core pit-wall commands
- More sophisticated AI management and championship strategy
- Improved TUI layouts and broader terminal compatibility
- Optional graphical engine evaluation for a future GUI

Some items from the longer roadmap are intentionally deferred behind the core
season, finance, R&D, and AI systems.

## Architecture and documentation

- TUI evaluation: [docs/milestone-2-tui-evaluation.md](docs/milestone-2-tui-evaluation.md)
- Engine spike: [docs/milestone-2-engine-spike.md](docs/milestone-2-engine-spike.md)
- WebGL feasibility: [docs/milestone-2-webgl-feasibility.md](docs/milestone-2-webgl-feasibility.md)
- Code interactions: [docs/code-interactions.mmd](docs/code-interactions.mmd)
- CLI and Core gaps: [docs/cli-core-gaps.md](docs/cli-core-gaps.md)
- Pit-wall notes: [docs/cli-pitwall-notes.md](docs/cli-pitwall-notes.md)
