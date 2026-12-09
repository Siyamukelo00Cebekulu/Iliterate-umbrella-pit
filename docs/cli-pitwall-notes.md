# Pit wall CLI implementation notes

- Implement one prompt step at a time; Steps 1 through 6 are complete.
- Keep the new race-display contracts and renderers in the CLI. `Guid` is the current team identifier, and race commands/events map to the existing Core types where possible.
- The Core currently advances races by lap and does not expose a filtered `RaceView`, sector timing, gaps, or tyre/battery telemetry. Steps 1 and 2 use test fakes for view data; unavailable race values remain `--` rather than being inferred.
- `RacePacer` treats each `IRaceSession.Step()` as one sector tick and targets 10 seconds per lap at 1x. The current Core simulation is lap-stepped, so a real session adapter needs an explicit mapping before this pacer is connected to it.
- Step 3 defines own-car, pit-strategy, and battle view models. Missing tyre/fuel/battery/power-unit state and pit/battle projections remain nullable; renderers display `--` unless a complete estimate (value, range, confidence) is supplied.
- Step 4 adds a pure parser for the pit-wall command grammar, CLI command intents, hotkey mapping, submission feedback, and pending-pit status. `IRaceSession` accepts those intents so a real adapter can map them to supported Core commands or reject unsupported operations explicitly.
- Step 5 adds seeded commentary from the existing `RaceEvent` types, template content, importance-based flood control, and a bounded history. The radio renderer consumes filtered message view data and quick-reply options; Core currently has no driver-radio or engineer-message events, so the CLI does not invent any.
- Step 6 adds weather, telemetry, and race-control view contracts and rendering. Weather and forecasts display only supplied values; telemetry uses supplied samples or sector aggregates; race-control logs show supplied events. Safety-car pit savings are displayed only when a safety-car/VSC flag and a complete estimate are supplied. Core currently exposes none of these data sources, so these panels remain placeholders in the live application until Core provides the data.
- The pit-wall host supports live updates, but the existing dashboard and demo race viewer remain unchanged until the later integration steps.
- Use the existing Spectre.Console 0.57.2 package and its matching TestConsole package for renderer tests.
