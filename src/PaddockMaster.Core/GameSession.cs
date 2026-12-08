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
                        staff.Rating,
                        staff.Engineering,
                        staff.Strategy,
                        staff.Development))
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
                        facility.Level,
                        FacilityUpgradeCost(facility.Level)))
                    .ToArray(),
                State.PlayerTeam.Finances is null
                    ? null
                    : new FinanceSnapshot(
                        State.PlayerTeam.Finances.Balance,
                        FinanceRules.IsBankrupt(State.PlayerTeam.Finances),
                        State.PlayerTeam.Finances.Transactions
                            .OrderByDescending(transaction => transaction.Id)
                            .Take(10)
                            .Select(transaction => new FinancialTransactionSnapshot(
                                transaction.Kind.ToString(),
                                transaction.Amount,
                                transaction.Category,
                                transaction.Description))
                            .ToArray()),
                State.PlayerTeam.Sponsors?
                    .Select(sponsor => new SponsorSnapshot(
                        sponsor.Name,
                        sponsor.PaymentAmount,
                        sponsor.ObjectiveDescription,
                        sponsor.MinimumPosition,
                        sponsor.Paid,
                        sponsor.ObjectiveMet))
                    .ToArray(),
                State.PlayerTeam.Objectives?
                    .Select(objective => new ObjectiveSnapshot(
                        objective.Name,
                        objective.Type.ToString(),
                        objective.TargetPosition,
                        objective.CurrentPosition,
                        objective.Completed,
                        objective.Evaluated))
                    .ToArray(),
                State.PlayerTeam.DevelopmentProject is null
                    ? null
                    : new DevelopmentProjectSnapshot(
                        State.PlayerTeam.DevelopmentProject.Component.ToString(),
                        State.PlayerTeam.DevelopmentProject.Progress));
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
            ApplyRecurringCostsCommand recurring => ExecuteRecurringCosts(recurring),
            ProcessSponsorPaymentsCommand sponsors => ExecuteSponsorPayments(sponsors),
            UpgradeFacilityCommand upgradeFacility => ExecuteUpgradeFacility(upgradeFacility),
            StartDevelopmentCommand startDevelopment => ExecuteStartDevelopment(startDevelopment),
            AdvanceDevelopmentCommand => ExecuteAdvanceDevelopment(),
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

        int engineerRating = _random.NextInt(60, 86);
        int strategistRating = _random.NextInt(55, 83);
        var staff = new List<Staff>
        {
            new(
                _random.NextGuid(),
                _namePools.Staff[0],
                "Chief Engineer",
                engineerRating,
                engineerRating,
                Math.Max(0, engineerRating - 10),
                Math.Max(0, engineerRating - 5)),
            new(
                _random.NextGuid(),
                _namePools.Staff[1],
                "Race Strategist",
                strategistRating,
                Math.Max(0, strategistRating - 10),
                strategistRating,
                Math.Max(0, strategistRating - 5))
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
            },
            null,
            new FinancialState(
                10_000_000,
                new[]
                {
                    new FinancialTransaction(
                        _random.NextGuid(),
                        TransactionKind.Income,
                        10_000_000,
                        "Starting budget",
                        "Initial team funding")
                }),
            new[]
            {
                new SponsorAgreement(
                    _random.NextGuid(),
                    "Apex Industries",
                    750_000,
                    "Finish in the top 8",
                    8,
                    false,
                    false)
            },
            new[]
            {
                new MeasurableObjective(
                    _random.NextGuid(),
                    "Championship objective",
                    ObjectiveType.ConstructorsPosition,
                    8,
                    12,
                    false,
                    false)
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

        bool teamCreationToManagement =
            State.Phase == GamePhase.TeamCreation &&
            command.TargetPhase == GamePhase.Management;
        bool managementToRaceWeekend =
            State.Phase == GamePhase.Management &&
            command.TargetPhase == GamePhase.RaceWeekend;
        bool raceWeekendToManagement =
            State.Phase == GamePhase.RaceWeekend &&
            command.TargetPhase == GamePhase.Management;
        bool betweenRacesToManagement =
            State.Phase == GamePhase.BetweenRaces &&
            command.TargetPhase == GamePhase.Management;
        bool managementToBetweenRaces =
            State.Phase == GamePhase.Management &&
            command.TargetPhase == GamePhase.BetweenRaces;

        if (!teamCreationToManagement &&
            !managementToRaceWeekend &&
            !raceWeekendToManagement &&
            !betweenRacesToManagement &&
            !managementToBetweenRaces)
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
        FinancialState finances = State.PlayerTeam.Finances ??
            new FinancialState(State.PlayerTeam.Budget, Array.Empty<FinancialTransaction>());
        if (finances.Balance < cost)
        {
            return new CommandResult(false, "The team does not have enough budget for R&D.", Array.Empty<GameEvent>());
        }

        var allocation = new RdAllocation(
            command.Power,
            command.Aero,
            command.Reliability);
        var updatedTeam = State.PlayerTeam with
        {
            RdAllocation = allocation,
            Finances = FinanceRules.ApplyTransaction(
                finances,
                TransactionKind.Expense,
                cost,
                "R&D",
                "Power/aero/reliability development allocation",
                _random.NextGuid())
        };
        updatedTeam = updatedTeam with
        {
            Budget = updatedTeam.Finances!.Balance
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

    private CommandResult ExecuteRecurringCosts(ApplyRecurringCostsCommand command)
    {
        return ExecuteRecurringCosts(command, $"General recurring costs");
    }

    private CommandResult ExecuteRecurringCosts(
        ApplyRecurringCostsCommand command,
        string periodKey)
    {
        _ = command;
        if (State.PlayerTeam is null)
        {
            return new CommandResult(false, "Create a team before applying costs.", Array.Empty<GameEvent>());
        }

        FinancialState finances = State.PlayerTeam.Finances ??
            new FinancialState(State.PlayerTeam.Budget, Array.Empty<FinancialTransaction>());

        string staffDescription = $"Staff costs - {periodKey}";
        string raceDescription = $"Race operations - {periodKey}";
        if (finances.Transactions.Any(transaction =>
                transaction.Description == staffDescription ||
                transaction.Description == raceDescription))
        {
            return new CommandResult(false, "Recurring costs for this period were already applied.", Array.Empty<GameEvent>());
        }

        finances = FinanceRules.ApplyTransaction(
            finances,
            TransactionKind.Expense,
            FinanceRules.StaffCost,
            "Staff",
            staffDescription,
            _random.NextGuid());
        var events = new List<GameEvent>();
        events.Add(new FinancialTransactionEvent(
            DateTimeOffset.UtcNow,
            State.PlayerTeam.Id,
            finances.Transactions[^1].Id,
            TransactionKind.Expense,
            FinanceRules.StaffCost,
            "Staff",
            staffDescription));

        finances = FinanceRules.ApplyTransaction(
            finances,
            TransactionKind.Expense,
            FinanceRules.RaceCost,
            "Race operations",
            raceDescription,
            _random.NextGuid());
        events.Add(new FinancialTransactionEvent(
            DateTimeOffset.UtcNow,
            State.PlayerTeam.Id,
            finances.Transactions[^1].Id,
            TransactionKind.Expense,
            FinanceRules.RaceCost,
            "Race operations",
            raceDescription));

        var updatedTeam = State.PlayerTeam with
        {
            Budget = finances.Balance,
            Finances = finances
        };
        State = State with { PlayerTeam = updatedTeam };
        foreach (GameEvent gameEvent in events)
        {
            _events.Add(gameEvent);
        }

        return new CommandResult(true, null, events);
    }

    private CommandResult ExecuteSponsorPayments(ProcessSponsorPaymentsCommand command)
    {
        _ = command;
        if (State.PlayerTeam is null)
        {
            return new CommandResult(false, "Create a team before processing sponsors.", Array.Empty<GameEvent>());
        }

        FinancialState finances = State.PlayerTeam.Finances ??
            new FinancialState(State.PlayerTeam.Budget, Array.Empty<FinancialTransaction>());
        var sponsors = State.PlayerTeam.Sponsors?.ToList()
            ?? new List<SponsorAgreement>();
        var events = new List<GameEvent>();

        for (int index = 0; index < sponsors.Count; index++)
        {
            SponsorAgreement sponsor = sponsors[index];
            if (sponsor.Paid)
            {
                continue;
            }

            if (!sponsor.ObjectiveMet)
            {
                events.Add(new SponsorWithheldEvent(
                    DateTimeOffset.UtcNow,
                    State.PlayerTeam.Id,
                    sponsor.Id,
                    "Sponsor objective is not currently met."));
                continue;
            }

            Guid transactionId = _random.NextGuid();
            finances = FinanceRules.ApplyTransaction(
                finances,
                TransactionKind.Income,
                sponsor.PaymentAmount,
                "Sponsor",
                $"{sponsor.Name} objective payment",
                transactionId);
            sponsors[index] = sponsor with { Paid = true };
            events.Add(new FinancialTransactionEvent(
                DateTimeOffset.UtcNow,
                State.PlayerTeam.Id,
                transactionId,
                TransactionKind.Income,
                sponsor.PaymentAmount,
                "Sponsor",
                $"{sponsor.Name} objective payment"));
            events.Add(new SponsorPaidEvent(
                DateTimeOffset.UtcNow,
                State.PlayerTeam.Id,
                sponsor.Id,
                sponsor.PaymentAmount));
        }

        var updatedTeam = State.PlayerTeam with
        {
            Budget = finances.Balance,
            Finances = finances,
            Sponsors = sponsors
        };
        State = State with { PlayerTeam = updatedTeam };
        foreach (GameEvent gameEvent in events)
        {
            _events.Add(gameEvent);
        }

        return new CommandResult(true, null, events);
    }

    private CommandResult ExecuteUpgradeFacility(UpgradeFacilityCommand command)
    {
        if (State.PlayerTeam is null)
        {
            return new CommandResult(false, "Create a team before upgrading a facility.", Array.Empty<GameEvent>());
        }

        if (State.Phase != GamePhase.Management)
        {
            return new CommandResult(false, "Facilities can only be upgraded during management.", Array.Empty<GameEvent>());
        }

        Facility? facility = State.PlayerTeam.Facilities.FirstOrDefault(
            item => string.Equals(
                item.Name,
                command.FacilityName,
                StringComparison.OrdinalIgnoreCase));
        if (facility is null)
        {
            return new CommandResult(false, $"Unknown facility: {command.FacilityName}", Array.Empty<GameEvent>());
        }

        if (facility.Level >= 5)
        {
            return new CommandResult(false, "Facility is already at the maximum level.", Array.Empty<GameEvent>());
        }

        int cost = FacilityUpgradeCost(facility.Level);
        FinancialState finances = State.PlayerTeam.Finances ??
            new FinancialState(State.PlayerTeam.Budget, Array.Empty<FinancialTransaction>());
        if (finances.Balance < cost)
        {
            return new CommandResult(false, "The team cannot afford this facility upgrade.", Array.Empty<GameEvent>());
        }

        Guid transactionId = _random.NextGuid();
        finances = FinanceRules.ApplyTransaction(
            finances,
            TransactionKind.Expense,
            cost,
            "Facility upgrade",
            $"{facility.Name} upgrade to level {facility.Level + 1}",
            transactionId);
        Facility[] facilities = State.PlayerTeam.Facilities
            .Select(item => item == facility ? item with { Level = item.Level + 1 } : item)
            .ToArray();
        var updatedTeam = State.PlayerTeam with
        {
            Budget = finances.Balance,
            Finances = finances,
            Facilities = facilities
        };
        State = State with { PlayerTeam = updatedTeam };

        var transactionEvent = new FinancialTransactionEvent(
            DateTimeOffset.UtcNow,
            updatedTeam.Id,
            transactionId,
            TransactionKind.Expense,
            cost,
            "Facility upgrade",
            $"{facility.Name} upgrade to level {facility.Level + 1}");
        var upgradedEvent = new FacilityUpgradedEvent(
            DateTimeOffset.UtcNow,
            updatedTeam.Id,
            facility.Name,
            facility.Level + 1,
            cost);
        _events.Add(transactionEvent);
        _events.Add(upgradedEvent);
        return new CommandResult(true, null, new GameEvent[] { transactionEvent, upgradedEvent });
    }

    private CommandResult ExecuteStartDevelopment(StartDevelopmentCommand command)
    {
        if (State.PlayerTeam is null)
        {
            return new CommandResult(false, "Create a team before starting development.", Array.Empty<GameEvent>());
        }

        if (State.Phase != GamePhase.Management)
        {
            return new CommandResult(false, "Development can only start during management.", Array.Empty<GameEvent>());
        }

        if (State.PlayerTeam.DevelopmentProject is not null)
        {
            return new CommandResult(false, "Complete the current development project first.", Array.Empty<GameEvent>());
        }

        const int cost = 750_000;
        FinancialState finances = State.PlayerTeam.Finances ??
            new FinancialState(State.PlayerTeam.Budget, Array.Empty<FinancialTransaction>());
        if (finances.Balance < cost)
        {
            return new CommandResult(false, "The team cannot afford this development project.", Array.Empty<GameEvent>());
        }

        Guid transactionId = _random.NextGuid();
        finances = FinanceRules.ApplyTransaction(
            finances,
            TransactionKind.Expense,
            cost,
            "R&D",
            $"{command.Component} development project",
            transactionId);
        var updatedTeam = State.PlayerTeam with
        {
            Budget = finances.Balance,
            Finances = finances,
            DevelopmentProject = new DevelopmentProject(command.Component, 0)
        };
        State = State with { PlayerTeam = updatedTeam };

        var transactionEvent = new FinancialTransactionEvent(
            DateTimeOffset.UtcNow,
            updatedTeam.Id,
            transactionId,
            TransactionKind.Expense,
            cost,
            "R&D",
            $"{command.Component} development project");
        var startedEvent = new DevelopmentStartedEvent(
            DateTimeOffset.UtcNow,
            updatedTeam.Id,
            command.Component,
            cost);
        _events.Add(transactionEvent);
        _events.Add(startedEvent);
        return new CommandResult(true, null, new GameEvent[] { transactionEvent, startedEvent });
    }

    private CommandResult ExecuteAdvanceDevelopment()
    {
        if (State.PlayerTeam is null)
        {
            return new CommandResult(false, "Create a team before advancing development.", Array.Empty<GameEvent>());
        }

        if (State.Phase != GamePhase.Management)
        {
            return new CommandResult(false, "Development can only progress during management.", Array.Empty<GameEvent>());
        }

        DevelopmentProject? project = State.PlayerTeam.DevelopmentProject;
        if (project is null)
        {
            return new CommandResult(false, "There is no active development project.", Array.Empty<GameEvent>());
        }

        int staffSkill = State.PlayerTeam.Staff.Count == 0
            ? 0
            : (int)Math.Round(State.PlayerTeam.Staff.Average(staff => staff.Development));
        int factoryLevel = State.PlayerTeam.Facilities
            .FirstOrDefault(facility => facility.Name == "Factory")?.Level ?? 1;
        string supportingFacilityName = project.Component == VehicleComponent.Aerodynamics
            ? "Wind Tunnel"
            : "Factory";
        int supportingFacilityLevel = State.PlayerTeam.Facilities
            .FirstOrDefault(facility => facility.Name == supportingFacilityName)?.Level ?? 1;

        int progressGain = 20 + staffSkill / 5 +
            (factoryLevel - 1) * 5 +
            (supportingFacilityLevel - 1) * 5;
        int previousProgress = project.Progress;
        int newProgress = Math.Min(100, previousProgress + progressGain);
        bool completed = newProgress >= 100;
        var upgrades = State.PlayerTeam.ComponentUpgrades?.ToList()
            ?? new List<ComponentUpgrade>();
        if (completed)
        {
            upgrades.Add(new ComponentUpgrade(project.Component, 2));
        }

        var updatedTeam = State.PlayerTeam with
        {
            DevelopmentProject = completed
                ? null
                : project with { Progress = newProgress },
            ComponentUpgrades = upgrades
        };
        State = State with { PlayerTeam = updatedTeam };

        var progressedEvent = new DevelopmentProgressedEvent(
            DateTimeOffset.UtcNow,
            updatedTeam.Id,
            project.Component,
            previousProgress,
            newProgress);
        _events.Add(progressedEvent);
        var resultEvents = new List<GameEvent> { progressedEvent };
        if (completed)
        {
            var completedEvent = new DevelopmentCompletedEvent(
                DateTimeOffset.UtcNow,
                updatedTeam.Id,
                project.Component,
                2);
            _events.Add(completedEvent);
            resultEvents.Add(completedEvent);
        }

        return new CommandResult(true, null, resultEvents);
    }

    private static int FacilityUpgradeCost(int currentLevel)
    {
        return currentLevel >= 5
            ? 0
            : (currentLevel + 1) * 500_000;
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
            State.PlayerTeam.Name,
            State.PlayerTeam);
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

        int constructorPosition = 1 +
            constructors.TakeWhile(standing =>
                standing.TeamName != State.PlayerTeam.Name).Count();
        bool finalEvent =
            season.CurrentEventIndex == season.Calendar.Count - 1;

        var objectives = State.PlayerTeam.Objectives?
            .Select(objective =>
            {
                int currentPosition = objective.Type == ObjectiveType.ConstructorsPosition
                    ? constructorPosition
                    : 1;
                bool completed = currentPosition > 0 &&
                    currentPosition <= objective.TargetPosition;
                return objective with
                {
                    CurrentPosition = currentPosition,
                    Completed = completed,
                    Evaluated = finalEvent || objective.Evaluated
                };
            })
            .ToArray();
        var sponsors = State.PlayerTeam.Sponsors?
            .Select(sponsor => sponsor with
            {
                ObjectiveMet = constructorPosition > 0 &&
                    constructorPosition <= sponsor.MinimumPosition
            })
            .ToArray();
        var objectivesTeam = State.PlayerTeam with
        {
            Objectives = objectives,
            Sponsors = sponsors
        };
        State = State with { PlayerTeam = objectivesTeam };

        if (objectives is not null)
        {
            foreach (MeasurableObjective objective in objectives)
            {
                var objectiveEvent = new ObjectiveUpdatedEvent(
                    DateTimeOffset.UtcNow,
                    objectivesTeam.Id,
                    objective.Id,
                    objective.CurrentPosition,
                    objective.Completed);
                _events.Add(objectiveEvent);
            }
        }

        CommandResult sponsorResult = ExecuteSponsorPayments(
            new ProcessSponsorPaymentsCommand());
        if (!sponsorResult.Succeeded)
        {
            return sponsorResult;
        }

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
        string raceKey = $"Race weekend {previousIndex + 1}";
        CommandResult recurring = ExecuteRecurringCosts(
            new ApplyRecurringCostsCommand(),
            raceKey);
        if (!recurring.Succeeded)
        {
            return recurring;
        }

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
