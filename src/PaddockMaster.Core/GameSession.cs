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

        return new GameSnapshot(State.Seed, State.Phase, team);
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
}
