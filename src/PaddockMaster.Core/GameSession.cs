namespace PaddockMaster.Core;

public sealed partial class GameSession
{
    private readonly SeededRandom _random;
    private readonly NamePools _namePools;
    private readonly List<GameEvent> _events = new();

    public GameState State { get; private set; }

    public IReadOnlyList<GameEvent> Events => _events;

    /// <summary>
    /// Creates and starts the current event's deterministic race without changing game state.
    /// The player's race plans are queued as its first orders.
    /// </summary>
    public RaceSimulation CreateCurrentSeasonRaceSimulation()
    {
        string? validationError = GetCurrentSeasonRaceValidationError();
        if (validationError is not null)
        {
            throw new InvalidOperationException(validationError);
        }

        return CreateCurrentSeasonRaceSimulationUnchecked(withPlan: true);
    }

    public ResolvedCarRatings ExplainCarRatings()
    {
        if (State.PlayerTeam is null)
        {
            throw new InvalidOperationException("Create a team before explaining car ratings.");
        }

        return new CarRatingResolver().Resolve(State.PlayerTeam);
    }

    /// <summary>One part's upgrade tree, with lap time effects for the player's car.</summary>
    public PartTreeSnapshot GetPartTree(CarPart part)
    {
        if (State.PlayerTeam is null)
        {
            throw new InvalidOperationException("Create a team before viewing parts.");
        }

        CarAttributes car = new CarRatingResolver().Resolve(State.PlayerTeam).Attributes;
        return CarDevelopmentView.BuildTree(State.PlayerTeam, car, part);
    }

    /// <summary>The car view: strengths against the field, best tracks and the upgrades the team asks for.</summary>
    public CarProfileSnapshot GetCarProfile()
    {
        if (State.PlayerTeam is null)
        {
            throw new InvalidOperationException("Create a team before viewing the car.");
        }

        return CarProfile.Build(
            State.PlayerTeam,
            State.AiTeams ?? Array.Empty<Team>(),
            State.Season,
            State.PlayerTeam.Drivers,
            State.SeasonNumber);
    }

    /// <summary>How each round of the season suits the car, what the track asks for and the team's record there.</summary>
    public IReadOnlyList<CircuitOutlookSnapshot> GetSeasonOutlook()
    {
        if (State.PlayerTeam is null)
        {
            throw new InvalidOperationException("Create a team before viewing the season.");
        }

        return SeasonOutlook.Build(
            State.PlayerTeam,
            GetCarProfile(),
            SeasonCalendar.Build(State.Season, State.PlayerTeam.Name, State.RaceLength),
            State.Season,
            CareerHistorySnapshot()?.Select(season => season.Calendar).ToArray() ?? Array.Empty<CalendarSnapshot>());
    }

    /// <summary>The season's money: what came and went, where the balance is heading and what it buys.</summary>
    public FinanceOutlookSnapshot GetFinanceOutlook()
    {
        if (State.PlayerTeam is null)
        {
            throw new InvalidOperationException("Create a team before viewing the finances.");
        }

        return FinanceOutlook.Build(
            State.PlayerTeam,
            State.Season,
            SeasonCalendar.Build(State.Season, State.PlayerTeam.Name, State.RaceLength),
            GetCarProfile().Suggestions,
            State.Season?.ConstructorsTargetPosition ?? BoardTarget());
    }

    /// <summary>The career's trophies and firsts, and where the next trophy may come from.</summary>
    public CareerOutlookSnapshot GetCareerOutlook()
    {
        if (State.PlayerTeam is null)
        {
            throw new InvalidOperationException("Create a team before viewing the career.");
        }

        return CareerOutlook.Build(
            State.PlayerTeam.Name,
            CareerHistorySnapshot() ?? Array.Empty<PastSeasonSnapshot>(),
            State.Season is null
                ? null
                : new PastSeasonSnapshot(State.Season.Number, State.Season.Review, SeasonCalendar.Build(State.Season, State.PlayerTeam.Name)),
            GetSeasonOutlook(),
            State.Season?.ConstructorsTargetPosition ?? BoardTarget());
    }

    /// <summary>The championship tables, your own fight in them, and what each finish is worth.</summary>
    public StandingsOutlookSnapshot GetStandingsOutlook()
    {
        if (State.PlayerTeam is null)
        {
            throw new InvalidOperationException("Create a team before viewing the standings.");
        }

        return StandingsOutlook.Build(
            State.PlayerTeam,
            State.AiTeams ?? Array.Empty<Team>(),
            State.Season,
            State.CareerHistory?.LastOrDefault(),
            SeasonCalendar.Build(State.Season, State.PlayerTeam.Name, State.RaceLength),
            State.Season?.ConstructorsTargetPosition ?? BoardTarget(),
            DriverTarget());
    }

    /// <summary>The sponsor's deal and the money that depends on the final place; null without a sponsor.</summary>
    public SponsorOutlookSnapshot? GetSponsorOutlook()
    {
        FinanceOutlookSnapshot money = GetFinanceOutlook();
        int teams = 1 + (State.AiTeams?.Count ?? 0);
        return SponsorOutlook.Build(
            money.ToCome,
            State.PlayerTeam!.Name,
            State.Season,
            State.Season?.Calendar.Count ?? SeasonCalendar.Circuits.Count,
            State.Season?.ConstructorStandings.Count ?? teams,
            State.Season?.DriverStandings.Count ?? teams * 2,
            DriverTarget(),
            LastReview() is { TargetMet: false });
    }

    /// <summary>The place the board wants for the best driver, this season or the next.</summary>
    private int DriverTarget() =>
        State.Season?.Objective.MaximumFinalPosition ?? CareerRules.DriverObjective(BoardTarget());

    private void AddNews(NewsKind kind, string text)
    {
        int round = State.Season is null ? 0 : State.Season.CurrentEventIndex + 1;
        State = State with { News = NewsLog.Add(State.News, new NewsItem(round, kind, text)) };
    }

    /// <summary>The circuit of the next race still to run, or null outside a season.</summary>
    private Circuit? NextCircuit() =>
        NextRaceIndex is int index ? SeasonCalendar.Find(State.Season!.Calendar[index].Name) : null;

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
                        driver.Potential,
                        driver.Id,
                        driver.Age))
                    .ToArray(),
                State.PlayerTeam.Staff
                    .Select(ToSnapshot)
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
                        .ToArray(),
                    ratings.Attributes,
                    ratings.Chassis.Value),
                State.PlayerTeam.Facilities
                    .Select(facility => FacilityRules.View(State.PlayerTeam, facility))
                    .ToArray(),
                State.PlayerTeam.Finances is null
                    ? null
                    : new FinanceSnapshot(
                        State.PlayerTeam.Finances.Balance,
                        FinanceRules.IsBankrupt(State.PlayerTeam.Finances),
                        State.PlayerTeam.Finances.Transactions
                            .Reverse()
                            .Take(10)
                            .Select(transaction => new FinancialTransactionSnapshot(
                                transaction.Kind.ToString(),
                                transaction.Amount,
                                transaction.Category,
                                transaction.Description))
                            .ToArray(),
                        State.PlayerTeam.Finances.Transactions
                            .GroupBy(transaction => transaction.Category)
                            .Select(group => new FinanceCategorySnapshot(
                                group.Key,
                                group.Where(item => item.Kind == TransactionKind.Income).Sum(item => item.Amount),
                                group.Where(item => item.Kind == TransactionKind.Expense).Sum(item => item.Amount)))
                            .ToArray(),
                        FinanceOutlook.Season(State.PlayerTeam, State.Season)),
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
                        State.PlayerTeam.DevelopmentProject.Progress),
                GetDriverContracts(State.PlayerTeam)
                    .Select(contract =>
                    {
                        Driver? driver = State.PlayerTeam.Drivers
                            .FirstOrDefault(item => item.Id == contract.DriverId);
                        return new DriverContractSnapshot(
                            contract.DriverId,
                            driver?.Name ?? "Unknown driver",
                            contract.SalaryPerRace,
                            contract.SeasonsRemaining,
                            DriverContractRules.GetReleaseFee(contract, RacesLeftThisSeason()),
                            DriverContractRules.RacesLeft(contract, RacesLeftThisSeason()),
                            ExtensionSalary(contract, driver));
                    })
                    .ToArray(),
                CarDevelopmentView.Build(State.PlayerTeam, NextCircuit()),
                StaffRules.RacingCost(State.PlayerTeam));
        }

        SeasonSnapshot? seasonSnapshot = State.Season is null
            ? null
            : new SeasonSnapshot(
                State.Season.Calendar
                    .Select((seasonEvent, index) => new SeasonEventSnapshot(
                        seasonEvent.Name,
                        seasonEvent.LapCount,
                        seasonEvent.RaceCompleted,
                        seasonEvent.Practice is null
                            ? null
                            : new PracticeResultSnapshot(
                                seasonEvent.Practice.Focus,
                                seasonEvent.Practice.RatingBonus),
                        seasonEvent.Results,
                        seasonEvent.Weekend,
                        seasonEvent.Report,
                        // Only the round at hand has a forecast, the one the circuit guide shows.
                        index == NextRaceIndex ? RaceForecast(seasonEvent) : null))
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
                State.Season.OutcomeExplanation,
                State.Season.Number,
                State.Season.Review);

        IReadOnlyList<DriverMarketSnapshot>? driverMarket = State.AvailableDrivers?
            .Select(driver =>
            {
                int rate = DriverContractRules.SuggestedSalaryPerRace(driver.Pace);
                ContractTalks? talks = TalksWith(driver.Id);
                return new DriverMarketSnapshot(
                    driver.Id,
                    driver.Name,
                    driver.Pace,
                    driver.Potential,
                    rate,
                    CurrentAsk(driver.Id, rate),
                    OffersLeft(driver.Id),
                    talks?.ClosedReason,
                    talks?.ClosedRaces ?? 0,
                    driver.Age);
            })
            .ToArray();
        return new GameSnapshot(
            State.Seed,
            State.Phase,
            team,
            seasonSnapshot,
            driverMarket,
            GetMaximumContractSeasons(),
            SeasonCalendar.Build(State.Season, State.PlayerTeam?.Name, State.RaceLength),
            State.News,
            StaffMarketSnapshot(),
            StaffOfferSnapshot(),
            State.SeasonNumber,
            CareerHistorySnapshot(),
            CareerOver(),
            RivalsSnapshot(),
            State.RaceLength,
            MailSnapshots(),
            Todos());
    }

    private GameSession(
        GameState state,
        NamePools namePools,
        SeededRandom? random = null)
    {
        State = state;
        _namePools = namePools;
        _random = random ?? new SeededRandom(state.RandomState);
    }

    public static GameSession Create(int seed, NamePools namePools)
    {
        var state = new GameState(
            seed,
            new SeededRandom(seed).State,
            GamePhase.TeamCreation,
            null,
            null,
            SaveVersion: SaveMigrations.CurrentVersion);

        return new GameSession(state, namePools);
    }

    internal static GameSession Restore(GameState state, NamePools namePools)
    {
        var session = new GameSession(WithWeekendOpen(WithUniqueNames(WithFullStaff(WithPersonNames(state)))), namePools);
        session.OpenInbox();
        if (session.ReviewFinishedSeason() is not null)
        {
            session.State = session.State with { RandomState = session._random.State };
        }

        return session;
    }

    public CommandResult Execute(GameCommand command)
    {
        CommandResult result = command switch
        {
            CreateTeamCommand createTeam => ExecuteCreateTeam(createTeam),
            AdvancePhaseCommand advancePhase => ExecuteAdvancePhase(advancePhase),
            AllocateRdCommand allocateRd => ExecuteAllocateRd(allocateRd),
            ApplyRecurringCostsCommand recurring => ExecuteRecurringCosts(recurring),
            ApplyDriverPayrollCommand payroll => ExecuteApplyDriverPayroll(payroll),
            EvaluateAiSponsorObjectivesCommand sponsorObjectives =>
                ExecuteEvaluateAiSponsorObjectives(sponsorObjectives),
            ProcessSponsorPaymentsCommand sponsors => ExecuteSponsorPayments(sponsors),
            UpgradeFacilityCommand upgradeFacility => ExecuteUpgradeFacility(upgradeFacility),
            StartDevelopmentCommand startDevelopment => ExecuteStartDevelopment(startDevelopment),
            SignDriverCommand signDriver => ExecuteSignDriver(signDriver),
            ReleaseDriverCommand releaseDriver => ExecuteReleaseDriver(releaseDriver),
            AdvanceDevelopmentCommand => ExecuteAdvanceDevelopment(),
            StartPartProjectCommand startProject => ExecuteStartPartProject(startProject),
            ReplacePartCommand replacePart => ExecuteReplacePart(replacePart),
            HireStaffCommand hire => ExecuteHireStaff(hire),
            FireStaffCommand fire => ExecuteFireStaff(fire),
            AnswerStaffOfferCommand answer => ExecuteAnswerStaffOffer(answer),
            StartSeasonCommand startSeason => ExecuteStartSeason(startSeason),
            RunPracticeCommand practice => ExecuteRunPractice(practice),
            RunTrackSessionCommand trackSession => ExecuteRunTrackSession(trackSession),
            SetCarSetupCommand setup => ExecuteSetCarSetup(setup),
            SaveCarSetupCommand saveSetup => ExecuteSaveCarSetup(saveSetup),
            SetRaceStrategyCommand strategy => ExecuteSetRaceStrategy(strategy),
            CompleteCurrentSeasonRaceCommand completeRace => ExecuteCompleteCurrentRace(completeRace),
            AdvanceToNextSeasonEventCommand advanceEvent => ExecuteAdvanceSeasonEvent(),
            StartNextSeasonCommand => ExecuteStartNextSeason(),
            SetRaceLengthCommand length => ExecuteSetRaceLength(length),
            ExtendDriverContractCommand extend => ExecuteExtendDriverContract(extend),
            ReadMailCommand read => ExecuteReadMail(read),
            PutOffTodoCommand putOff => ExecutePutOffTodo(putOff),
            RenewStaffCommand renew => ExecuteRenewStaff(renew),
            SetDealEndCommand dealEnd => ExecuteSetDealEnd(dealEnd),
            SetStaffJobCommand job => ExecuteSetStaffJob(job),
            SwapRaceEngineersCommand => ExecuteSwapRaceEngineers(),
            SignNextSeasonDriverCommand next => ExecuteSignNextSeasonDriver(next),
            StartInterviewsCommand interviews => ExecuteStartInterviews(interviews),
            AskInterviewQuestionCommand question => ExecuteAskInterviewQuestion(question),
            BookTestDayCommand testDay => ExecuteBookTestDay(testDay),
            DropInterviewCommand drop => ExecuteDropInterview(drop),
            _ => new CommandResult(false, $"Unsupported command: {command.GetType().Name}", Array.Empty<GameEvent>())
        };
        if (State.RandomState != _random.State)
        {
            State = State with { RandomState = _random.State };
        }

        return result;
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

        DriverContract[] driverContracts = drivers
            .Select(driver => new DriverContract(
                driver.Id,
                DriverContractRules.SuggestedSalaryPerRace(driver.Pace),
                CareerRules.InitialContractSeasons(driver.Name)))
            .ToArray();

        var availableDrivers = new List<Driver>();
        foreach (string driverName in availableDriverNames)
        {
            int pace = _random.NextInt(45, 86);
            int potentialMinimum = Math.Max(pace - 4, 40);
            int potentialMaximum = Math.Min(pace + 15, 95);
            availableDrivers.Add(new Driver(
                _random.NextGuid(),
                driverName,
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
            Car.FromLegacy(
                _random.NextInt(55, 76),
                _random.NextInt(55, 76),
                _random.NextInt(55, 76),
                command.TeamName.Trim()),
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
                    "Finish in the top 6",
                    6,
                    false,
                    false)
            },
            new[]
            {
                new MeasurableObjective(
                    _random.NextGuid(),
                    "Championship objective",
                    ObjectiveType.ConstructorsPosition,
                    6,
                    LeagueGenerator.TeamCount,
                    false,
                    false)
            },
            DriverContracts: driverContracts);

        Team[] aiTeams = generated.League.Teams
            .Where(leagueTeam => leagueTeam.Name != team.Name)
            .Select(CreateAiTeam)
            .ToArray();
        State = State with
        {
            RandomState = _random.State,
            PlayerTeam = team,
            League = generated.League,
            AvailableDrivers = availableDrivers,
            AiTeams = aiTeams,
            AiCommandHistory = Array.Empty<AiCommandRecord>()
        };
        State = WithFutures(WithUniqueNames(WithFullStaff(State)));
        team = State.PlayerTeam!;

        var createdEvent = new TeamCreatedEvent(
            DateTimeOffset.UtcNow,
            team.Id,
            team.Name);
        _events.Add(createdEvent);
        var creationEvents = new List<GameEvent> { createdEvent };
        foreach (Team aiTeam in aiTeams)
        {
            var aiCreatedEvent = new AiTeamCreatedEvent(
                DateTimeOffset.UtcNow,
                aiTeam.Id,
                aiTeam.Name);
            _events.Add(aiCreatedEvent);
            creationEvents.Add(aiCreatedEvent);
        }

        SendWelcomeMail();

        return new CommandResult(true, null, creationEvents);
    }

    private Team CreateAiTeam(LeagueTeam leagueTeam)
    {
        const int initialBudget = 10_000_000;
        var drivers = Enumerable.Range(1, 2)
            .Select(index =>
            {
                // Drivers stay close to their team's level so one lucky pair
                // cannot run away with the season.
                int pace = Math.Clamp(
                    leagueTeam.Strength + _random.NextInt(-4, 5),
                    40,
                    95);
                return new Driver(
                    _random.NextGuid(),
                    SeasonEngine.GetOpponentDriverName(leagueTeam.Name, index),
                    pace,
                    new PotentialRange(
                        Math.Max(40, pace - 4),
                        Math.Min(95, pace + 12)));
            })
            .ToArray();
        var contracts = drivers
            .Select(driver => new DriverContract(
                driver.Id,
                DriverContractRules.SuggestedSalaryPerRace(driver.Pace),
                CareerRules.InitialContractSeasons(driver.Name)))
            .ToArray();
        int engineerRating = Math.Clamp(
            leagueTeam.Strength + _random.NextInt(-10, 11),
            30,
            90);
        int strategistRating = Math.Clamp(
            leagueTeam.Strength + _random.NextInt(-10, 11),
            30,
            90);
        var staff = new[]
        {
            new Staff(
                _random.NextGuid(),
                StaffRules.PersonName($"{leagueTeam.Name} Chief Engineer"),
                "Chief Engineer",
                engineerRating,
                engineerRating,
                Math.Max(0, engineerRating - 10),
                Math.Max(0, engineerRating - 5)),
            new Staff(
                _random.NextGuid(),
                StaffRules.PersonName($"{leagueTeam.Name} Race Strategist"),
                "Race Strategist",
                strategistRating,
                Math.Max(0, strategistRating - 10),
                strategistRating,
                Math.Max(0, strategistRating - 5))
        };
        return new Team(
            leagueTeam.Id,
            leagueTeam.Name,
            initialBudget,
            drivers,
            staff,
            Car.FromLegacy(
                leagueTeam.Strength,
                leagueTeam.Strength,
                leagueTeam.Strength,
                leagueTeam.Name),
            new[]
            {
                new Facility("Factory", 1),
                new Facility("Wind Tunnel", 1)
            },
            Finances: new FinancialState(
                initialBudget,
                new[]
                {
                    new FinancialTransaction(
                        _random.NextGuid(),
                        TransactionKind.Income,
                        initialBudget,
                        "Starting budget",
                        "Initial team funding")
                }),
            Sponsors: new[]
            {
                new SponsorAgreement(
                    _random.NextGuid(),
                    $"{leagueTeam.Name} Sponsor",
                    750_000,
                    "Finish in the top 6",
                    6,
                    false,
                    false)
            },
            Objectives: new[]
            {
                new MeasurableObjective(
                    _random.NextGuid(),
                    "Championship objective",
                    ObjectiveType.ConstructorsPosition,
                    6,
                    LeagueGenerator.TeamCount,
                    false,
                    false)
            },
            DriverContracts: contracts);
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

        if (managementToRaceWeekend &&
            State.Season is not null &&
            !HasValidDriverLineup(State.PlayerTeam))
        {
            return new CommandResult(
                false,
                "A race weekend requires two drivers with active contracts.",
                Array.Empty<GameEvent>());
        }

        if (managementToBetweenRaces &&
            State.Season is not null &&
            !HasValidDriverLineup(State.PlayerTeam))
        {
            return new CommandResult(
                false,
                "Sign a replacement driver before continuing the season.",
                Array.Empty<GameEvent>());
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

        if (State.Phase == GamePhase.TeamCreation)
        {
            return new CommandResult(false, SetUpFirst("R&D is allocated"), Array.Empty<GameEvent>());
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

    /// <summary>Pays <paramref name="team"/> the prize money its cars earned in <paramref name="results"/>.</summary>
    private (Team Team, GameEvent? Event) PayPrizeMoney(Team team, IReadOnlyList<RaceResult> results, string eventName)
    {
        int prize = results
            .Where(result => result.TeamName == team.Name)
            .Sum(result => FinanceRules.PrizeMoney(result.Position));
        if (prize <= 0)
        {
            return (team, null);
        }

        FinancialState finances = team.Finances ??
            new FinancialState(team.Budget, Array.Empty<FinancialTransaction>());
        string description = $"Prize money - {eventName}";
        Guid transactionId = _random.NextGuid();
        finances = FinanceRules.ApplyTransaction(
            finances,
            TransactionKind.Income,
            prize,
            FinanceRules.PrizeCategory,
            description,
            transactionId);
        var prizeEvent = new FinancialTransactionEvent(
            DateTimeOffset.UtcNow,
            team.Id,
            transactionId,
            TransactionKind.Income,
            prize,
            FinanceRules.PrizeCategory,
            description);
        return (team with { Budget = finances.Balance, Finances = finances }, prizeEvent);
    }

    private CommandResult ExecuteRecurringCosts(ApplyRecurringCostsCommand command)
    {
        if (State.PlayerTeam is null)
        {
            return new CommandResult(false, "Create a team before applying costs.", Array.Empty<GameEvent>());
        }

        string periodKey = command.PeriodKey ?? "General recurring costs";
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

        // Staff are paid their wages; a good operations manager trims running costs.
        int staffCost = StaffRules.Wages(State.PlayerTeam);
        int raceCost = StaffRules.RaceOperationsCost(State.PlayerTeam);
        finances = FinanceRules.ApplyTransaction(
            finances,
            TransactionKind.Expense,
            staffCost,
            "Staff",
            staffDescription,
            _random.NextGuid());
        var events = new List<GameEvent>();
        events.Add(new FinancialTransactionEvent(
            DateTimeOffset.UtcNow,
            State.PlayerTeam.Id,
            finances.Transactions[^1].Id,
            TransactionKind.Expense,
            staffCost,
            "Staff",
            staffDescription));

        finances = FinanceRules.ApplyTransaction(
            finances,
            TransactionKind.Expense,
            raceCost,
            "Race operations",
            raceDescription,
            _random.NextGuid());
        events.Add(new FinancialTransactionEvent(
            DateTimeOffset.UtcNow,
            State.PlayerTeam.Id,
            finances.Transactions[^1].Id,
            TransactionKind.Expense,
            raceCost,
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

    private CommandResult ExecuteEvaluateAiSponsorObjectives(
        EvaluateAiSponsorObjectivesCommand command)
    {
        if (State.PlayerTeam is null)
        {
            return new CommandResult(
                false,
                "Create a team before evaluating sponsor objectives.",
                Array.Empty<GameEvent>());
        }

        Team team = State.PlayerTeam;
        var sponsors = team.Sponsors?.ToArray();
        if (sponsors is null || sponsors.Length == 0)
        {
            return new CommandResult(true, null, Array.Empty<GameEvent>());
        }

        int teamPosition = 1 + command.ConstructorStandings
            .TakeWhile(standing => standing.TeamName != team.Name)
            .Count();
        var events = new List<GameEvent>();
        for (int index = 0; index < sponsors.Length; index++)
        {
            SponsorAgreement sponsor = sponsors[index];
            bool objectiveMet = teamPosition <= sponsor.MinimumPosition;
            if (sponsor.ObjectiveMet == objectiveMet)
            {
                continue;
            }

            sponsors[index] = sponsor with { ObjectiveMet = objectiveMet };
            events.Add(new SponsorObjectiveUpdatedEvent(
                DateTimeOffset.UtcNow,
                team.Id,
                sponsor.Id,
                teamPosition,
                objectiveMet));
        }

        State = State with
        {
            PlayerTeam = team with { Sponsors = sponsors }
        };
        _events.AddRange(events);

        CommandResult paymentResult = Execute(new ProcessSponsorPaymentsCommand());
        events.AddRange(paymentResult.Events);
        return new CommandResult(
            paymentResult.Succeeded,
            paymentResult.Error,
            events);
    }

    private CommandResult ExecuteSignDriver(SignDriverCommand command)
    {
        if (State.PlayerTeam is null)
        {
            return new CommandResult(false, "Create a team before signing a driver.", Array.Empty<GameEvent>());
        }

        if (State.Phase == GamePhase.TeamCreation)
        {
            return new CommandResult(false, SetUpFirst("Drivers are signed"), Array.Empty<GameEvent>());
        }

        if (State.Season is not null && State.Season.Outcome != SeasonOutcome.InProgress)
        {
            return new CommandResult(false, "The season is over: sign drivers once the next season is set up.", Array.Empty<GameEvent>());
        }

        if (State.PlayerTeam.Drivers.Count >= 2)
        {
            return new CommandResult(false, "Release a driver before signing a replacement.", Array.Empty<GameEvent>());
        }

        int maximumContractSeasons = GetMaximumContractSeasons();
        if (command.ContractSeasons < 1 || command.ContractSeasons > maximumContractSeasons)
        {
            return new CommandResult(
                false,
                $"Contract length must be between 1 and {maximumContractSeasons} seasons.",
                Array.Empty<GameEvent>());
        }

        if (command.SalaryPerRace <= 0)
        {
            return new CommandResult(false, "Salary per race must be positive.", Array.Empty<GameEvent>());
        }

        Driver? driver = State.AvailableDrivers?
            .FirstOrDefault(candidate => candidate.Id == command.DriverId);
        if (driver is null)
        {
            return new CommandResult(false, "That driver is not available in the market.", Array.Empty<GameEvent>());
        }

        IReadOnlyList<DriverContract> contracts = GetDriverContracts(State.PlayerTeam);
        if (contracts.Any(contract => contract.DriverId == driver.Id))
        {
            return new CommandResult(false, "The driver already has a team contract.", Array.Empty<GameEvent>());
        }

        if (TalksClosed(driver.Id, driver.Name) is string closed)
        {
            return new CommandResult(false, closed, Array.Empty<GameEvent>());
        }

        if (DealFor(driver.Id) is NextSeasonDeal signedElsewhere)
        {
            return Fail($"{driver.Name} has signed for {signedElsewhere.TeamName} for next season and wants to wait.");
        }

        if (command.ContractSeasons > 1 && NextSeasonRules.OpenSeats(State.PlayerTeam, State.NextSeasonDeals) == 0)
        {
            return Fail("Both seats are taken for next season: offer a deal to the end of this one.");
        }

        FinancialState finances = State.PlayerTeam.Finances ??
            new FinancialState(State.PlayerTeam.Budget, Array.Empty<FinancialTransaction>());
        // Only this season's wages have to be in the bank: later seasons are
        // paid from later seasons' money.
        int racesLeft = RacesLeftThisSeason();
        long existingCommitment = contracts.Sum(contract =>
            (long)contract.SalaryPerRace * racesLeft);
        long newCommitment = (long)command.SalaryPerRace * racesLeft;
        if (existingCommitment + newCommitment > finances.Balance)
        {
            return new CommandResult(
                false,
                "The team cannot afford the committed salaries for this contract.",
                Array.Empty<GameEvent>());
        }

        if (Negotiate(
                driver.Id,
                driver.Name,
                DriverContractRules.SuggestedSalaryPerRace(driver.Pace),
                command.SalaryPerRace) is ContractOfferRefusedEvent refused)
        {
            return new CommandResult(true, null, new GameEvent[] { refused });
        }

        DriverContract newContract = new(
            driver.Id,
            command.SalaryPerRace,
            command.ContractSeasons);
        var updatedTeam = State.PlayerTeam with
        {
            Drivers = State.PlayerTeam.Drivers.Append(driver).ToArray(),
            DriverContracts = contracts.Append(newContract).ToArray()
        };
        Driver[] updatedMarket = State.AvailableDrivers!
            .Where(candidate => candidate.Id != driver.Id)
            .ToArray();
        Season? updatedSeason = AddDriverToSeasonStandings(State.Season, driver, updatedTeam.Name);
        LogPace(driver, CurrentRound);
        State = State with
        {
            PlayerTeam = updatedTeam,
            AvailableDrivers = updatedMarket,
            Season = updatedSeason
        };

        AddNews(NewsKind.Team, $"{driver.Name} signs for {CareerRules.Seasons(command.ContractSeasons)}");
        var signedEvent = new DriverSignedEvent(
            DateTimeOffset.UtcNow,
            updatedTeam.Id,
            driver.Id,
            driver.Name,
            command.SalaryPerRace,
            command.ContractSeasons);
        _events.Add(signedEvent);
        return new CommandResult(true, null, new[] { signedEvent });
    }

    private CommandResult ExecuteReleaseDriver(ReleaseDriverCommand command)
    {
        if (State.PlayerTeam is null)
        {
            return new CommandResult(false, "Create a team before releasing a driver.", Array.Empty<GameEvent>());
        }

        if (State.Phase == GamePhase.TeamCreation)
        {
            return new CommandResult(false, SetUpFirst("Drivers are released"), Array.Empty<GameEvent>());
        }

        Driver? driver = State.PlayerTeam.Drivers
            .FirstOrDefault(candidate => candidate.Id == command.DriverId);
        if (driver is null)
        {
            return new CommandResult(false, "That driver is not on the team.", Array.Empty<GameEvent>());
        }

        if (State.PlayerTeam.Drivers.Count <= 1)
        {
            return new CommandResult(false, "A team must retain at least one contracted driver.", Array.Empty<GameEvent>());
        }

        IReadOnlyList<DriverContract> contracts = GetDriverContracts(State.PlayerTeam);
        DriverContract? contract = contracts.FirstOrDefault(
            item => item.DriverId == driver.Id);
        if (contract is null)
        {
            return new CommandResult(false, "The driver does not have an active contract.", Array.Empty<GameEvent>());
        }

        int releaseFee = DriverContractRules.GetReleaseFee(contract, RacesLeftThisSeason());
        FinancialState finances = State.PlayerTeam.Finances ??
            new FinancialState(State.PlayerTeam.Budget, Array.Empty<FinancialTransaction>());
        if (finances.Balance < releaseFee)
        {
            return new CommandResult(false, "The team cannot afford this driver's release fee.", Array.Empty<GameEvent>());
        }

        Guid transactionId = _random.NextGuid();
        finances = FinanceRules.ApplyTransaction(
            finances,
            TransactionKind.Expense,
            releaseFee,
            "Driver release",
            $"{driver.Name} contract release",
            transactionId);
        var updatedTeam = State.PlayerTeam with
        {
            Drivers = State.PlayerTeam.Drivers
                .Where(candidate => candidate.Id != driver.Id)
                .ToArray(),
            DriverContracts = contracts
                .Where(item => item.DriverId != driver.Id)
                .ToArray(),
            Budget = finances.Balance,
            Finances = finances
        };
        Driver[] updatedMarket = (State.AvailableDrivers ?? Array.Empty<Driver>())
            .Append(driver)
            .OrderBy(candidate => candidate.Name, StringComparer.Ordinal)
            .ToArray();
        State = State with
        {
            RandomState = _random.State,
            PlayerTeam = updatedTeam,
            AvailableDrivers = updatedMarket,
            Season = RemoveDriverFromSeasonStandings(State.Season, driver, updatedTeam.Name)
        };
        CloseTalks(driver.Id, TalksClosedReason.Released);
        CloseMail(driver.Id, $"You released {driver.Name}.");

        var transactionEvent = new FinancialTransactionEvent(
            DateTimeOffset.UtcNow,
            updatedTeam.Id,
            transactionId,
            TransactionKind.Expense,
            releaseFee,
            "Driver release",
            $"{driver.Name} contract release");
        AddNews(NewsKind.Team, $"{driver.Name} released from the team");
        var releasedEvent = new DriverReleasedEvent(
            DateTimeOffset.UtcNow,
            updatedTeam.Id,
            driver.Id,
            driver.Name,
            releaseFee);
        _events.Add(transactionEvent);
        _events.Add(releasedEvent);
        return new CommandResult(
            true,
            null,
            new GameEvent[] { transactionEvent, releasedEvent });
    }

    private CommandResult ExecuteUpgradeFacility(UpgradeFacilityCommand command)
    {
        if (State.PlayerTeam is null)
        {
            return new CommandResult(false, "Create a team before upgrading a facility.", Array.Empty<GameEvent>());
        }

        if (State.Phase == GamePhase.TeamCreation)
        {
            return new CommandResult(false, SetUpFirst("Facilities are upgraded"), Array.Empty<GameEvent>());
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

        if (facility.Level >= FacilityRules.TopLevel)
        {
            return new CommandResult(false, "Facility is already at the maximum level.", Array.Empty<GameEvent>());
        }

        int cost = FacilityRules.UpgradeCost(facility.Level);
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
        AddNews(NewsKind.Facility, $"{facility.Name} upgraded to level {facility.Level + 1}");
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

        if (State.Phase == GamePhase.TeamCreation)
        {
            return new CommandResult(false, SetUpFirst("Parts are developed"), Array.Empty<GameEvent>());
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

        if (State.Phase == GamePhase.TeamCreation)
        {
            return new CommandResult(false, SetUpFirst("Development moves on"), Array.Empty<GameEvent>());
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

    private CommandResult ExecuteStartPartProject(StartPartProjectCommand command)
    {
        if (State.PlayerTeam is null || State.Phase == GamePhase.TeamCreation)
        {
            return new CommandResult(false, "Create a team before developing parts.", Array.Empty<GameEvent>());
        }

        Team team = State.PlayerTeam;
        PartSpec? spec = CarDevelopment.SpecsFor(command.Part)
            .FirstOrDefault(item => item.Id == command.Spec && item.Parent is not null);
        if (spec is null)
        {
            return new CommandResult(false, $"Unknown spec {command.Spec} for the {command.Part}.", Array.Empty<GameEvent>());
        }

        string? blocked = CarDevelopment.BlockReason(team, spec);
        if (blocked is not null)
        {
            return new CommandResult(false, blocked, Array.Empty<GameEvent>());
        }

        FinancialState finances = team.Finances ??
            new FinancialState(team.Budget, Array.Empty<FinancialTransaction>());
        if (finances.Balance < spec.Cost)
        {
            return new CommandResult(false, "The team cannot afford this project.", Array.Empty<GameEvent>());
        }

        string description = $"{CarDevelopment.PartName(spec.Part)} {spec.Label} development";
        Guid transactionId = _random.NextGuid();
        finances = FinanceRules.ApplyTransaction(
            finances, TransactionKind.Expense, spec.Cost, "R&D", description, transactionId);
        int races = CarDevelopment.BuildRaces(team, spec);
        var project = new PartProject(
            spec.Part, spec.Id, races, races, spec.Cost, CarDevelopment.SuccessChance(team, spec));
        Team updated = team with
        {
            Budget = finances.Balance,
            Finances = finances,
            PartProjects = CarDevelopment.ProjectsOf(team).Append(project).ToArray()
        };
        State = State with { PlayerTeam = updated };

        AddNews(NewsKind.Upgrade, $"{CarDevelopment.PartName(spec.Part)} {spec.Label} in development, ready in {races} races");
        GameEvent[] events =
        {
            new FinancialTransactionEvent(
                DateTimeOffset.UtcNow, updated.Id, transactionId, TransactionKind.Expense, spec.Cost, "R&D", description),
            new PartProjectStartedEvent(DateTimeOffset.UtcNow, updated.Id, spec.Part, spec.Id, spec.Cost, races)
        };
        _events.AddRange(events);
        return new CommandResult(true, null, events);
    }

    private CommandResult ExecuteReplacePart(ReplacePartCommand command)
    {
        if (State.PlayerTeam is null || State.Phase == GamePhase.TeamCreation)
        {
            return new CommandResult(false, "Create a team before replacing parts.", Array.Empty<GameEvent>());
        }

        Team team = State.PlayerTeam;
        IReadOnlyList<FittedPart> parts = CarDevelopment.PartsOf(team);
        FittedPart part = parts.First(item => item.Part == command.Part);
        if (part.Condition >= 100)
        {
            return new CommandResult(false, "That part is already new.", Array.Empty<GameEvent>());
        }

        int cost = CarDevelopment.ReplaceCost(command.Part);
        FinancialState finances = team.Finances ??
            new FinancialState(team.Budget, Array.Empty<FinancialTransaction>());
        if (finances.Balance < cost)
        {
            return new CommandResult(false, "The team cannot afford a new part.", Array.Empty<GameEvent>());
        }

        string description = $"New {CarDevelopment.PartName(command.Part).ToLowerInvariant()} ({part.Spec})";
        Guid transactionId = _random.NextGuid();
        finances = FinanceRules.ApplyTransaction(
            finances, TransactionKind.Expense, cost, "Parts", description, transactionId);
        Team updated = team with
        {
            Budget = finances.Balance,
            Finances = finances,
            Parts = parts.Select(item => item.Part == command.Part ? item with { Condition = 100 } : item).ToArray()
        };
        State = State with { PlayerTeam = updated };

        AddNews(NewsKind.Parts, $"New {CarDevelopment.PartName(command.Part).ToLowerInvariant()} fitted ({part.Spec})");
        GameEvent[] events =
        {
            new FinancialTransactionEvent(
                DateTimeOffset.UtcNow, updated.Id, transactionId, TransactionKind.Expense, cost, "Parts", description),
            new PartReplacedEvent(DateTimeOffset.UtcNow, updated.Id, command.Part, cost)
        };
        _events.AddRange(events);
        return new CommandResult(true, null, events);
    }

    /// <summary>Wears a team's parts and moves its projects on after a race.</summary>
    private (Team Team, IReadOnlyList<GameEvent> Events) ApplyPartRace(Team team, CircuitProfile circuit)
    {
        PartRaceReport report = CarDevelopment.AfterRace(team, circuit, _random);
        FinancialState finances = team.Finances ??
            new FinancialState(team.Budget, Array.Empty<FinancialTransaction>());
        var events = new List<GameEvent>();
        foreach ((PartProject project, bool succeeded, int refund) in report.Finished)
        {
            if (refund > 0)
            {
                string description = $"Refund: failed {CarDevelopment.PartName(project.Part).ToLowerInvariant()} {project.Spec}";
                Guid transactionId = _random.NextGuid();
                finances = FinanceRules.ApplyTransaction(
                    finances, TransactionKind.Income, refund, "R&D", description, transactionId);
                events.Add(new FinancialTransactionEvent(
                    DateTimeOffset.UtcNow, team.Id, transactionId, TransactionKind.Income, refund, "R&D", description));
            }

            events.Add(new PartProjectFinishedEvent(
                DateTimeOffset.UtcNow, team.Id, project.Part, project.Spec, succeeded, refund));
        }

        Team updated = team with
        {
            Parts = report.Parts,
            PartProjects = report.Projects,
            Finances = team.Finances is null && report.Finished.All(item => item.Refund == 0) ? null : finances,
            Budget = team.Finances is null && report.Finished.All(item => item.Refund == 0) ? team.Budget : finances.Balance
        };
        _events.AddRange(events);
        return (updated, events);
    }

    private static IReadOnlyList<DriverContract> GetDriverContracts(Team team)
    {
        return DriverContractRules.GetContracts(team);
    }

    /// <summary>
    /// The refusal for team work before the team is set up. From then on it
    /// is open all year, race weekends included.
    /// </summary>
    private static string SetUpFirst(string what) =>
        $"{what} once the team is set up: choose Set up your team first.";

    private static bool HasValidDriverLineup(Team? team)
    {
        return DriverContractRules.HasValidLineup(team);
    }

    /// <summary>
    /// Puts a newly signed driver in the drivers' table under their new team.
    /// A driver who already scored this season keeps those points and moves
    /// with them; the constructors' points stay with the team that earned them.
    /// </summary>
    private static Season? AddDriverToSeasonStandings(
        Season? season,
        Driver driver,
        string teamName)
    {
        if (season is null)
        {
            return season;
        }

        ChampionshipStanding? existing = season.DriverStandings
            .FirstOrDefault(standing => standing.Name == driver.Name);
        IEnumerable<ChampionshipStanding> standings = existing is null
            ? season.DriverStandings.Append(new ChampionshipStanding(driver.Name, teamName, 0, 0))
            : season.DriverStandings.Select(standing => standing.Name == driver.Name
                ? standing with { TeamName = teamName }
                : standing);
        return season with { DriverStandings = OrderDriverStandings(standings) };
    }

    /// <summary>
    /// Takes a released driver out of their old team's lines in the drivers'
    /// table: a driver with no points or wins leaves the table, and one who
    /// scored keeps the points as a free agent.
    /// </summary>
    private static Season? RemoveDriverFromSeasonStandings(
        Season? season,
        Driver driver,
        string teamName)
    {
        if (season is null)
        {
            return season;
        }

        IEnumerable<ChampionshipStanding> standings = season.DriverStandings
            .Where(standing => standing.Name != driver.Name ||
                standing.TeamName != teamName ||
                standing.Points > 0 ||
                standing.Wins > 0)
            .Select(standing => standing.Name == driver.Name && standing.TeamName == teamName
                ? standing with { TeamName = ChampionshipStanding.FreeAgent }
                : standing);
        return season with { DriverStandings = OrderDriverStandings(standings) };
    }

    private static ChampionshipStanding[] OrderDriverStandings(
        IEnumerable<ChampionshipStanding> standings)
    {
        return standings
            .OrderByDescending(standing => standing.Points)
            .ThenByDescending(standing => standing.Wins)
            .ThenBy(standing => standing.TeamName, StringComparer.Ordinal)
            .ThenBy(standing => standing.Name, StringComparer.Ordinal)
            .ToArray();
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
            return new CommandResult(false, SetUpFirst("A season starts"), Array.Empty<GameEvent>());
        }

        if (!HasValidDriverLineup(State.PlayerTeam))
        {
            return new CommandResult(
                false,
                "A season requires two drivers with active contracts.",
                Array.Empty<GameEvent>());
        }

        if (State.League is null)
        {
            return new CommandResult(false, "A league is required before starting a season.", Array.Empty<GameEvent>());
        }

        int constructorsTarget = command.ConstructorsTargetPosition ?? BoardTarget();
        int driverTarget = command.MaximumFinalDriverPosition ??
            CareerRules.DriverObjective(constructorsTarget);
        if (constructorsTarget < 1 || driverTarget < 1)
        {
            return new CommandResult(false, "Season targets must be positive positions.", Array.Empty<GameEvent>());
        }

        Season season = SeasonEngine.Create(
            State.League,
            CareerRules.SeasonSeed(State.Seed, State.SeasonNumber),
            $"{State.PlayerTeam.Name} driver objective",
            driverTarget,
            constructorsTarget,
            State.PlayerTeam.Name,
            State.PlayerTeam,
            State.AiTeams,
            State.RaceLength) with { Number = State.SeasonNumber };
        State = State with
        {
            Season = season,
            Phase = GamePhase.RaceWeekend
        };
        foreach (Driver driver in State.PlayerTeam.Drivers)
        {
            LogPace(driver, 0);
        }

        var startedEvent = new SeasonStartedEvent(
            DateTimeOffset.UtcNow,
            season.Id,
            season.Calendar.Count);
        _events.Add(startedEvent);
        IReadOnlyList<GameEvent> aiEvents = RunAiManagementTurn();
        return new CommandResult(
            true,
            null,
            new[] { startedEvent }.Concat(aiEvents).ToArray());
    }

    private CommandResult ExecuteRunPractice(RunPracticeCommand command)
    {
        if (State.Season is null)
        {
            return new CommandResult(
                false,
                "Start a season before running practice.",
                Array.Empty<GameEvent>());
        }

        if (State.PlayerTeam is null)
        {
            return new CommandResult(
                false,
                "Create a team before running practice.",
                Array.Empty<GameEvent>());
        }

        if (State.Phase != GamePhase.RaceWeekend)
        {
            return new CommandResult(
                false,
                "Practice can only be run during RaceWeekend.",
                Array.Empty<GameEvent>());
        }

        if (!Enum.IsDefined(command.Focus))
        {
            return new CommandResult(
                false,
                "Choose a valid practice focus.",
                Array.Empty<GameEvent>());
        }

        Season season = State.Season;
        if (season.CurrentEventIndex >= season.Calendar.Count)
        {
            return new CommandResult(
                false,
                "There are no remaining season events.",
                Array.Empty<GameEvent>());
        }

        SeasonEvent seasonEvent = season.Calendar[season.CurrentEventIndex];
        if (seasonEvent.RaceCompleted)
        {
            return new CommandResult(
                false,
                "Practice cannot be run after the race is completed.",
                Array.Empty<GameEvent>());
        }

        if (seasonEvent.Practice is not null)
        {
            return new CommandResult(
                false,
                "Practice has already been completed for this event.",
                Array.Empty<GameEvent>());
        }

        PracticeResult practice = PracticeEngine.Run(State.PlayerTeam, command.Focus);
        SeasonEvent updatedEvent = seasonEvent with { Practice = practice };
        SeasonEvent[] calendar = season.Calendar.ToArray();
        calendar[season.CurrentEventIndex] = updatedEvent;
        State = State with
        {
            Season = season with { Calendar = calendar }
        };

        var completedEvent = new PracticeCompletedEvent(
            DateTimeOffset.UtcNow,
            season.Id,
            seasonEvent.Id,
            practice.Focus,
            practice.RatingBonus);
        _events.Add(completedEvent);
        return new CommandResult(true, null, new[] { completedEvent });
    }

    private string? GetCurrentSeasonRaceValidationError()
    {
        if (State.Season is null)
        {
            return "Start a season before completing a race.";
        }

        if (State.PlayerTeam is null || State.League is null)
        {
            return "The team and league are required.";
        }

        Season season = State.Season;
        if (season.Outcome != SeasonOutcome.InProgress)
        {
            return "The season is already complete.";
        }

        if (season.CurrentEventIndex >= season.Calendar.Count)
        {
            return "There are no remaining season events.";
        }

        if (season.Calendar[season.CurrentEventIndex].RaceCompleted)
        {
            return "This race has already contributed to the championship.";
        }

        if (State.Phase != GamePhase.RaceWeekend)
        {
            return "A season race can only be completed during RaceWeekend.";
        }

        return HasValidDriverLineup(State.PlayerTeam)
            ? null
            : "A race requires two drivers with active contracts.";
    }

    /// <param name="withPlan">Queue the race plans; the start tyre always comes from them.</param>
    /// <param name="rivalPlans">Let the rivals pick theirs; off only where the race is never run.</param>
    private RaceSimulation CreateCurrentSeasonRaceSimulationUnchecked(bool withPlan, bool rivalPlans = true)
    {
        Season season = State.Season!;
        SeasonEvent seasonEvent = season.Calendar[season.CurrentEventIndex];
        IReadOnlyList<RaceEntry> grid = SeasonEngine.BuildGrid(
            State.PlayerTeam!,
            State.League!,
            new SeededRandom(seasonEvent.Seed),
            seasonEvent.Practice,
            State.AiTeams,
            season.CurrentEventIndex,
            RaceWeekendState(seasonEvent),
            SeasonCalendar.Find(seasonEvent.Name).Character,
            LooksWet(seasonEvent));
        string team = State.PlayerTeam!.Name;
        var race = new RaceSimulation(
            grid.Select(entry => entry.TeamName == team && StrategyOf(seasonEvent, entry.DriverName) is CarStrategy plan
                ? entry with { StartingTyre = plan.StartTyre }
                : entry).ToArray(),
            seasonEvent.LapCount,
            seasonEvent.Seed,
            SeasonCalendar.Find(seasonEvent.Name).Character,
            RaceSettings.Full(team).At(seasonEvent.Length, seasonEvent.LapCount) with { RivalPlans = rivalPlans });
        if (seasonEvent.Weekend?.Grid is { Count: > 0 } qualified)
        {
            race.SetGrid(qualified);
        }
        else
        {
            race.RunQualifying();
        }

        race.Start();
        foreach (CarWeekend car in withPlan ? seasonEvent.Weekend?.Cars ?? Array.Empty<CarWeekend>() : Array.Empty<CarWeekend>())
        {
            if (car.Strategy is CarStrategy plan)
            {
                race.QueueStrategy(team, car.DriverName, plan);
            }
        }

        return race;
    }

    private CommandResult ExecuteCompleteCurrentRace(
        CompleteCurrentSeasonRaceCommand command)
    {
        string? validationError = GetCurrentSeasonRaceValidationError();
        if (validationError is not null)
        {
            return new CommandResult(false, validationError, Array.Empty<GameEvent>());
        }

        Season season = State.Season!;
        SeasonEvent seasonEvent = season.Calendar[season.CurrentEventIndex];
        // A race played on the pit wall sends every order it ran, the plan's
        // included and any the player called off; otherwise the plan is run.
        bool planned = command.ScheduledCommands is null &&
            seasonEvent.Weekend?.Cars.Any(car => car.Strategy is not null) == true;
        RaceSimulation race = CreateCurrentSeasonRaceSimulationUnchecked(planned);

        IReadOnlyList<RaceCommand> commands = command.Commands ?? Array.Empty<RaceCommand>();
        IReadOnlyList<ScheduledRaceCommand> scheduledCommands =
            command.ScheduledCommands ?? Array.Empty<ScheduledRaceCommand>();
        IReadOnlyList<RaceResult> results = scheduledCommands.Count > 0
            ? race.ReplayScheduled(scheduledCommands)
            : race.Replay(commands);
        var payrollEvents = new List<GameEvent>();
        CommandResult playerPayroll = Execute(new ApplyDriverPayrollCommand(
            seasonEvent.Id,
            seasonEvent.Name));
        if (!playerPayroll.Succeeded)
        {
            return playerPayroll;
        }
        payrollEvents.AddRange(playerPayroll.Events);

        foreach (Team aiTeam in (State.AiTeams ?? Array.Empty<Team>()).ToArray())
        {
            CommandResult aiPayroll = ExecuteAiTeamCommand(
                aiTeam.Id,
                new ApplyDriverPayrollCommand(seasonEvent.Id, seasonEvent.Name),
                season.CurrentEventIndex);
            payrollEvents.AddRange(aiPayroll.Events);
        }

        (IReadOnlyList<ChampionshipStanding> drivers,
            IReadOnlyList<ChampionshipStanding> constructors) =
            SeasonEngine.ApplyRace(
                season.DriverStandings,
                season.ConstructorStandings,
                results);

        foreach (Team aiTeam in (State.AiTeams ?? Array.Empty<Team>()).ToArray())
        {
            CommandResult aiSponsorResult = ExecuteAiTeamCommand(
                aiTeam.Id,
                new EvaluateAiSponsorObjectivesCommand(constructors),
                season.CurrentEventIndex);
            payrollEvents.AddRange(aiSponsorResult.Events);
        }

        int constructorPosition = 1 +
            constructors.TakeWhile(standing =>
                standing.TeamName != State.PlayerTeam!.Name).Count();
        bool finalEvent =
            season.CurrentEventIndex == season.Calendar.Count - 1;

        var objectives = State.PlayerTeam!.Objectives?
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

        // Every team is paid prize money for where its cars finished.
        (Team prizeTeam, GameEvent? prizeEvent) = PayPrizeMoney(State.PlayerTeam!, results, seasonEvent.Name);
        if (prizeEvent is not null)
        {
            _events.Add(prizeEvent);
            payrollEvents.Add(prizeEvent);
        }

        State = State with
        {
            PlayerTeam = prizeTeam,
            AiTeams = State.AiTeams?
                .Select(aiTeam => PayPrizeMoney(aiTeam, results, seasonEvent.Name).Team)
                .ToArray()
        };

        // Every car on the grid wore its parts; projects move on a race.
        CircuitProfile circuit = SeasonCalendar.Find(seasonEvent.Name).Character;
        AddNews(NewsKind.Result, NewsLog.RaceSummary(seasonEvent.Name, results, State.PlayerTeam.Name));
        SendRaceMail(
            SeasonCalendar.Find(seasonEvent.Name).Name,
            results,
            constructorPosition,
            constructors.FirstOrDefault(standing => standing.TeamName == State.PlayerTeam.Name)?.Points ?? 0,
            (prizeEvent as FinancialTransactionEvent)?.Amount ?? 0);
        foreach (SponsorPaidEvent paid in sponsorResult.Events.OfType<SponsorPaidEvent>())
        {
            SendSponsorPaidMail(State.PlayerTeam.Sponsors!.First(sponsor => sponsor.Id == paid.SponsorId));
        }

        IReadOnlyList<FittedPart> partsBefore = CarDevelopment.PartsOf(State.PlayerTeam);
        (Team partsTeam, IReadOnlyList<GameEvent> partEvents) = ApplyPartRace(State.PlayerTeam, circuit);
        payrollEvents.AddRange(partEvents);
        foreach (PartProjectFinishedEvent finished in partEvents.OfType<PartProjectFinishedEvent>())
        {
            PartSpec spec = CarDevelopment.Spec(finished.Part, finished.Spec);
            PartSpec old = CarDevelopment.Spec(
                finished.Part,
                partsBefore.First(part => part.Part == finished.Part).Spec);
            AddNews(NewsKind.Upgrade, finished.Succeeded
                ? $"New {CarDevelopment.PartName(finished.Part).ToLowerInvariant()} {spec.Label} fitted: {CarDevelopmentView.Changes(old, spec)}"
                : $"{CarDevelopment.PartName(finished.Part)} {spec.Label} failed testing; half the cost refunded");
            SendUpgradeMail(finished, old, spec);
        }

        FittedPart[] newlyWorn = CarDevelopment.PartsOf(partsTeam)
            .Where(part => part.Condition < CarDevelopment.WornThreshold &&
                partsBefore.First(before => before.Part == part.Part).Condition >= CarDevelopment.WornThreshold)
            .ToArray();
        foreach (FittedPart worn in newlyWorn)
        {
            AddNews(NewsKind.Parts, $"{CarDevelopment.PartName(worn.Part)} down to {worn.Condition}%: replace it before it breaks");
        }

        // After the last race there is nothing to fix: the winter brings new parts.
        if (newlyWorn.Length > 0 && !finalEvent)
        {
            SendWornPartsMail(newlyWorn);
        }

        var partsAiTeams = new List<Team>();
        foreach (Team aiTeam in State.AiTeams ?? Array.Empty<Team>())
        {
            (Team updatedAi, IReadOnlyList<GameEvent> aiEvents) = ApplyPartRace(aiTeam, circuit);
            partsAiTeams.Add(updatedAi);
            foreach (PartProjectFinishedEvent finished in aiEvents.OfType<PartProjectFinishedEvent>().Where(item => item.Succeeded))
            {
                AddNews(NewsKind.Rival, $"{aiTeam.Name} bring a new {CarDevelopment.PartName(finished.Part).ToLowerInvariant()} ({CarDevelopment.Spec(finished.Part, finished.Spec).Name})");
            }
        }

        State = State with
        {
            PlayerTeam = partsTeam,
            AiTeams = State.AiTeams is null ? null : partsAiTeams
        };
        // Counted before the staff's race, which can lose someone to a rival:
        // their ban then starts with all of its races still to run.
        TickTalks();
        payrollEvents.AddRange(ApplyPeopleRace());
        payrollEvents.AddRange(ApplyStaffRace());
        SendDriverContractMails(season.Calendar.Count - season.CurrentEventIndex - 1);
        payrollEvents.AddRange(RivalsSignForNextSeason(constructors, finalEvent));

        var updatedEvent = seasonEvent with
        {
            RaceCompleted = true,
            Results = results,
            Report = race.GetReport(seasonEvent.Weekend),
            CommandHistory = scheduledCommands.Count > 0 || planned
                ? SeasonEngine.ToRecords(race.CommandHistory)
                : SeasonEngine.ToRecords(commands)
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
            if (ReviewFinishedSeason() is { } reviewed)
            {
                payrollEvents.AddRange(reviewed);
            }
        }

        return new CommandResult(
            true,
            null,
            outcome == SeasonOutcome.InProgress
                ? payrollEvents.Append(raceCompletedEvent).ToArray()
                : payrollEvents
                    .Append(raceCompletedEvent)
                    .Append(new SeasonEvaluatedEvent(
                        DateTimeOffset.UtcNow,
                        updatedSeason.Id,
                        outcome,
                        explanation ?? "Season complete"))
                    .ToArray());
    }

    private CommandResult ExecuteApplyDriverPayroll(ApplyDriverPayrollCommand command)
    {
        if (State.PlayerTeam is null || State.Season is null)
        {
            return new CommandResult(
                false,
                "A team and active season are required to process driver payroll.",
                Array.Empty<GameEvent>());
        }

        if (State.Season.CurrentEventIndex >= State.Season.Calendar.Count)
        {
            return new CommandResult(
                false,
                "There is no active season event for driver payroll.",
                Array.Empty<GameEvent>());
        }

        SeasonEvent seasonEvent = State.Season.Calendar[State.Season.CurrentEventIndex];
        if (seasonEvent.Id != command.EventId ||
            seasonEvent.Name != command.EventName ||
            seasonEvent.RaceCompleted)
        {
            return new CommandResult(
                false,
                "Driver payroll must match the active, uncompleted season event.",
                Array.Empty<GameEvent>());
        }

        return ApplyDriverPayroll(seasonEvent);
    }

    private CommandResult ApplyDriverPayroll(SeasonEvent seasonEvent)
    {
        Team team = State.PlayerTeam!;
        IReadOnlyList<DriverContract> contracts = GetDriverContracts(team);
        FinancialState finances = team.Finances ??
            new FinancialState(team.Budget, Array.Empty<FinancialTransaction>());
        var drivers = team.Drivers.ToList();
        var remainingContracts = new List<DriverContract>();
        var market = (State.AvailableDrivers ?? Array.Empty<Driver>()).ToList();
        var payrollEvents = new List<GameEvent>();

        foreach (DriverContract contract in contracts)
        {
            Driver driver = drivers.Single(item => item.Id == contract.DriverId);
            Guid transactionId = _random.NextGuid();
            string description =
                $"{driver.Name} salary - {seasonEvent.Name} ({seasonEvent.Id})";
            finances = FinanceRules.ApplyTransaction(
                finances,
                TransactionKind.Expense,
                contract.SalaryPerRace,
                "Driver salary",
                description,
                transactionId);
            payrollEvents.Add(new FinancialTransactionEvent(
                DateTimeOffset.UtcNow,
                team.Id,
                transactionId,
                TransactionKind.Expense,
                contract.SalaryPerRace,
                "Driver salary",
                description));

            remainingContracts.Add(contract);
        }

        var updatedTeam = team with
        {
            Drivers = drivers,
            DriverContracts = remainingContracts,
            Budget = finances.Balance,
            Finances = finances
        };
        State = State with
        {
            RandomState = _random.State,
            PlayerTeam = updatedTeam,
            AvailableDrivers = market
                .OrderBy(driver => driver.Name, StringComparer.Ordinal)
                .ToArray()
        };

        foreach (GameEvent gameEvent in payrollEvents)
        {
            _events.Add(gameEvent);
        }

        return new CommandResult(true, null, payrollEvents);
    }

    private IReadOnlyList<GameEvent> RunAiManagementTurn()
    {
        if (State.Season is null || State.AiTeams is null)
        {
            return Array.Empty<GameEvent>();
        }

        var events = new List<GameEvent>();
        int eventIndex = State.Season.CurrentEventIndex;
        int maximumContractSeasons = GetMaximumContractSeasons();
        int racesLeft = RacesLeftThisSeason();
        foreach (Team team in State.AiTeams.ToArray())
        {
            IReadOnlyList<GameCommand> commands = AiDecisionEngine.Decide(
                team,
                // Someone who has signed for next season waits for it.
                (State.AvailableDrivers ?? Array.Empty<Driver>()).Where(driver => DealFor(driver.Id) is null).ToArray(),
                // A seat promised to next season's driver is only lent until then.
                State.NextSeasonDeals?.Any(deal => deal.TeamId == team.Id) == true
                    ? Math.Min(1, maximumContractSeasons)
                    : maximumContractSeasons,
                racesLeft);
            foreach (GameCommand command in commands)
            {
                CommandResult result = ExecuteAiTeamCommand(
                    team.Id,
                    command,
                    eventIndex);
                events.AddRange(result.Events);
            }
        }

        return events;
    }

    private CommandResult ExecuteAiTeamCommand(
        Guid teamId,
        GameCommand command,
        int eventIndex)
    {
        Team? aiTeam = State.AiTeams?.FirstOrDefault(team => team.Id == teamId);
        if (aiTeam is null)
        {
            return new CommandResult(
                false,
                $"AI team {teamId} does not exist.",
                Array.Empty<GameEvent>());
        }

        // The player's talks are the player's: a rival may sign anyone the
        // player let go, and its own dealings are not kept.
        GameState scopedState = State with
        {
            PlayerTeam = aiTeam,
            Phase = GamePhase.Management,
            ContractTalks = null
        };
        var scopedSession = new GameSession(
            scopedState,
            _namePools,
            new SeededRandom(State.RandomState));
        CommandResult commandResult = scopedSession.Execute(command);

        Team updatedTeam = scopedSession.State.PlayerTeam ?? aiTeam;
        Team[] updatedAiTeams = State.AiTeams!
            .Select(team => team.Id == teamId ? updatedTeam : team)
            .ToArray();
        string arguments = System.Text.Json.JsonSerializer.Serialize(
            command,
            command.GetType());
        var record = new AiCommandRecord(
            eventIndex,
            teamId,
            aiTeam.Name,
            command.GetType().Name,
            arguments,
            commandResult.Succeeded,
            commandResult.Error);
        var recordedEvent = new AiCommandExecutedEvent(
            DateTimeOffset.UtcNow,
            teamId,
            aiTeam.Name,
            command.GetType().Name,
            arguments,
            commandResult.Succeeded,
            commandResult.Error);

        _random.AdvanceState(scopedSession.State.RandomState);
        State = State with
        {
            RandomState = scopedSession.State.RandomState,
            AiTeams = updatedAiTeams,
            AiCommandHistory = (State.AiCommandHistory ??
                    Array.Empty<AiCommandRecord>())
                .Append(record)
                .ToArray(),
            AvailableDrivers = scopedSession.State.AvailableDrivers,
            Season = scopedSession.State.Season
        };

        _events.AddRange(commandResult.Events);
        _events.Add(recordedEvent);
        return new CommandResult(
            commandResult.Succeeded,
            commandResult.Error,
            commandResult.Events.Append<GameEvent>(recordedEvent).ToArray());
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

        if (!HasValidDriverLineup(State.PlayerTeam))
        {
            return new CommandResult(
                false,
                "Sign a replacement driver before advancing to the next race event.",
                Array.Empty<GameEvent>());
        }

        int previousIndex = season.CurrentEventIndex;
        int newIndex = previousIndex + 1;
        // Costs are booked once per weekend; later seasons name the season so
        // their weekends do not clash with the first season's.
        string raceKey = season.Number > 1
            ? $"Season {season.Number} race weekend {previousIndex + 1}"
            : $"Race weekend {previousIndex + 1}";
        CommandResult recurring = ExecuteRecurringCosts(
            new ApplyRecurringCostsCommand(raceKey));
        if (!recurring.Succeeded)
        {
            return recurring;
        }

        var transitionEvents = new List<GameEvent>(recurring.Events);
        foreach (Team aiTeam in (State.AiTeams ?? Array.Empty<Team>()).ToArray())
        {
            CommandResult aiRecurring = ExecuteAiTeamCommand(
                aiTeam.Id,
                new ApplyRecurringCostsCommand(raceKey),
                previousIndex);
            transitionEvents.AddRange(aiRecurring.Events);
            if (!aiRecurring.Succeeded)
            {
                return new CommandResult(
                    false,
                    $"Recurring costs could not be applied for AI team {aiTeam.Name}: {aiRecurring.Error}",
                    transitionEvents);
            }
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
        transitionEvents.Add(advancedEvent);
        transitionEvents.AddRange(RunAiManagementTurn());
        SendWeekendMail();
        return new CommandResult(true, null, transitionEvents);
    }
}
