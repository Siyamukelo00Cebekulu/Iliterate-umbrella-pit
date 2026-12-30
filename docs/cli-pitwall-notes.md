# Pit wall CLI implementation notes

- Implement one prompt step at a time; Steps 1 through 6 are complete. Step 7 focus-screen and classification rendering is implemented, but the live pit-wall flow is not yet connected to the main-menu race path.
- Keep the new race-display contracts and renderers in the CLI. `Guid` is the current team identifier, and race commands/events map to the existing Core types where possible.
- The Core currently advances races by lap and does not expose a filtered `RaceView`, sector timing, gaps, or tyre/battery telemetry. Steps 1 and 2 use test fakes for view data; unavailable race values remain `--` rather than being inferred.
- Core `RaceSimulation.Step()` advances one sector (`RaceSimulation.SectorsPerLap` = 3); `StepLap()` runs to the end of the lap in progress. `ScheduledRaceCommand.ApplyAtTick` is a sector tick. Pit requests are served as the car completes its lap. `RacePacer` runs one `IRaceSession.Step()` per sector, 10 seconds per sector at 1x (30 seconds per lap), accumulating race time in 50 ms slices so pause freezes mid-sector and speed changes apply immediately. Pause is CLI-side (`PitWallCommandController.IsPaused`): Space or F6. When the leader starts the last lap, a race faster than `PitWallCommandController.FinalLapSpeed` (2x) drops to it once, so the finish is watched rather than missed at 8x (`SlowForFinalLap`); the player may raise it again. At the flag the classification stays up until a fresh key (`PitWallScreenHost.WaitAtFlag`, off when input is redirected). A pit call whose box lap is the last lap is rejected: the stop would be served at the flag.
- Step 3 defines own-car, pit-strategy, and battle view models. Missing tyre/fuel/battery/power-unit state and pit/battle projections remain nullable; renderers display `--` unless a complete estimate (value, range, confidence) is supplied.
- Step 4 adds a pure parser for the pit-wall command grammar, CLI command intents, hotkey mapping, submission feedback, and pending-pit status. `IRaceSession` accepts those intents so a real adapter can map them to supported Core commands or reject unsupported operations explicitly.
- Step 5 adds seeded commentary from the existing `RaceEvent` types, template content, importance-based flood control, and a bounded history. The radio renderer consumes filtered message view data and quick-reply options; Core currently has no driver-radio or engineer-message events, so the CLI does not invent any.
- Step 6 adds weather, telemetry, and race-control view contracts and rendering. Weather and forecasts display only supplied values; telemetry uses supplied samples or sector aggregates; race-control logs show supplied events. Safety-car pit savings are displayed only when a safety-car/VSC flag and a complete estimate are supplied. Core currently exposes none of these data sources, so these panels remain placeholders in the live application until Core provides the data.
- Step 7 adds F1-F5 focus switching and focused timing, telemetry, strategy/battle, and weather views (since replaced: see Screens below). The host exposes `HandleFocusHotkey`; a separate input loop must pass key events to it. A finished `RaceView` displays its supplied classification. `Program` already displays season-race results and returns to the dashboard after confirmation; however, the pit-wall host is not wired into that flow because the CLI has no concrete `IRaceSession` adapter that maps the live Core race state and results to `RaceView`.
- Step 8 keeps terminal dimensions sampled for each render, supports cancellation through `RunAsync` and Ctrl+C through `RunUntilInterruptedAsync`, and verifies no-color/ASCII output. `--no-color` configures the app's Spectre console; `--ascii` is parsed into pit-wall theme options for host construction. The CI build/test matrix runs on Ubuntu and Windows; interactive terminal resize and Ctrl+C behavior should still be smoke-tested in Windows Terminal and a Linux terminal. Core data contracts not yet available are listed in [cli-core-gaps.md](./cli-core-gaps.md).
- The pit-wall host supports live updates, but the existing dashboard and demo race viewer remain unchanged until the later integration steps.
- Use the existing Spectre.Console 0.57.2 package and its matching TestConsole package for renderer tests.
- Layouts: `PitWallLayoutSelector.Fits` only checks the 80x24 minimum; both views then fit themselves to the terminal. `PitWallScreenRenderer.Panels.cs` holds what the views share (status line, order line, text fitting) and the small panels beside the map; every line is cut to its panel width so fixed-height regions never overflow. `SelectVisibleTimingRows` keeps the leader and player cars when the field does not fit.
- `RaceSimulationSession.GetView()` is read-only. Commentary, driver radio, and engineer advice are produced in `ProcessRaceProgress()`, which runs at session start, after every `Step()`, and after skip-to-end. `DrainEvents()` only returns events not returned before. A radio message counts as new for one lap (three sector ticks) after it arrives; a question counts as unread until it is answered or withdrawn.
- Weather tyre calls come from Core (`RaceSimulation.GetWeatherTyreCalls`): the tyre is chosen for the wetness the forecast leads to over the next six laps, and there is no call when the stop would not win its time back. The session repeats an unanswered call every lap (replacing the old one), waits three laps after "Stay out", and withdraws a call whose reason or pit window has gone. A pace order never answers a tyre call. A dry stop is asked for on the best lap (`RecommendedPitLap`), not when the pit window opens: at half distance at Silverstone, stopping on the first ask used to gain 6s and now gains 10s. Turning down one kind of stop call also holds back the other for three laps.
- `CommandFeedback` answers an order by repeating it in plain words; the answer clears after three sectors (`PitWallCommandController.ExpireFeedback`), except the question before quitting.
- Orders: Enter opens `OrderMenu` on the order line, so nothing on screen moves; it is the only way to give most orders, as nothing can be typed. Its lists are rebuilt every frame from the view, and each choice ends in order words (`pit in 3 hard`) that `CommandParser` reads, so the menu holds no rules of its own. A letter with no meaning shows `OrderMenu.NoTyping`. If the choices of an open list change, it goes back to the first list, so Enter never picks something the player has not seen. Practice and qualifying have the same menu with their own orders. Closed, the line says how to open the menu and what it holds (`DrawClosed`).
- Decisions have one place: `DecisionBar`, drawn into the top edge of the order panel on F1, F2 and the session screens (`PitWallScreenRenderer.OpenDecision`, `SessionScreenHost.BoxQuestion`). That row is a plain border otherwise, so nothing moves when a question opens. The answers on Y and N are buttons (`Theme.Answer`); a narrow bar drops the reason first, and the radio panel has it along with any middle answer. Black on a bright colour is written as `rgb(0,0,0)`: terminals draw bold palette black as grey, which cannot be read. The question before quitting comes before an engineer's.
- F1 keeps position, gap, tyres, the plan and the next decision (`NextDecision`). Air and track temperature, humidity, wind, undercuts, tyre wear rates and pit loss are on F2 only: `WallStrategy` and `WallWeather` take `summary: true` on the F1 board.
- While a tutorial is not finished its card keeps its rows, between two steps too (`TutorialCard.BuildBetween`), so the screen above never changes size. In the sessions a block whose rows need a heading (`Labelled`) shows it or is left out.
- `Theme.PercentBar` is half a line high so stacked bars never merge. `Theme.Muted` is a colour of its own with at least 4.5 to 1 contrast (`ThemeTests`), not the terminal's dim.
- Y and N answer the open question (first and last option), for the selected car first and otherwise for the car that asked; Reply in the menu follows the same rule. While leaving the race or a qualifying box is waiting to be confirmed, they answer that instead.
- Tutorial cards can reword themselves (`TutorialStep.Live`) for the selected car or what would be accepted now. A card that asks for an order uses `MenuGuide.To`: `TutorialSignals.Menu` says where the menu's marker is, so the task names only the next key (Enter, Left or Right, Esc out of a wrong list) and the card stays until the order is given. `FollowsOn` puts a card up with no wait. The tutorial race runs half distance, where every car needs a stop for fuel, and its pit lesson waits for the engineer to ask: WAIT FOR THE CALL lets the race run, then PIT STOPS pauses it on the real question. If nothing was asked by 65% of the race, the card practises a call from the Pit list and Cancel stop instead.
- Screens: the race has two views, F1 and F2; Tab switches. It opens on the race view (F1): the circuit with YOUR CARS below it and, on the right, timing with strategy and radio below (`PitWallScreenRenderer.MapSideHeights` shares that column: the radio gives way first, then strategy, so timing keeps the leader and both player cars). F3 switches the camera; F4, F5 and F7 do nothing; F6 pauses.
- Race map (`RaceDisplay/Iso/`, after design boards 33-35): `IsoRaceMap` draws the circuit as a model (`RaceCamera.Circuit`) or the road beside the selected car (`RaceCamera.Follow`). `IsoScene` is a small software renderer. The still circuit is kept between frames, so only the cars are drawn again. Cars are tagged with a three-letter code that no two drivers share (`DriverCodes`); beside a car only yours and the nearest rivals are tagged. `CarMotion` eases each gap over a sector, so a pass is seen instead of two cars swapping in one frame; it is display only. The follow camera gives way to the circuit above 2x. From 126x44 `BuildBoard` puts every panel of the board round the map.
- Real pixels (`RaceDisplay/Pixels/`): `PixelScreen` asks the terminal at start, and again before each race, whether it shows sixel images and how large a cell is. If it does, `IsoRaceMap` stages a `PixelImage` and the panel is filled with placeholder cells (`PixelScreen.Cell`). `PixelConsole` collects a whole Spectre frame, and `PixelScreen.Weave` skips the placeholders and sends only the three-row strips of the picture that changed. Labels stay ordinary text on top. After a resize the cell size is asked again; `ConsoleInputPump` picks the answer out of the keys.
- Without images, `IsoPicture` writes the same scene as quadrant blocks. The flat braille map takes over with `--ascii`, `--no-color`, fewer than 256 colours, or a panel below `IsoRaceMap.Fits`.
- Practice and qualifying (`SessionScreenRenderer.Picture.cs`) use the same `IsoRaceMap`, given an `IsoMapView` instead of a race view, laid into the map panel by `Inset`. A session moves all cars a sector at a time, so each car is drawn its own fixed distance behind the others (your cars least): without it, cars on the same sector would drive inside each other. A rival can therefore cross the line up to a sector after its time appears.
- `run.cmd` and `run.sh` start the Release build: a follow frame takes about 25 ms there and more than twice that in Debug.
- Pit wall (F2, `PitWallScreenRenderer.Wall.cs` and `.Telemetry.cs`): timing, telemetry and radio (with commentary) on the left; cars, strategy, battle and weather (with race control) on the right. Each reading has one home. `ShareRows` splits a column between panel claims in priority order, and `WallPanel` drops the lowest-priority lines of a short panel. `RaceView.OnGrid` (no sector run yet) switches the panels to what is known before the start.
- Pit-wall numbers come from Core: `RaceSimulation.GetPitWallProjections` (plans, window, tyres, fuel, battles) and `SpeedTrace` (a speed curve modelled from the circuit outline and the car's sector times, not recorded data). Both only read the race: no random draws, no state changes.

## Race plans

The race strategy screen (`Screens/RaceStrategyScreen.cs`) sets a plan per car
before the start. Core queues the plan as ordinary race commands when the race is
created, so the pit wall finds it in `CommandHistory` and lists it with the car's
other orders. Planned stops carry a `StopPlan`; the race decides on the lap
whether one still fits and reports it with a `PlannedStopEvent`.

- The player's own pit call takes the place of the planned stop, and a pace order
  cancels the plan's change back to standard pace.
- Cancel stop in the menu calls off the planned stop first, then the stop for rain tyres.
- The engineer names a planned stop a lap ahead and gives no other advice to box
  for worn tyres while one is waiting. Rain and safety car calls still come.
- When the race is saved, `ScheduledCommands` is the exact history, cancelled
  orders left out. Without it the plan is run as set.

Fuel decides how far a stint can go. `RaceRates.For(length, laps)` spreads one
length's tyre wear and fuel over a circuit's laps, so a short race just lasts on a
tank and half and full distance need a stop everywhere. Every planner
(`BuildForecast`, `StintTable`, `StrategyEstimator`) keeps to the tank: laps on an
empty one are charged `DryLapSeconds`, which is never shown as a time (the
strategy screen says "no fuel"), and `BestStop` keeps a few kilograms back. The
engineer's fuel question compares the range with the stop that is called; with
none called it waits until three laps are left. A car that cannot finish another
lap boxes by itself (`ComeInOnFumes`, `LowFuelStopEvent`), rivals half a lap
sooner. Fuel efficiency lowers the burn and, more strongly, what the fuel costs in
lap time (`FuelWeightFactor`): every stop fills the tank, so lower burn alone would
leave a thrifty car heavier. Classic races have none of this, so the golden race does not move.

Rivals plan too (`RaceSettings.RivalPlans`, on for season races only, so the
tutorial and the Classic race are untouched). `PlanRivals` runs at the start: each
car's strategist times the same four ready plans the player is offered and
misjudges each by up to `(100 - strategy rating) * 0.1` seconds. The dice are
seeded apart from the race's, so nothing else moves, and the plans follow from the
seed, so they are not saved. An AI car keeps to its plan until its tyres are 25%
past their life, a safety car offers a cheap stop (always taken when fuel makes a
stop certain and a full tank reaches the flag), or the weather changes. The
board shows the engineer's own guess at four rivals, not the plans themselves.

The game is drawn for one window, 160x51 (`GameWindow`): the size at which every
large layout is complete. On Windows `GameWindow.TryOpen` starts the game again in a
Windows Terminal window of that size when the one it was started from is smaller;
the new process gets `--here`, so it never does so twice. Elsewhere the terminal is
asked to resize itself. If the window is still smaller, `WindowFitScreen` shows what
is missing until it fits or the player presses Enter, and the compact layouts take
over. `LockedOutput` caps what Spectre sees at 160x51, so a larger window never
stretches a screen. Nothing changes the player's terminal settings: a profile with
smaller text was tried and Windows Terminal then ignored the size asked for.

The strategy screen has its own lessons (`StrategyTutorial`), shown in the tutorial
race and the rehearsal weekend before the grid. The card takes the place of the key
line, so the whole board stays in view, and the plans made there are used in that
race and never saved. If a planned stop comes before the engineer has asked for one,
the race tutorial's pit lesson explains that stop instead (`TutorialSignals.PlannedStop`).
