namespace PaddockMaster.Core;

/// <summary>One of the player's cars on the setup screen.</summary>
/// <param name="Setup">The setup on the car now.</param>
/// <param name="Crew">What the crew would run.</param>
/// <param name="ByCrew">Whether the crew chose it.</param>
/// <param name="Range">Where the team thinks the best settings are.</param>
/// <param name="Knowledge">How sure of each range the team is, in <see cref="CarSetup.Settings"/> order.</param>
/// <param name="Change">What the setup does compared with the crew's.</param>
public sealed record CarSetupSheet(
    int CarNumber,
    string DriverName,
    CarSetup Setup,
    CarSetup Crew,
    bool ByCrew,
    SetupRange Range,
    IReadOnlyList<SetupKnowledge> Knowledge,
    SetupEffect Change);

/// <param name="Locked">Why the setups cannot change now, or null.</param>
/// <param name="Saved">The setup kept for this circuit, if any.</param>
public sealed record SetupBench(
    string Circuit,
    IReadOnlyList<CarSetupSheet> Cars,
    SavedSetup? Saved,
    SessionForecast RaceForecast,
    string? Locked);

public sealed partial class GameSession
{
    /// <summary>Share of the race that has to be wet for rivals to set their cars up for rain.</summary>
    private const double WetRaceShare = 0.25;

    private static bool LooksWet(SeasonEvent seasonEvent) => RaceForecast(seasonEvent).WetShare >= WetRaceShare;

    /// <summary>Both cars' setups at this race weekend; null when there is none.</summary>
    public SetupBench? GetSetupBench()
    {
        if (State.Phase != GamePhase.RaceWeekend || CurrentWeekend() is not WeekendState weekend)
        {
            return null;
        }

        SeasonEvent seasonEvent = State.Season!.Calendar[State.Season.CurrentEventIndex];
        Circuit circuit = SeasonCalendar.Find(seasonEvent.Name);
        CarSetupSheet[] cars = weekend.Cars.Select((car, index) =>
        {
            CarSetup crew = CarSetupRules.Crew(circuit.Character, car.DriverName, car.Areas, LooksWet(seasonEvent));
            CarSetup setup = car.Dialled ?? crew;
            return new CarSetupSheet(
                index + 1,
                car.DriverName,
                setup,
                crew,
                car.Dialled is null,
                CarSetupRules.Range(circuit.Character, car.DriverName, car.Areas),
                CarSetup.Settings.Select(setting => CarSetupRules.Knowledge(setting, car.Areas)).ToArray(),
                CarSetupRules.Effect(setup, crew, circuit.Character));
        }).ToArray();
        return new SetupBench(circuit.Name, cars, SavedFor(circuit.Name), RaceForecast(seasonEvent), GetSetupLock());
    }

    private SavedSetup? SavedFor(string circuit) => State.SavedSetups?.FirstOrDefault(saved => saved.Circuit == circuit);

    /// <summary>Why the setups cannot change now, or null.</summary>
    private string? GetSetupLock()
    {
        if (State.Phase != GamePhase.RaceWeekend || CurrentWeekend() is not WeekendState weekend)
        {
            return "Setups are chosen at a race weekend.";
        }

        return State.Season!.Calendar[State.Season.CurrentEventIndex].RaceCompleted
            ? "This race has been run."
            : weekend.Grid is not null ? "Parc ferme: setups are fixed once qualifying is run." : null;
    }

    private CommandResult ExecuteSetCarSetup(SetCarSetupCommand command)
    {
        if (GetSetupLock() is string locked)
        {
            return new CommandResult(false, locked, Array.Empty<GameEvent>());
        }

        WeekendState weekend = CurrentWeekend()!;
        if (weekend.Cars.All(car => car.DriverName != command.DriverName))
        {
            return new CommandResult(false, $"{command.DriverName} is not driving for you this weekend.", Array.Empty<GameEvent>());
        }

        if (command.Setup is { Valid: false })
        {
            return new CommandResult(
                false, $"Settings run from {CarSetup.Minimum} to {CarSetup.Maximum}.", Array.Empty<GameEvent>());
        }

        Season season = State.Season!;
        SeasonEvent[] calendar = season.Calendar.ToArray();
        calendar[season.CurrentEventIndex] = calendar[season.CurrentEventIndex] with
        {
            Weekend = weekend with
            {
                Cars = weekend.Cars
                    .Select(car => car.DriverName == command.DriverName ? car with { Dialled = command.Setup } : car)
                    .ToArray()
            }
        };
        State = State with { Season = season with { Calendar = calendar } };
        return new CommandResult(true, null, Array.Empty<GameEvent>());
    }

    private CommandResult ExecuteSaveCarSetup(SaveCarSetupCommand command)
    {
        string? circuit = null;
        CarSetup? setup = null;
        if (command.EventIndex is int round)
        {
            if (State.Season is Season season && round >= 0 && round < season.Calendar.Count)
            {
                circuit = SeasonCalendar.Find(season.Calendar[round].Name).Name;
                setup = season.Calendar[round].Report?.Cars
                    .FirstOrDefault(car => car.DriverName == command.DriverName && car.Best is not null)?.Dialled;
            }
        }
        else if (GetSetupBench() is SetupBench bench)
        {
            circuit = bench.Circuit;
            setup = bench.Cars.FirstOrDefault(car => car.DriverName == command.DriverName)?.Setup;
        }

        if (circuit is null || setup is null)
        {
            return new CommandResult(false, $"There is no setup of {command.DriverName}'s to save.", Array.Empty<GameEvent>());
        }

        State = State with
        {
            SavedSetups = (State.SavedSetups ?? Array.Empty<SavedSetup>())
                .Where(saved => saved.Circuit != circuit)
                .Append(new SavedSetup(circuit, command.DriverName, setup))
                .ToArray()
        };
        return new CommandResult(true, null, Array.Empty<GameEvent>());
    }
}
