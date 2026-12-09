# Paddock Master

Paddock Master is a deterministic motorsport management simulation built incrementally in Milestone 1.

## Projects

- `src/PaddockMaster.Core` - domain model, command/event facade, PRNG, league generation, and JSON persistence
- `src/PaddockMaster.Cli` - minimal foundation CLI
- `src/PaddockMaster.Harness` - foundation repeatability harness
- `tests/PaddockMaster.Tests` - xUnit acceptance tests

## Run

From Windows Command Prompt or PowerShell, start the game with:

```powershell
.\run.cmd
```

The launcher forwards optional CLI arguments, for example:

```powershell
.\run.cmd --seed 2026 --name "Northstar Racing" --save save.json
```

To run the other project tasks directly:

```powershell
dotnet run --project src/PaddockMaster.Harness/PaddockMaster.Harness.csproj
dotnet test PaddockMaster.sln
```

## Milestone 3 race core

The Core now provides deterministic qualifying, a 20-entry stepping race, tyre and fuel
models, mechanical failures, overtaking, race commands, event output, and command replay.
The CLI dashboard includes a live pit-wall display for demo races and season races.
Season results are recorded through the normal game command after the displayed
simulation finishes; stopping the display early leaves the season unchanged.

## Milestone 4 vertical slice

Car ratings are resolved from a modifier stack sourced by the base car, chief engineer,
facilities, and R&D allocation. The management CLI can allocate R&D percentages; the
resolved values are explained in the dashboard and used to build the player RaceEntry.

## Milestone 5 season and championship

The Core supports a ten-event season, driver and constructors standings, points and
tie-breaking, race result contribution exactly once, between-race progression, save/load,
and final win/loss evaluation. The CLI exposes start, complete-race, advance, and standings
navigation.

## Milestone 6a finance and sponsors

Teams track a balance and transaction history. Recurring staff and race-operation costs
are applied by commands, with sponsor agreements and measurable objectives visible in
the dashboard snapshot. Sponsor payments are awarded only when their position objective
is met.

## Milestone 6b management development

Chief Engineer attributes contribute to car power; Factory and Wind Tunnel levels
improve their related ratings and R&D progress. Facility upgrades and component
development are paid, command-driven operations, and completed component upgrades
appear with source attribution in the rating breakdown. Race-weekend practice now
allows one deterministic focus session per event; its skill- and facility-based bonus
is saved with the event and applied to the player's race entries.

## Milestone 6c driver contracts and market

The driver market is generated deterministically from the content name pool. During
Management, release a driver to open a seat, then sign an available driver by setting
their salary per race and contract length. Contracts are limited to the remaining
events in the current season (or ten events before a season starts); wages are charged
when each race completes. Releasing a driver costs 50% of their remaining contracted
wages. The game prevents season/race entry without two active driver contracts, and
expired drivers return to the market.

## Milestone 7 initial AI teams

League opponents now have persistent teams, contracted driver lineups, finances,
staff, facilities, and sponsor agreements. At each race weekend, a deterministic policy
can recruit from the shared market, protect a cash reserve, allocate R&D to the weakest
car rating, and start or advance component development. These decisions run through
the same commands and validation as player actions and are persisted in an inspectable
AI command history. AI teams pay recurring and driver costs, can earn objective-based
sponsor payments, and take part in the 20-car grid; the opponent entries rotate across
events so all league teams can participate during a season.

## Milestone 2 dashboard

The CLI starts with the team-creation flow, saves the game, and opens a Spectre.Console
dashboard. Choose **View** to open the arrow-key section selector (team overview,
drivers, driver market, staff, car, facilities, development, finances, sponsors,
objectives, or championship). Game actions remain in the main menu. Section headings,
tables, and status values use color to make key information easier to scan.

- TUI evaluation: [docs/milestone-2-tui-evaluation.md](docs/milestone-2-tui-evaluation.md)
- Engine spike: [docs/milestone-2-engine-spike.md](docs/milestone-2-engine-spike.md)
- WebGL feasibility: [docs/milestone-2-webgl-feasibility.md](docs/milestone-2-webgl-feasibility.md)
- Code interaction diagram: [docs/code-interactions.mmd](docs/code-interactions.mmd)
