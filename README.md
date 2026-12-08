# Paddock Master

Paddock Master is a deterministic motorsport management simulation built incrementally in Milestone 1.

## Projects

- `src/PaddockMaster.Core` - domain model, command/event facade, PRNG, league generation, and JSON persistence
- `src/PaddockMaster.Cli` - minimal foundation CLI
- `src/PaddockMaster.Harness` - foundation repeatability harness
- `tests/PaddockMaster.Tests` - xUnit acceptance tests

## Run

```powershell
dotnet run --project src/PaddockMaster.Cli/PaddockMaster.Cli.csproj -- --seed 2026 --name "Northstar Racing" --save save.json
dotnet run --project src/PaddockMaster.Harness/PaddockMaster.Harness.csproj
dotnet test PaddockMaster.sln
```

## Milestone 3 race core

The Core now provides deterministic qualifying, a 20-entry stepping race, tyre and fuel
models, mechanical failures, overtaking, race commands, event output, and command replay.
The CLI dashboard includes a demo race viewer with selectable simulation speed.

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

## Milestone 2 dashboard

The CLI starts with the team-creation flow, saves the game, and opens a Spectre.Console
dashboard. Use the selection menu to refresh, advance to management, save, or exit.

- TUI evaluation: [docs/milestone-2-tui-evaluation.md](docs/milestone-2-tui-evaluation.md)
- Engine spike: [docs/milestone-2-engine-spike.md](docs/milestone-2-engine-spike.md)
- WebGL feasibility: [docs/milestone-2-webgl-feasibility.md](docs/milestone-2-webgl-feasibility.md)
