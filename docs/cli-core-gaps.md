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
provide basic race commentary when a commentary service is connected.
Selected-car telemetry now includes the simulation's recorded lap-time history
for a lap-time trace. It does not claim high-frequency vehicle measurements.
When the modeled fuel range is shorter than the remaining race distance, Core
now provides a fuel strategy recommendation. The radio offers the player a
queued next-lap pit call or conserve-pace command; it does not execute either
without a reply.

## Still unavailable from Core

| Missing data | Panel | Notes |
| --- | --- | --- |
| Car number and driver/team codes; sector times and timing classes; battery charge | Timing / leaderboard | Do not generate IDs or sector values in the CLI. |
| Per-corner tyre wear/temperature; battery deployment; power-unit health/temperature; damage; stint plan; driver obedience/mood | Car | Some general tyre-age and fuel values are already available as listed above. |
| Pit window, next tyre, planned stops, rejoin position, traffic, pit time loss, rival projections, safety-car savings | Strategy | Fuel-range advice is modeled; broader pit-window projections are not. |
| Closing rate, laps to catch, and pass/defend probability | Battle | Only opponent identity and a Core-provided interval can be shown. |
| General driver-radio history, unread/reply state, and quick options | Radio | The current radio only presents actionable fuel-range advice. |
| Weather conditions and forecast | Weather | No race weather snapshot exists. |
| High-frequency selected-car telemetry samples or per-sector speed aggregates | Telemetry | Recorded lap times are available; the Core does not provide these finer-grained samples. |
| Detailed incidents, safety-car/flag/weather changes, penalties, and race-control outcomes | Race control / commentary | Only existing Core race events should be rendered. |

Add these values to Core snapshots/events when their simulation behavior is
implemented. The CLI should then format and display the supplied data without
inventing values or duplicating simulation calculations.

The pit-wall `Theme` supports color/no-color and Unicode/ASCII rendering. The
dashboard and other non-race CLI prompts do not yet share those display options.
