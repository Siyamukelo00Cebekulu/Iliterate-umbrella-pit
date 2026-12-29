namespace PaddockMaster.Core;

public sealed partial class GameSession
{
    /// <summary>Both cars' race plans and what they should give; null until the grid is set, and for a race too short to plan.</summary>
    public StrategyBoard? GetStrategyBoard()
    {
        if (GetStrategyLock() is not null)
        {
            return null;
        }

        Season season = State.Season!;
        SeasonEvent seasonEvent = season.Calendar[season.CurrentEventIndex];
        return CreateCurrentSeasonRaceSimulationUnchecked(withPlan: false, rivalPlans: false).BuildStrategyBoard(
            SeasonCalendar.Find(seasonEvent.Name).Name,
            State.PlayerTeam!.Name,
            State.PlayerTeam.Drivers.Take(2).Select(driver => (driver.Name, StrategyOf(seasonEvent, driver.Name))).ToArray());
    }

    private static CarStrategy? StrategyOf(SeasonEvent seasonEvent, string? driverName) =>
        seasonEvent.Weekend?.Cars.FirstOrDefault(car => car.DriverName == driverName)?.Strategy;

    /// <summary>Why race plans cannot be chosen now, or null.</summary>
    private string? GetStrategyLock() => GetCurrentSeasonRaceValidationError() ??
        (State.Season!.Calendar[State.Season.CurrentEventIndex].Weekend?.Grid is null
            ? "Race plans are chosen once qualifying has set the grid."
            : State.Season.Calendar[State.Season.CurrentEventIndex].LapCount < StrategyRules.ShortestRace
                ? $"A race of fewer than {StrategyRules.ShortestRace} laps is run without plans."
                : null);

    private CommandResult ExecuteSetRaceStrategy(SetRaceStrategyCommand command)
    {
        CommandResult Refuse(string reason) => new(false, reason, Array.Empty<GameEvent>());
        if (GetStrategyLock() is string locked)
        {
            return Refuse(locked);
        }

        Season season = State.Season!;
        SeasonEvent seasonEvent = season.Calendar[season.CurrentEventIndex];
        string[] drivers = State.PlayerTeam!.Drivers.Take(2).Select(driver => driver.Name).ToArray();
        if (!drivers.Contains(command.DriverName))
        {
            return Refuse($"{command.DriverName} is not driving for you this weekend.");
        }

        // A driver signed since qualifying takes over the seat, with nothing kept from the one who left.
        WeekendState weekend = seasonEvent.Weekend!;
        weekend = drivers.All(name => weekend.Cars.Any(car => car.DriverName == name)) ? weekend : weekend with
        {
            Cars = drivers
                .Select(name => weekend.Cars.FirstOrDefault(car => car.DriverName == name) ?? new CarWeekend(name, 0, WeekendRules.NewTyres()))
                .ToArray()
        };

        if (command.Strategy is CarStrategy plan && StrategyRules.Check(plan, seasonEvent.LapCount) is string wrong)
        {
            return Refuse(wrong);
        }

        SeasonEvent[] calendar = season.Calendar.ToArray();
        calendar[season.CurrentEventIndex] = seasonEvent with
        {
            Weekend = weekend with
            {
                Cars = weekend.Cars
                    .Select(car => car.DriverName == command.DriverName ? car with { Strategy = command.Strategy } : car)
                    .ToArray()
            }
        };
        State = State with { Season = season with { Calendar = calendar } };
        return new CommandResult(true, null, Array.Empty<GameEvent>());
    }
}
