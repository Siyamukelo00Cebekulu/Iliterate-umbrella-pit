namespace PaddockMaster.Core;

public sealed class GameSession
{
    private readonly SeededRandom _random;
    private readonly NamePools _namePools;
    private readonly List<GameEvent> _events = new();

    public GameState State { get; private set; }

    public IReadOnlyList<GameEvent> Events => _events;

    public ResolvedCarRatings ExplainCarRatings()
    {
        if (State.PlayerTeam is null)
        {
            throw new InvalidOperationException("Create a team before explaining car ratings.");
        }

        return new CarRatingResolver().Resolve(State.PlayerTeam);
    }

    public GameSnapshot GetSnapshot()
    {
        TeamSnapshot? team;
        if (State.PlayerTeam is null)
        {
            team = null;
        }
        else
        {
            ResolvedCarRatings ratings = new CarRatingResolver().Resolve(State.PlayerTeam);
            team = new TeamSnapshot(
                State.PlayerTeam.Name,
                State.PlayerTeam.Budget,
                State.PlayerTeam.Drivers
                    .Select(driver => new DriverSnapshot(
                        driver.Name,
                        driver.Pace,
                        driver.Potential))
                    .ToArray(),
                State.PlayerTeam.Staff
                    .Select(staff => new StaffSnapshot(
                        staff.Name,
                        staff.Role,
                        staff.Rating))
                    .ToArray(),
                new CarSnapshot(
                    ratings.Power.Value,
                    ratings.Aero.Value,
                    ratings.Reliability.Value,
                    ratings.Power.Modifiers
                        .Select(modifier => new RatingModifierSnapshot(
                            modifier.Source,
                            modifier.Value))
                        .ToArray(),
                    ratings.Aero.Modifiers
                        .Select(modifier => new RatingModifierSnapshot(
                            modifier.Source,
                            modifier.Value))
                        .ToArray(),
                    ratings.Reliability.Modifiers
                        .Select(modifier => new RatingModifierSnapshot(
                            modifier.Source,
                            modifier.Value))
                        .ToArray()),
                State.PlayerTeam.Facilities
                    .Select(facility => new FacilitySnapshot(
                        facility.Name,
                        facility.Level))
                    .ToArray());
        }

        SeasonSnapshot? seasonSnapshot = State.Season is null
            ? null
            : new SeasonSnapshot(
                State.Season.Calendar
                    .Select(seasonEvent => new SeasonEventSnapshot(
                        seasonEvent.Name,
                        seasonEvent.LapCount,
                        seasonEvent.RaceCompleted))
                    .ToArray(),
                State.Season.CurrentEventIndex,
                State.Season.DriverStandings
                    .Select(standing => new ChampionshipStandingSnapshot(
                        standing.Name,
                        standing.TeamName,
                        standing.Points,
                        standing.Wins))
                    .ToArray(),
                State.Season.ConstructorStandings
                    .Select(standing => new ChampionshipStandingSnapshot(
                        standing.Name,
                        standing.TeamName,
                        standing.Points,
                        standing.Wins))
                    .ToArray(),
                State.Season.Objective,
                State.Season.ConstructorsTargetPosition,
                State.Season.Outcome,
                State.Season.OutcomeExplanation);

        return new GameSnapshot(State.Seed, State.Phase, team, seasonSnapshot);
    }

    private GameSession(GameState state, NamePools namePools)
    {
        State = state;
        _namePools = namePools;
        _random = new SeededRandom(state.RandomState);
    }

    public static GameSession Create(int seed, NamePools namePools)
    {
        var state = new GameState(
            seed,
            new SeededRandom(seed).State,
            GamePhase.TeamCreation,
            null,
            null);

        return new GameSession(state, namePools);
    }

    internal static GameSession Restore(GameState state, NamePools namePools)
    {
        return new GameSession(state, namePools);
    }

    public CommandResult Execute(GameCommand command)
    {
        return command switch
        {
            CreateTeamCommand createTeam => ExecuteCreateTeam(createTeam),
            AdvancePhaseCommand advancePhase => ExecuteAdvancePhase(advancePhase),
            AllocateRdCommand allocateRd => ExecuteAllocateRd(allocateRd),
            StartSeasonCommand startSeason => ExecuteStartSeason(startSeason),
            CompleteCurrentSeasonRaceCommand completeRace => ExecuteCompleteCurrentRace(completeRace),
            AdvanceToNextSeasonEventCommand advanceEvent => ExecuteAdvanceSeasonEvent(),
            _ => new CommandResult(false, $"Unsupported command: {command.GetType().Name}", Array.Empty<GameEvent>())
        };
    }

    private CommandResult ExecuteCreateTeam(CreateTeamCommand command)
    {
        if (State.Phase != GamePhase.TeamCreation)
        {
            return new CommandResult(false, "A team can only be created during team creation.", Array.Empty<GameEvent>());
        }

        if (State.PlayerTeam is not null)
        {
            return new CommandResult(false, "A player team already exists.", Array.Empty<GameEvent>());
        }

        if (string.IsNullOrWhiteSpace(command.TeamName))
        {
            return new CommandResult(false, "Team name cannot be blank.", Array.Empty<GameEvent>());
        }

        var generator = new LeagueGenerator(_namePools);
        var generated = generator.Generate(_random, command.TeamName.Trim());

        var availableDriverNames = _namePools.Drivers.ToList();
        var drivers = new List<Driver>();
        for (int index = 0; index < 2; index++)
        {
            int nameIndex = _random.NextInt(0, availableDriverNames.Count);
            string name = availableDriverNames[nameIndex];
            availableDriverNames.RemoveAt(nameIndex);
            int pace = _random.NextInt(55, 86);
            int potentialMinimum = Math.Max(pace - 4, 50);
            int potentialMaximum = Math.Min(pace + 12, 95);
            drivers.Add(new Driver(
                _random.NextGuid(),
                name,
                pace,
                new PotentialRange(potentialMinimum, potentialMaximum)));
        }

        var staff = new List<Staff>
        {
            new(_random.NextGuid(), _namePools.Staff[0], "Chief Engineer", _random.NextInt(60, 86)),
            new(_random.NextGuid(), _namePools.Staff[1], "Race Strategist", _random.NextInt(55, 83))
        };

        var team = new Team(
            _random.NextGuid(),
            command.TeamName.Trim(),
            10_000_000,
            drivers,
            staff,
            new Car(
                _random.NextInt(55, 76),
                _random.NextInt(55, 76),
                _random.NextInt(55, 76)),
            new List<Facility>
            {
                new("Factory", 1),
                new("Wind Tunnel", 1)
            });

        State = State with
        {
            RandomState = _random.State,
            PlayerTeam = team,
            League = generated.League
        };

        var createdEvent = new TeamCreatedEvent(
            DateTimeOffset.UtcNow,
            team.Id,
            team.Name);
        _events.Add(createdEvent);
        return new CommandResult(true, null, new[] { createdEvent });
    }

    private CommandResult ExecuteAdvancePhase(AdvancePhaseCommand command)
    {
        if (State.PlayerTeam is null)
        {
            return new CommandResult(false, "Create a team before changing game phase.", Array.Empty<GameEvent>());
        }

        if (command.TargetPhase != GamePhase.Management &&
            !(State.Phase == GamePhase.Management && command.TargetPhase == GamePhase.RaceWeekend))
        {
            return new CommandResult(false, "That phase transition is not allowed.", Array.Empty<GameEvent>());
        }

        if (command.TargetPhase == State.Phase)
        {
            return new CommandResult(false, "The game is already in that phase.", Array.Empty<GameEvent>());
        }

        var from = State.Phase;
        State = State with { Phase = command.TargetPhase };
        var phaseEvent = new PhaseChangedEvent(DateTimeOffset.UtcNow, from, command.TargetPhase);
        _events.Add(phaseEvent);
        return new CommandResult(true, null, new[] { phaseEvent });
    }

    private CommandResult ExecuteAllocateRd(AllocateRdCommand command)
    {
        if (State.PlayerTeam is null)
        {
            return new CommandResult(false, "Create a team before allocating R&D.", Array.Empty<GameEvent>());
        }

        if (State.Phase != GamePhase.Management)
        {
            return new CommandResult(false, "R&D can only be allocated during management.", Array.Empty<GameEvent>());
        }

        if (command.Power < 0 || command.Aero < 0 || command.Reliability < 0 ||
            command.Power + command.Aero + command.Reliability != 100)
        {
            return new CommandResult(false, "R&D allocations must be non-negative and total 100.", Array.Empty<GameEvent>());
        }

        const int cost = 500_000;
        if (State.PlayerTeam.Budget < cost)
        {
            return new CommandResult(false, "The team does not have enough budget for R&D.", Array.Empty<GameEvent>());
        }

        var allocation = new RdAllocation(
            command.Power,
            command.Aero,
            command.Reliability);
        var updatedTeam = State.PlayerTeam with
        {
            Budget = State.PlayerTeam.Budget - cost,
            RdAllocation = allocation
        };
        State = State with { PlayerTeam = updatedTeam };

        var allocatedEvent = new RdAllocatedEvent(
            DateTimeOffset.UtcNow,
            updatedTeam.Id,
            command.Power,
            command.Aero,
            command.Reliability,
            cost);
        _events.Add(allocatedEvent);
        return new CommandResult(true, null, new[] { allocatedEvent });
    }

    private CommandResult ExecuteStartSeason(StartSeasonCommand command)
    {
        if (State.PlayerTeam is null)
        {
            return new CommandResult(false, "Create a team before starting a season.", Array.Empty<GameEvent>());
        }

        if (State.Season is not null)
        {
            return new CommandResult(false, "A season has already started.", Array.Empty<GameEvent>());
        }

        if (State.Phase != GamePhase.Management)
        {
            return new CommandResult(false, "A season can only start during management.", Array.Empty<GameEvent>());
        }

        if (State.League is null)
        {
            return new CommandResult(false, "A league is required before starting a season.", Array.Empty<GameEvent>());
        }

        if (command.ConstructorsTargetPosition < 1 ||
            command.MaximumFinalDriverPosition < 1)
        {
            return new CommandResult(false, "Season targets must be positive positions.", Array.Empty<GameEvent>());
        }

        Season season = SeasonEngine.Create(
            State.League,
            State.Seed,
            $"{State.PlayerTeam.Name} driver objective",
            command.MaximumFinalDriverPosition,
            command.ConstructorsTargetPosition,
            State.PlayerTeam.Name);
        State = State with
        {
            Season = season,
            Phase = GamePhase.RaceWeekend
        };

        var startedEvent = new SeasonStartedEvent(
            DateTimeOffset.UtcNow,
            season.Id,
            season.Calendar.Count);
        _events.Add(startedEvent);
        return new CommandResult(true, null, new[] { startedEvent });
    }

    private CommandResult ExecuteCompleteCurrentRace(
        CompleteCurrentSeasonRaceCommand command)
    {
        if (State.Season is null)
        {
            return new CommandResult(false, "Start a season before completing a race.", Array.Empty<GameEvent>());
        }

        if (State.PlayerTeam is null || State.League is null)
        {
            return new CommandResult(false, "The team and league are required.", Array.Empty<GameEvent>());
        }

        Season season = State.Season;
        if (season.Outcome != SeasonOutcome.InProgress)
        {
            return new CommandResult(false, "The season is already complete.", Array.Empty<GameEvent>());
        }

        if (season.CurrentEventIndex >= season.Calendar.Count)
        {
            return new CommandResult(false, "There are no remaining season events.", Array.Empty<GameEvent>());
        }

        SeasonEvent seasonEvent = season.Calendar[season.CurrentEventIndex];
        if (seasonEvent.RaceCompleted)
        {
            return new CommandResult(false, "This race has already contributed to the championship.", Array.Empty<GameEvent>());
        }

        if (State.Phase != GamePhase.RaceWeekend)
        {
            return new CommandResult(false, "A season race can only be completed during RaceWeekend.", Array.Empty<GameEvent>());
        }

        IReadOnlyList<RaceEntry> grid = SeasonEngine.BuildGrid(
            State.PlayerTeam,
            State.League,
            new SeededRandom(seasonEvent.Seed));
        var race = new RaceSimulation(
            grid,
            seasonEvent.LapCount,
            seasonEvent.Seed);
        race.RunQualifying();
        race.Start();

        IReadOnlyList<RaceCommand> commands = command.Commands ?? Array.Empty<RaceCommand>();
        IReadOnlyList<RaceResult> results = race.Replay(commands);

        (IReadOnlyList<ChampionshipStanding> drivers,
            IReadOnlyList<ChampionshipStanding> constructors) =
            SeasonEngine.ApplyRace(
                season.DriverStandings,
                season.ConstructorStandings,
                results);

        var updatedEvent = seasonEvent with
        {
            RaceCompleted = true,
            Results = results,
            CommandHistory = SeasonEngine.ToRecords(commands)
        };
        var calendar = season.Calendar.ToList();
        calendar[season.CurrentEventIndex] = updatedEvent;

        SeasonOutcome outcome = SeasonOutcome.InProgress;
        string? explanation = null;
        if (season.CurrentEventIndex == season.Calendar.Count - 1)
        {
            SeasonEvaluation evaluation = SeasonEngine.Evaluate(
                season,
                drivers,
                constructors,
                State.PlayerTeam.Budget <= 0);
            outcome = evaluation.Outcome;
            explanation = evaluation.Reason;
        }

        var updatedSeason = season with
        {
            Calendar = calendar,
            DriverStandings = drivers,
            ConstructorStandings = constructors,
            Outcome = outcome,
            OutcomeExplanation = explanation,
            Objective = outcome == SeasonOutcome.InProgress
                ? season.Objective
                : season.Objective with
                {
                    Completed = SeasonEngine.Evaluate(
                        season,
                        drivers,
                        constructors,
                        State.PlayerTeam.Budget <= 0).ObjectivesMet
                }
        };
        State = State with
        {
            Season = updatedSeason,
            Phase = outcome == SeasonOutcome.InProgress
                ? GamePhase.BetweenRaces
                : GamePhase.BetweenRaces
        };

        var raceCompletedEvent = new SeasonRaceCompletedEvent(
            DateTimeOffset.UtcNow,
            updatedSeason.Id,
            updatedEvent.Id,
            results);
        _events.Add(raceCompletedEvent);

        if (outcome != SeasonOutcome.InProgress)
        {
            SeasonEvaluation evaluation = SeasonEngine.Evaluate(
                season,
                drivers,
                constructors,
                State.PlayerTeam.Budget <= 0);
            _events.Add(new SeasonEvaluatedEvent(
                DateTimeOffset.UtcNow,
                updatedSeason.Id,
                outcome,
                evaluation.Reason));
        }

        return new CommandResult(
            true,
            null,
            outcome == SeasonOutcome.InProgress
                ? new GameEvent[] { raceCompletedEvent }
                : new GameEvent[]
                {
                    raceCompletedEvent,
                    new SeasonEvaluatedEvent(
                        DateTimeOffset.UtcNow,
                        updatedSeason.Id,
                        outcome,
                        explanation ?? "Season complete")
                });
    }

    private CommandResult ExecuteAdvanceSeasonEvent()
    {
        if (State.Season is null)
        {
            return new CommandResult(false, "Start a season first.", Array.Empty<GameEvent>());
        }

        Season season = State.Season;
        if (season.Outcome != SeasonOutcome.InProgress)
        {
            return new CommandResult(false, "The season is already complete.", Array.Empty<GameEvent>());
        }

        if (season.CurrentEventIndex >= season.Calendar.Count)
        {
            return new CommandResult(false, "There are no remaining season events.", Array.Empty<GameEvent>());
        }

        if (!season.Calendar[season.CurrentEventIndex].RaceCompleted)
        {
            return new CommandResult(false, "Complete the current race before advancing.", Array.Empty<GameEvent>());
        }

        if (season.CurrentEventIndex == season.Calendar.Count - 1)
        {
            return new CommandResult(false, "The final event cannot be advanced beyond.", Array.Empty<GameEvent>());
        }

        if (State.Phase != GamePhase.BetweenRaces)
        {
            return new CommandResult(false, "The game must be in BetweenRaces.", Array.Empty<GameEvent>());
        }

        int previousIndex = season.CurrentEventIndex;
        int newIndex = previousIndex + 1;
        State = State with
        {
            Season = season with { CurrentEventIndex = newIndex },
            Phase = GamePhase.RaceWeekend
        };

        var advancedEvent = new SeasonAdvancedEvent(
            DateTimeOffset.UtcNow,
            season.Id,
            previousIndex,
            newIndex);
        _events.Add(advancedEvent);
        return new CommandResult(true, null, new[] { advancedEvent });
    }
}
