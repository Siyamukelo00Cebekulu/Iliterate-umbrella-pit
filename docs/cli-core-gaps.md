# Pit-wall Core data gaps

The pit-wall CLI consumes these values through its filtered view models. Core
does not currently expose the data, so the panels display `--` or a placeholder
instead of calculating or inferring it. The proposed types below are interface
suggestions, not implemented Core contracts.

| View-model fields still missing from Core | Panel | Proposed Core type |
| --- | --- | --- |
| `RaceTimingRow`: interval to car ahead, sector timing and class, tyre age, pit status, position delta, battery charge, and pace mode | Timing / leaderboard | `RaceTimingSnapshot` containing per-car timing records |
| `OwnCarView`: per-corner tyre wear/temperature; fuel mass, remaining laps, and burn rate; battery charge/deployment; power-unit health/temperature; damage; stint plan; driver obedience/mood | Car | `OwnCarTelemetrySnapshot` |
| `RaceStrategyView`: pit window, next tyre, planned stops, rejoin position, traffic, pit time loss, rival projections, and safety-car pit-time savings | Strategy | `PitStrategyEstimate` |
| `BattleTargetView`: target relation, interval, closing rate, laps to catch, and pass/defend probability | Battle | `BattleProjection` |
| Filtered driver-radio and engineer-message events, unread/reply state, and quick options | Radio | `DriverRadioMessage` and `RadioReplyOption` |
| Air/track temperatures, wind, humidity, wetness, grip, current rain probability, per-lap forecast/confidence, and engineer advice | Weather | `RaceWeatherSnapshot` and `WeatherForecastPoint` |
| Selected-car latest and last-lap telemetry samples, or per-sector average/top/minimum speeds | Telemetry | `CarTelemetrySample` and `SectorSpeedAggregate` |
| Incident, safety-car, flag-change, and weather-change events with lap/sector, involved cars, outcomes, damage, penalties, and importance | Race control / commentary | `RaceControlEvent` |

Core should expose immutable snapshots/events for these values. The CLI should
continue to format and display supplied data only; simulation calculations,
estimates, and event production belong in Core.
