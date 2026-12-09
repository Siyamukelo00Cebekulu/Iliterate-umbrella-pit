---
description: Implement the live F1-style pit wall race screen in the PaddockMaster CLI

---

# Task: implement the live pit wall race screen (CLI)

You are implementing the **live race screen** of the PaddockMaster CLI. It should feel like a professional F1 pit wall: dense, readable, instrument-like, and driven entirely by data from the game core. The player acts as team principal / race engineer on race day.

Read this whole file before writing code. Work in the order given in **Implementation order**, stop after each step, build, run tests, and summarise what you did before continuing.

## 1. Non-negotiable architecture rules

1. **The CLI contains no game logic.** It renders snapshots and events from the core and sends commands to it. No calculations of gaps, tyre wear, fuel, probabilities, or pace in the CLI. Formatting and unit conversion only.
2. **The core never touches the wall clock.** The CLI decides how fast ticks are released. Core `Step()` advances the sim by one **sector tick** (three per lap).
3. **Information is filtered per team.** The CLI only reads the player team's `RaceView`. For rival cars show only public timing-screen data. Anything hidden or estimated must be visually marked as estimated (`~` prefix and a `±` range) or shown as `--`. Never reach into core internals to get more.
4. **Commands are queued, never applied directly.** The CLI submits a command and shows the result (accepted, queued with the tick it takes effect, or rejected with a reason). Commands are logged with their tick stamp by the core so replays work.
5. **No pausing mid-race.** Provide speed control (1x, 2x, 4x, 8x) and skip-to-end only.
6. **Commentary is presentation.** It uses its own seeded RNG stream. Picking a phrase must never consume simulation randomness.
7. **No fabricated data.** If the core does not provide a field a panel needs, show `--`, add a `TODO(core)` comment, and list it in `docs/cli-core-gaps.md` at the end. Do not invent values in the CLI.
8. **Render loop and input loop are separate.** Input must never block rendering, and rendering must never block input.

## 2. Before you start

- Inspect the repo. Respect the existing solution layout (`PaddockMaster.sln`, .NET 8) and naming. The type names below are *proposals*; map them to the real core types if equivalents exist, and create CLI-side view-models for the rest.
- Use **Spectre.Console** (`Layout`, `Live`, `Table`, `Panel`, `BarChart`, `Markup`). Add the package if missing. Inject `IAnsiConsole` everywhere so panels can be tested with `TestConsole`.
- Write down your assumptions in a short `docs/cli-pitwall-notes.md` before coding.

## 3. Data contracts the CLI expects

Adapt to the actual core. The CLI maps core types to pure view-models in a mapper layer, which is unit tested without any console.

```csharp
public interface IRaceSession
{
    RaceView GetView(TeamId team);              // filtered snapshot for this team
    IReadOnlyList<RaceEvent> DrainEvents();     // events since last call
    CommandResult Submit(RaceCommand command);  // queued; applied at next valid tick
    void Step();                                // advance one sector tick
    bool IsFinished { get; }
}
```

`RaceView` must provide (or the gap list in section 12 must record what is missing):

| Area | Fields |
|---|---|
| Session | lap, total laps, race time, phase (Formation, Racing, SafetyCar, VSC, Red, Finished), flag state, pit lane open/closed |
| Every car | position, car number, driver code and name, team, gap to leader, interval to car ahead, last lap, best lap, S1/S2/S3 with colour class (overall best, personal best, slower), tyre compound and age, stops, pit status (OnTrack, PitIn, InPit, PitOut), position delta since start |
| Own cars (detailed) | tyre wear and temperature per corner, fuel mass and laps of fuel, fuel mix mode, engine/brake/gearbox health and temperatures, damage, battery state of charge and deployment mode, pace mode, current stint plan, telemetry (latest sample plus last-lap series), obedience/mood hints |
| Estimates (own cars) | tyre cliff window, pit window, undercut/overcut projection, rejoin position and traffic, fuel margin to finish, overtake/defend probability. Each as value plus ± range plus confidence |
| Weather | air and track temperature, wind, humidity, track wetness (Dry, Damp, Wet), grip index, rain probability now and a forecast per lap with confidence |
| Events | `SectorCompleted`, `LapCompleted`, `Overtake`, `PitIn`, `PitOut`, `Incident`, `SafetyCarDeployed`, `SafetyCarEnding`, `FlagChanged`, `WeatherChanged`, `FastestLap`, `DriverRadio`, `EngineerMessage`, `CommandAccepted`, `CommandRejected`, `RaceFinished`, each with lap, sector, importance 1 to 5, and involved cars |

## 4. Screen layout

Default target is **140 columns by 42 rows**. Detect size at startup and on resize and choose a layout:

- **Wide (>= 140 x 42):** the full pit wall below.
- **Standard (>= 110 x 32):** leaderboard shows fewer columns, telemetry collapses to one line, commentary and radio stack vertically.
- **Too small:** show a single message asking for a larger terminal. Never crash or garble output.

```
┌ PADDOCK MASTER ─ Round 7 · Harlow Park ───────────────────────────────────────────────────────────────────────────────────────────────────────┐
│ LAP 23/52 ▓▓▓▓▓▓░░░░░░  0:34:12   ● GREEN   AIR 21° TRK 34°   DRY → RAIN 40% L33 (med)   SPEED 2x   FASTEST 1:30.912 OKO L19                     │
├─ TIMING ──────────────────────────────────────────────────────────────────┬─ CAR 1 · HALE · P7 ───────────────────────────────────────────────┤
│ P  #  DRV  TEAM   GAP     INT     LAST      BEST     S1   S2   S3  T  AGE │ TYRES  FL 62% FR 58%   FUEL  +1.2 laps  (burn 1.84 kg/lap)       │
│ 1  4  VAN  APX    --      --      1:31.482  1:30.998 ▲    ■    ■   M  14  │        RL 49% RR 51%   MIX   STD                                 │
│ 2  11 OKO  NVA    +2.1    +2.1    1:31.390  1:30.912 ■    ▲    ▲   M  14  │ TEMP   102 99 / 97 98  BATT  ████████░░ 78%  ATTACK              │
│ 3  7  REY  FLX    +4.8    +2.7    1:31.801  1:31.200 ■    ■    ■   H   9  │ CLIFF  ~L27-30 (±2)    PACE  STD         ENG 92%  BRK 81%        │
│ ...                                                                       ├─ STRATEGY ────────────────────────────────────────────────────────┤
│►7  22 HAL  YOU   +21.4   +1.9    1:32.210  1:31.540 ■    ■    ■   H  23  │ WINDOW  L25-L28 (±1)   NEXT  HARD→SOFT                            │
│ 8  31 MOR  KIT   +23.3   +1.9    1:32.101  1:31.600 ■    ■    ▲   M  16  │ BOX NOW  rejoin ~P11, traffic MED   UNDERCUT vs MOR  ~+0.6s       │
│►9  9  BRA  YOU   +29.0   +3.3    1:32.870  1:31.900 ■    ■    ■   S  23  ├─ BATTLE ──────────────────────────────────────────────────────────┤
│ ...                                                                       │ AHEAD  MOR  +1.9  closing 0.15 s/lap  PASS ~35% (±10)             │
│                                                                           │ BEHIND BRA  +2.3  closing 0.05 s/lap  THREAT ~10%                 │
├─ TELEMETRY · HALE ────────────────────────────────────────────────────────┼─ WEATHER ─────────────────────────────────────────────────────────┤
│ SPD 287  GEAR 7  RPM 11.4k  THR ▇▇▇▇▇▇▇ 100%  BRK ░░░░░░░ 0%             │ WET: DRY  GRIP 1.00  WIND 12 km/h NW  HUM 48%                      │
│ Speed L22  ▁▂▃▅▇█▇▅▃▂▁▂▄▆█▇▅▃▂▁▃▅▇                                        │ Next 20 laps  ░░░░░░▒▒▒▒▓▓▓▓▓▒▒░░  rain peak ~L35 (med confidence)   │
├─ COMMENTARY ──────────────────────────────────────────────────────────────┼─ RADIO & ENGINEER ────────────────────────────────────────────────┤
│ 23:12  Hale takes P7 from Moreau into turn 4, clean move on the brakes.   │ 23:08 HALE ►  "Rears are going off. How long do I have?"  [reply] │
│ 23:05  Okoro sets fastest lap, 1:30.912.                                  │ 22:51 ENG  ►  Rain chance rising to 40% in 10 laps (med).         │
├───────────────────────────────────────────────────────────────────────────┴───────────────────────────────────────────────────────────────────┤
│ SC deploys → pit lane OPEN │ > pit 1 in 3 soft_                              [1/2]car [P]it [+/-]pace [B]att [F]uel [T]eam [S]peed [Tab]focus │
└───────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

The wireframe is illustrative. Match the structure, not the exact characters. Panel names, order, and information density matter.

Additional **focus screens** (switch with `Tab` or `F1` to `F5`): `F1` Pit wall (default), `F2` Full timing (all columns, all sectors), `F3` Telemetry (selected car, large traces), `F4` Strategy and pit simulator, `F5` Weather and race control log.

## 5. Feature specifications

Implement each as a panel or part of a panel, backed by its own view-model and renderer.

| Feature | Where | What to show and how it behaves |
|---|---|---|
| **Race progression** | Header | Lap x/y with progress bar, race time, session phase, flag state, speed multiplier. At the end show a classification screen (positions, gaps, points, fastest lap, your cars' summary) and then return to the dashboard. |
| **Live leaderboard** | Timing panel | One row per car. Columns: position, number, driver code, team, gap, interval, last lap, best lap, S1/S2/S3, tyre, age, stops, pit status, position delta, battery %, pace mode (own cars). Own cars highlighted and always visible, even when scrolled. Rows reorder only on lap or sector completion. Brief highlight when a position changes. |
| **Lap and sector times** | Timing, F2 | Sector cells coloured purple (overall best), green (personal best), yellow (slower). Always pair colour with a symbol (▲ best, ■ normal) so it works without colour. F2 adds the last 5 laps for the selected car with deltas to best. |
| **Tyre degradation** | Car panel | Wear % and temperature per corner, compound letter and age, expected cliff window as `~Lx-Ly (±n)`, and a coloured warning when inside the cliff window. Rivals show compound and age only. |
| **Pace commands** | Car panel, command line | Modes `push`, `std`, `conserve`, `tyresave`, `fuelsave`. Show the active mode and a one-line effect hint from the engineer (such as "~+0.3 s/lap, tyre wear +15%"). Hint values come from the core estimate, not the CLI. |
| **Pit stop decisions** | Strategy panel, F4 | Pit window, planned compound, stop count, "box now" projection (rejoin position, traffic level, time lost), undercut/overcut projections against nearby rivals. Commands `pit`, `pit in <n> [compound]`, `pit cancel`. Show a pending-call indicator (`BOX IN 3 · HARD`) in the row and the header. |
| **Overtaking** | Battle panel | Car ahead and car behind: interval, closing rate, laps to catch, estimated pass chance or threat with a ± range. Commands `attack` and `defend` per car. Overtake events produce commentary and highlight the row. |
| **Text commentary** | Commentary panel | Short readable lines with lap and time stamps. Flood control (see section 8). Always show events involving your own cars. |
| **Driver radio** | Radio panel | Driver messages, engineer messages, and race control notices, tagged and colour-coded. A message needing a reply shows `[reply]` and an unread counter. Replies via `r <car> <quick-option>` using numbered quick options. Obedient or refused orders come back as radio lines. |
| **Fuel management** | Car panel | Fuel mass and laps of fuel, burn per lap, margin to finish (`+1.2 laps` or `-0.4 laps ⚠`), and fuel mix mode `lean`, `std`, `rich`. Commands `fuel lean|std|rich`. Warn when margin is negative at current mix. |
| **Safety car and incidents** | Header, race control log | Persistent flag banner for yellow, SC, VSC, red. Pit lane status. Incident log with lap, cars, and outcome (retired, damage, penalty if the core has them). While SC or VSC is active, the Strategy panel shows the time saved by pitting now versus green. |
| **Battery deployment** | Car panel, leaderboard | State of charge bar, deployment mode `harvest`, `balanced`, `attack`, `defend`, and an indicator when boost is available. Command `batt <mode>`. Keep wording generic ("battery", "deployment") and do not hard-code any real regulation names. |
| **Detailed telemetry** | Telemetry panel, F3 | Speed, gear, RPM, throttle, brake, engine/brake/tyre temperatures, and a sparkline of the last lap built from core-provided samples. If the core only gives per-sector aggregates (average, top, minimum speed), show those and do not synthesise a trace. |
| **Weather simulation** | Header, weather panel, F5 | Air and track temperature, wind, humidity, wetness state, grip index, current rain probability, and a forecast bar for the next ~20 laps with a confidence label. Engineer advice lines when a tyre change is likely worthwhile. Weather changes also raise an event for commentary and radio. |

## 6. Visual language

- **Timing colours:** purple = overall best, green = personal best, yellow = slower. White for neutral.
- **Tyres:** S red, M yellow, H white, I green, W blue. Always show the letter, never colour alone.
- **Flags and banners:** green normal, yellow caution, SC and VSC in a bold highlighted banner, red flag in red.
- **Own cars:** accent colour and a `►` marker.
- **Estimates:** `~` prefix and `±` range, dimmed style. Exact values are plain.
- **Warnings:** a `⚠` plus colour, only for conditions that need action (tyre cliff close, negative fuel margin, low battery during a battle, pit window open).
- **Themes:** centralise every colour and symbol in a `Theme` class. Provide `--no-color` and `--ascii` modes that replace block characters and box drawing with ASCII, and keep every meaning readable without colour.
- Keep rows to a fixed width so the board does not jitter. Right-align numeric columns.

## 7. Input and commands

Hotkeys act on the **selected car** (`1`/`2` switches). Everything is also available through a typed command line at the bottom.

| Hotkey | Action |
|---|---|
| `1` `2` | Select car |
| `P` | Open pit prompt (compound, laps from now) |
| `+` `-` | Pace mode up and down |
| `B` | Battery mode cycle |
| `F` | Fuel mix cycle |
| `T` | Team orders menu (swap, hold, let through) |
| `R` | Reply to the oldest unread radio message |
| `S` | Cycle speed 1x, 2x, 4x, 8x |
| `Tab`, `F1`-`F5` | Switch focus screen |
| `Q` | Skip to end (with confirmation) |

Command grammar, case-insensitive, with unambiguous prefixes accepted:

```
pit [car] [now | in <laps>] [soft|medium|hard|inter|wet]     pit cancel [car]
pace [car] push|std|conserve|tyresave|fuelsave
batt [car] harvest|balanced|attack|defend
fuel [car] lean|std|rich
attack [car]      defend [car]
orders swap | hold | letthrough
radio <car> <option number>
speed 1|2|4|8      skip
```

Behaviour:
- Parse with a **pure, unit-tested parser** returning a `RaceCommand` or a parse error with a hint.
- After submit, show the core's result on a status line for several seconds: `ACCEPTED, applies lap 24 S1`, or `REJECTED: pit entry already passed`.
- Radio delay is core-controlled. The CLI shows `SENT` then `ACKNOWLEDGED`, or `REFUSED` with the driver's line.
- Invalid input never throws. Show a hint and keep the race running.

## 8. Pacing, rendering and commentary

**Pacing.** A `RacePacer` releases `Step()` calls at a rate from the speed setting (1x is about 10 real seconds per lap, so about 3.3 s per sector; 2x, 4x, 8x scale from there). It uses a monotonic timer, is independent of render frequency, and is fully unit testable with a fake clock.

**Render loop.** Render at about 8 to 10 fps with Spectre `Live`. Rebuild only panels whose view-model changed. Avoid `Clear()` flicker. Handle resize. Restore the cursor and console state on exit, including on Ctrl+C.

**Input loop.** A separate task reads `Console.ReadKey(intercept: true)` and posts to a thread-safe queue. The main loop drains it.

**Commentary service.**
- Input: `RaceEvent` plus a small context (positions, tyre ages, championship stakes). Output: a text line.
- Templates live in `Content/commentary.json`: several variants per event type, with placeholders such as `{driver}`, `{rival}`, `{turn}`, `{gap}`.
- Own seeded RNG stream, separate from the sim.
- Importance score 1 to 5. Always show events involving your cars. If more than N lines arrive in one tick, drop or merge the lowest-importance ones.
- Keep a ring buffer of the last 200 lines. The panel shows the newest, with scrollback on `PgUp`/`PgDn`.
- Never repeat the same template back to back for the same event type.

**Radio service.** Driver messages are produced from core events plus the driver's mood and tyre state. Messages that need replies carry quick options (for example: `1 Box this lap`, `2 Stay out`, `3 Manage the tyres`).

## 9. Suggested structure

Adapt to the existing layout.

```
src/PaddockMaster.Cli/RaceDisplay/
  Session/        RaceScreenHost, RacePacer, InputPump
  ViewModels/     HeaderVm, TimingVm, CarPanelVm, StrategyVm, BattleVm, TelemetryVm, WeatherVm, RadioVm
  Mapping/        RaceViewMapper (core -> view-models, pure)
  Panels/         one renderer per panel (view-model -> Spectre renderable)
  Layouts/        WideLayout, StandardLayout, TooSmallLayout, FocusScreens
  Commands/       CommandParser, CommandFeedback, HotkeyMap
  Commentary/     CommentaryService, templates loader, importance filter
  Theme/          Theme, Symbols, AsciiTheme
tests/PaddockMaster.Cli.Tests/RaceDisplay/...
```

## 10. Implementation order

Stop after each step: build, run tests, summarise, then continue.

1. **Skeleton and layout.** Host, layout switching by terminal size, theme, header and empty panels driven by a fake `IRaceSession`. *Done when:* the wide and standard layouts render with sample data and the too-small message works.
2. **Leaderboard and race progression.** Timing panel with all columns, sector colouring, own-car highlighting, header status, and the pacer with speed control. *Done when:* a fake or real session advances live at 1x to 8x without flicker.
3. **Car panel, strategy, battle.** Tyres, fuel, battery, pace mode, pit window and projections, battle estimates with estimate styling. *Done when:* every own-car value on the wireframe is populated from the view-model, and rival hidden data never appears.
4. **Command line and hotkeys.** Parser, queue submission, feedback line, pending pit indicators. *Done when:* every command in section 7 round-trips against a fake session and the parser has tests for valid, ambiguous, and invalid input.
5. **Commentary and radio.** Templates, importance filtering, separate RNG, quick-reply flow. *Done when:* a recorded event stream produces identical commentary on every run with the same commentary seed, and floods are filtered.
6. **Safety car, incidents, weather, telemetry.** Flag banner, race control log, SC pit hint, weather forecast bar, telemetry sparkline or sector aggregates. *Done when:* a scripted event stream shows each state correctly.
7. **Focus screens and end-of-race classification.** F2 to F5 and the result screen. *Done when:* the full flow runs from the grid to the chequered flag and back to the dashboard.
8. **Hardening.** Resize, Ctrl+C cleanup, `--no-color` and `--ascii`, Windows Terminal and Linux terminal checks, and `docs/cli-core-gaps.md`.

## 11. Testing

- **Unit tests:** command parser, `RaceViewMapper`, view-model formatting (gaps, lap times, `~` and `±` estimates), pacer with a fake clock, commentary selection and filtering.
- **Snapshot tests:** render each panel with `TestConsole` at fixed widths and compare against committed snapshots. Cover standard, wide, no-colour, and ASCII modes.
- **Information-leak test:** feed a `RaceView` containing hidden rival data and assert none of it is rendered.
- **Architecture test:** `PaddockMaster.Cli` may reference Core abstractions, but Core must not reference Cli.
- **Soak test:** run a full fake race at 8x and assert no exceptions and no unbounded memory growth.

## 12. Do not

- Do not compute race values in the CLI, and do not invent missing telemetry.
- Do not use `Thread.Sleep` in the render loop, and do not block on input.
- Do not use `Console.Clear()` per frame.
- Do not convey meaning by colour alone.
- Do not use `System.Random` for anything that affects the simulation.
- Do not hard-code real team, driver, or regulation names.
- Do not add dependencies beyond Spectre.Console (and test libraries) without asking.

## 13. Definition of done

- All 15 features in section 5 are visible and working on the F1 screen or a focus screen.
- A full race runs live at 1x to 8x with player commands changing the outcome, driven by the real core.
- The same seed and the same stamped commands reproduce the same race, the same leaderboard, and the same commentary.
- Snapshot, parser, leak, and architecture tests pass on Ubuntu and Windows in CI.
- `docs/cli-core-gaps.md` lists every `TODO(core)` with the field, panel, and proposed type.
