namespace PaddockMaster.Core;

/// <summary>
/// Runs practice or qualifying for the current event. Live sessions are
/// played on the session screen and their commands sent here, where the
/// session is run again from the seed (like a race) and the result stored.
/// With <paramref name="Simulate"/> the team runs both cars to its own plan.
/// </summary>
public sealed record RunTrackSessionCommand(
    SessionKind Kind,
    bool Simulate = false,
    IReadOnlyList<ScheduledSessionCommand>? Commands = null) : GameCommand;

public sealed record TrackSessionCompletedEvent(
    DateTimeOffset OccurredAt,
    Guid SeasonId,
    Guid EventId,
    SessionKind Kind,
    IReadOnlyList<int> PlayerPositions) : GameEvent(OccurredAt);

/// <summary>The rain forecast for one session: the heaviest rain and how much of it is wet.</summary>
public sealed record SessionForecast(string Session, double PeakRain, double WetShare);

public sealed partial class GameSession
{
    /// <summary>
    /// The round the team prepares for: the current one, or the one after it
    /// once the current race has been run. Null when no race is left.
    /// </summary>
    public int? NextRaceIndex
    {
        get
        {
            Season? season = State.Season;
            if (season is null || season.CurrentEventIndex >= season.Calendar.Count)
            {
                return null;
            }

            int index = season.CurrentEventIndex + (season.Calendar[season.CurrentEventIndex].RaceCompleted ? 1 : 0);
            return index < season.Calendar.Count ? index : null;
        }
    }

    /// <summary>
    /// The first round, counting from 1, that a new race length would change;
    /// null when no season is running or every weekend left has begun.
    /// </summary>
    public int? RaceLengthFromRound
    {
        get
        {
            int index = State.Season?.Calendar.ToList().FindIndex(seasonEvent => !HasBegun(seasonEvent)) ?? -1;
            return index < 0 ? null : index + 1;
        }
    }

    /// <summary>
    /// Saves from when a weekend could be left for the factory: the season's
    /// weekend, or the gap after its race, is opened again.
    /// </summary>
    private static GameState WithWeekendOpen(GameState state) =>
        state is { Phase: GamePhase.Management, Season: { Outcome: SeasonOutcome.InProgress } season } &&
            season.CurrentEventIndex < season.Calendar.Count
            ? state with
            {
                Phase = season.Calendar[season.CurrentEventIndex].RaceCompleted ? GamePhase.BetweenRaces : GamePhase.RaceWeekend
            }
            : state;

    /// <summary>
    /// The weather for practice, qualifying and the race at the next race's round.
    /// It is the weather the sessions will have: the team's forecast is good.
    /// </summary>
    public IReadOnlyList<SessionForecast> GetWeekendForecast()
    {
        if (NextRaceIndex is not int next)
        {
            return Array.Empty<SessionForecast>();
        }

        SeasonEvent seasonEvent = State.Season!.Calendar[next];
        CircuitProfile circuit = SeasonCalendar.Find(seasonEvent.Name).Character;
        return new[]
        {
            Read("Practice", TrackSession.WeatherFor(SessionKind.Practice, circuit, unchecked(seasonEvent.Seed * 31 + 1)), TrackSession.PartTicks[SessionPart.Practice]),
            Read("Qualifying", TrackSession.WeatherFor(SessionKind.Qualifying, circuit, unchecked(seasonEvent.Seed * 31 + 2)), TrackSession.TotalTicks(SessionKind.Qualifying) - 6),
            RaceForecast(seasonEvent)
        };
    }

    private static SessionForecast RaceForecast(SeasonEvent seasonEvent) => Read(
        "Race",
        RaceWeather.Generate(SeasonCalendar.Find(seasonEvent.Name).Character, seasonEvent.LapCount, seasonEvent.Seed),
        seasonEvent.LapCount * RaceSimulation.SectorsPerLap);

    private static SessionForecast Read(string name, RaceWeather weather, int ticks)
    {
        double[] rain = Enumerable.Range(0, ticks).Select(weather.RainAt).ToArray();
        return new SessionForecast(
            name,
            Math.Round(rain.Max(), 2),
            Math.Round(rain.Count(value => value >= 0.2) / (double)rain.Length, 2));
    }

    /// <summary>The player's weekend at the current event (a fresh one before any session).</summary>
    public WeekendState? CurrentWeekend()
    {
        Season? season = State.Season;
        if (season is null || State.PlayerTeam is null || season.CurrentEventIndex >= season.Calendar.Count)
        {
            return null;
        }

        return WeekendRules.For(season.Calendar[season.CurrentEventIndex], State.PlayerTeam);
    }

    /// <summary>
    /// Changes the distance of the rounds still to come. A weekend already
    /// under way keeps its laps, so a forecast or a grid never changes
    /// underneath the plan made from it.
    /// </summary>
    private CommandResult ExecuteSetRaceLength(SetRaceLengthCommand command)
    {
        if (!Enum.IsDefined(command.Length))
        {
            return new CommandResult(false, "Choose a valid race length.", Array.Empty<GameEvent>());
        }

        State = State with
        {
            RaceLength = command.Length,
            Season = State.Season is not Season season ? null : season with
            {
                Calendar = season.Calendar
                    .Select(seasonEvent => HasBegun(seasonEvent) ? seasonEvent : seasonEvent with
                    {
                        LapCount = SeasonCalendar.Find(seasonEvent.Name).LapsFor(command.Length),
                        Length = command.Length
                    })
                    .ToArray()
            }
        };
        return new CommandResult(true, null, Array.Empty<GameEvent>());
    }

    private static bool HasBegun(SeasonEvent seasonEvent) =>
        seasonEvent.RaceCompleted ||
        seasonEvent.Practice is not null ||
        seasonEvent.Weekend is { PracticeDone: true } or { Grid: not null };

    /// <summary>Why this session cannot run now, or null.</summary>
    public string? GetTrackSessionValidationError(SessionKind kind)
    {
        string? error = GetCurrentSeasonRaceValidationError();
        if (error is not null)
        {
            return error;
        }

        WeekendState weekend = CurrentWeekend()!;
        if (weekend.Grid is not null)
        {
            return "Qualifying is done: the grid is set.";
        }

        return kind == SessionKind.Practice && weekend.PracticeDone
            ? "Practice has already been run this weekend."
            : null;
    }

    /// <summary>A session for the current event, to be played live (or simulated with <paramref name="simulate"/>).</summary>
    public TrackSession CreateTrackSession(SessionKind kind, bool simulate = false)
    {
        string? error = GetTrackSessionValidationError(kind);
        if (error is not null)
        {
            throw new InvalidOperationException(error);
        }

        return CreateTrackSessionUnchecked(kind, simulate);
    }

    private TrackSession CreateTrackSessionUnchecked(SessionKind kind, bool simulate)
    {
        Season season = State.Season!;
        SeasonEvent seasonEvent = season.Calendar[season.CurrentEventIndex];
        Team team = State.PlayerTeam!;
        WeekendState weekend = Prepared(WeekendRules.For(seasonEvent, team));
        IReadOnlyList<RaceEntry> entries = SeasonEngine.BuildGrid(
            team,
            State.League!,
            new SeededRandom(seasonEvent.Seed),
            seasonEvent.Practice,
            State.AiTeams,
            season.CurrentEventIndex,
            weekend,
            SeasonCalendar.Find(seasonEvent.Name).Character,
            LooksWet(seasonEvent));
        var gain = team.Drivers.Take(2)
            .Select((driver, index) => (driver.Name, Gain: WeekendRules.SetupGain(team, index + 1)))
            .GroupBy(item => item.Name)
            .ToDictionary(group => group.Key, group => group.First().Gain);
        int seed = unchecked(seasonEvent.Seed * 31 + (kind == SessionKind.Practice ? 1 : 2));
        return new TrackSession(
            kind,
            entries,
            SeasonCalendar.Find(seasonEvent.Name).Character,
            seed,
            team.Name,
            weekend,
            gain,
            simulate,
            RaceRates.For(seasonEvent.Length, seasonEvent.LapCount).TyreWear);
    }

    private CommandResult ExecuteRunTrackSession(RunTrackSessionCommand command)
    {
        if (!Enum.IsDefined(command.Kind))
        {
            return new CommandResult(false, "Choose practice or qualifying.", Array.Empty<GameEvent>());
        }

        string? error = GetTrackSessionValidationError(command.Kind);
        if (error is not null)
        {
            return new CommandResult(false, error, Array.Empty<GameEvent>());
        }

        TrackSession session = CreateTrackSessionUnchecked(command.Kind, command.Simulate);
        foreach (ScheduledSessionCommand scheduled in command.Commands ?? Array.Empty<ScheduledSessionCommand>())
        {
            if (scheduled.Tick < 1)
            {
                return new CommandResult(false, "Session commands start at tick 1.", Array.Empty<GameEvent>());
            }

            session.Queue(scheduled.Command, scheduled.Tick);
        }

        session.RunToEnd();
        Season season = State.Season!;
        SeasonEvent seasonEvent = season.Calendar[season.CurrentEventIndex];
        WeekendState weekend = session.UpdateWeekend(WeekendRules.For(seasonEvent, State.PlayerTeam!));
        SeasonEvent[] calendar = season.Calendar.ToArray();
        calendar[season.CurrentEventIndex] = seasonEvent with { Weekend = weekend };
        State = State with { Season = season with { Calendar = calendar } };

        TrackSessionSnapshot final = session.GetSnapshot();
        int[] positions = final.Cars
            .Where(car => car.CarNumber is not null)
            .OrderBy(car => car.CarNumber)
            .Select(car => car.Position)
            .ToArray();
        string where = string.Join(" and ", positions.Select(position => $"P{position}"));
        AddNews(NewsKind.Result, command.Kind == SessionKind.Practice
            ? $"{seasonEvent.Name} practice: {where} on the timesheet, setup {string.Join("% / ", weekend.Cars.Select(car => car.Setup))}%."
            : $"{seasonEvent.Name} qualifying: {State.PlayerTeam!.Name} start {where}.");
        var completed = new TrackSessionCompletedEvent(DateTimeOffset.UtcNow, season.Id, seasonEvent.Id, command.Kind, positions);
        _events.Add(completed);
        return new CommandResult(true, null, new GameEvent[] { completed });
    }
}
