# Pit-wall Core data gaps

The pit-wall CLI displays simulation values supplied by Core snapshots and
events. It must not infer unmodeled race data or calculate game rules.

## Available from Core

The live timing panel can show position, driver/team names, total race time,
last/best lap, gap to leader, interval to the car ahead, tyre compound and age,
pit-stop count, retired/on-track status, and position change. Pace mode and
fuel mass, remaining laps, and burn rate are exposed only for the player's
cars. The car panel displays those own-car values; battle targets can show the
adjacent opponent and available interval.

Completed races also provide the final classification. Existing race events
provide basic race commentary when a commentary service is connected. The
deterministic strategy projection compares a no-stop plan with one-stop plans,
and reports a modeled pit window, tyre, pace, pit delta, rejoin position,
nearby traffic, and adjacent-rival projections. The radio retains recent
messages, provides engineer recommendations and quick replies, and records
driver acknowledgements when queued pit or pace calls take effect. Replies are
explicit; recommendations do not change simulation state by themselves.

Selected-car telemetry now records three deterministic sector samples per lap,
including estimated speed, gear, RPM, throttle, brake, and component
temperatures. This is a prototype profile derived from lap time and fixed
sector assumptions (1.5/2.0/1.5 km and 30/42/28 percent of lap time), not
track-specific telemetry or sensor data. Strategy
forecasts are deterministic estimates from the current race equations; they
omit future random variation, race control, traffic effects, and multiple pit
stops.

## Still unavailable from Core

| Missing data | Panel | Notes |
| --- | --- | --- |
| Car number and driver/team codes; sector times and timing classes; battery charge | Timing / leaderboard | Do not generate IDs or sector values in the CLI. |
| Per-corner tyre wear/temperature; battery deployment; power-unit health/temperature; damage; stint plan; driver obedience/mood | Car | Some general tyre-age and fuel values are already available as listed above. |
| Safety-car pit savings and track/weather effects | Strategy | Current strategy estimates do not account for race control, weather, or future traffic. |
| Closing rate, laps to catch, and pass/defend probability | Battle | Only opponent identity and a Core-provided interval can be shown. |
| Persisted radio history and race-control radio messages | Radio | Radio history is kept for the active race session only. |
| Weather conditions and forecast | Weather | No race weather snapshot exists. |
| Track-specific sensor telemetry, energy deployment, and component-health readings | Telemetry | Current sector samples use documented prototype assumptions, not vehicle physics or track data. |
| Detailed incidents, safety-car/flag/weather changes, penalties, and race-control outcomes | Race control / commentary | Only existing Core race events should be rendered. |

Add these values to Core snapshots/events when their simulation behavior is
implemented. The CLI should then format and display the supplied data without
inventing values or duplicating simulation calculations.

The pit-wall and dashboard share the color/no-color and Unicode/ASCII theme
options. Navigation prompts remain governed by their existing Spectre.Console
presentation defaults.
