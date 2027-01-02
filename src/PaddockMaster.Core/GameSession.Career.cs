namespace PaddockMaster.Core;

/// <summary>
/// The career across seasons: the board's review after a season's last race,
/// and the winter that turns one season into the next.
/// </summary>
public sealed partial class GameSession
{
    /// <summary>Races of the current season still to run (and pay for); a full season before it starts.</summary>
    private int RacesLeftThisSeason() =>
        State.Season is null
            ? SeasonEngine.EventCount
            : State.Season.Calendar.Count(seasonEvent => !seasonEvent.RaceCompleted);

    /// <summary>The longest deal a driver signs now: none between the last race and the next season's set-up.</summary>
    private int GetMaximumContractSeasons() =>
        State.Season is { Outcome: not SeasonOutcome.InProgress } ? 0 : CareerRules.MaxContractSeasons;

    /// <summary>The constructors place the board asks for: P6 in a first season, then what the last review set.</summary>
    private int BoardTarget() => LastReview()?.NextConstructorsTarget ?? CareerRules.FirstSeasonTarget;

    private SeasonReview? LastReview() => State.CareerHistory?.LastOrDefault()?.Review;

    private bool CareerOver() => State.Season?.Review?.CareerOver == true;

    /// <summary>What a driver asks per race to extend: at least the market rate for their pace. 0 when the deal is as long as it can be.</summary>
    private int ExtensionSalary(DriverContract contract, Driver? driver) =>
        contract.SeasonsRemaining >= CareerRules.MaxContractSeasons
            ? 0
            : Discounted(Math.Max(
                contract.SalaryPerRace,
                driver is null ? 0 : DriverContractRules.SuggestedSalaryPerRace(driver.Pace)));

    private IReadOnlyList<PastSeasonSnapshot>? CareerHistorySnapshot() =>
        State.CareerHistory is { Count: > 0 } history
            ? history
                .Select(season => new PastSeasonSnapshot(
                    season.Number,
                    season.Review,
                    SeasonCalendar.Build(season, State.PlayerTeam?.Name)))
                .ToArray()
            : null;

    /// <summary>
    /// The board's review of a season whose last race has been run: pays the
    /// sponsors' bonus and records the verdict. Does nothing when there is no
    /// finished season still to review, so loading an older save that
    /// stopped after the last race reviews it once.
    /// </summary>
    private IReadOnlyList<GameEvent>? ReviewFinishedSeason()
    {
        if (State.PlayerTeam is null ||
            State.Season is not { Outcome: not SeasonOutcome.InProgress, Review: null } season)
        {
            return null;
        }

        Team team = State.PlayerTeam;
        ChampionshipStanding[] constructors = OrderConstructors(season.ConstructorStandings);
        ChampionshipStanding[] drivers = OrderDrivers(season.DriverStandings);
        int index = Array.FindIndex(constructors, standing => standing.TeamName == team.Name);
        int position = index < 0 ? Math.Max(1, constructors.Length) : index + 1;
        int driverIndex = Array.FindIndex(drivers, standing => standing.TeamName == team.Name);
        int target = season.ConstructorsTargetPosition;
        int bonus = CareerRules.SponsorBonus(position, target);

        var events = new List<GameEvent>();
        if (bonus > 0)
        {
            FinancialState finances = team.Finances ??
                new FinancialState(team.Budget, Array.Empty<FinancialTransaction>());
            Guid transactionId = _random.NextGuid();
            string description = $"Season bonus: P{position} against a target of P{target}";
            finances = FinanceRules.ApplyTransaction(
                finances, TransactionKind.Income, bonus, "Sponsor", description, transactionId);
            team = team with { Budget = finances.Balance, Finances = finances };
            events.Add(new FinancialTransactionEvent(
                DateTimeOffset.UtcNow, team.Id, transactionId, TransactionKind.Income, bonus, "Sponsor", description));
        }

        int balance = team.Finances?.Balance ?? team.Budget;
        bool targetMet = position <= target;
        var review = new SeasonReview(
            season.Number,
            position,
            target,
            index < 0 ? 0 : constructors[index].Points,
            index < 0 ? 0 : constructors[index].Wins,
            driverIndex < 0 ? 0 : driverIndex + 1,
            driverIndex < 0 ? null : drivers[driverIndex].Name,
            season.Objective.MaximumFinalPosition,
            constructors.FirstOrDefault()?.Name ?? string.Empty,
            drivers.FirstOrDefault()?.Name ?? string.Empty,
            drivers.FirstOrDefault()?.TeamName ?? string.Empty,
            bonus,
            balance,
            CareerRules.Verdict(targetMet, LastReview() is { TargetMet: false }, balance <= 0),
            CareerRules.NextTarget(position, constructors.Length),
            CareerRules.SeasonFunding(position));

        State = State with { PlayerTeam = team, Season = season with { Review = review } };
        AddNews(NewsKind.Team, ReviewHeadline(review));
        SendReviewMail(review);
        events.Add(new SeasonReviewedEvent(DateTimeOffset.UtcNow, season.Id, review));
        _events.AddRange(events);
        return events;
    }

    private static string ReviewHeadline(SeasonReview review) => review.Verdict switch
    {
        BoardVerdict.Pleased =>
            $"Season {review.Season} review: P{review.ConstructorsPosition} meets the P{review.ConstructorsTarget} target; sponsors pay a {StaffRules.Short(review.SponsorBonus)} bonus",
        BoardVerdict.Warning =>
            $"Season {review.Season} review: P{review.ConstructorsPosition} misses the P{review.ConstructorsTarget} target. Miss again and you are out",
        BoardVerdict.Sacked =>
            $"Season {review.Season} review: P{review.ConstructorsPosition} misses the target again. The board lets you go",
        _ => $"Season {review.Season} review: the money has run out and the team closes its doors"
    };

    private CommandResult ExecuteStartNextSeason()
    {
        if (State.PlayerTeam is null || State.Season is null)
        {
            return Fail("There is no season to follow on from.");
        }

        if (State.Season.Outcome == SeasonOutcome.InProgress)
        {
            return Fail("Finish this season's races first.");
        }

        if (State.Phase is not (GamePhase.BetweenRaces or GamePhase.Management))
        {
            return Fail("The next season is set up after the last race.");
        }

        var events = new List<GameEvent>(ReviewFinishedSeason() ?? Array.Empty<GameEvent>());
        Season finished = State.Season;
        SeasonReview review = finished.Review!;
        if (review.CareerOver)
        {
            return Fail(review.Verdict == BoardVerdict.Bankrupt
                ? "The team has run out of money: the career is over."
                : "The board has let you go: the career is over.");
        }

        ChampionshipStanding[] constructors = OrderConstructors(finished.ConstructorStandings);
        int PositionOf(string teamName)
        {
            int index = Array.FindIndex(constructors, standing => standing.TeamName == teamName);
            return index < 0 ? Math.Max(1, constructors.Length) : index + 1;
        }

        int nextSeason = State.SeasonNumber + 1;
        var market = (State.AvailableDrivers ?? Array.Empty<Driver>()).ToList();
        Team before = State.PlayerTeam;
        Team player = Winter(
            before,
            nextSeason,
            review.NextSeasonFunding,
            review.NextConstructorsTarget,
            market,
            rival: false,
            events);

        var rivals = new List<Team>();
        foreach (Team rival in State.AiTeams ?? Array.Empty<Team>())
        {
            int position = PositionOf(rival.Name);
            rivals.Add(Winter(
                rival,
                nextSeason,
                CareerRules.SeasonFunding(position),
                CareerRules.NextTarget(position, constructors.Length),
                market,
                rival: true,
                events));
        }

        // The league's strengths follow the rivals' new cars.
        League? league = State.League is null
            ? null
            : State.League with
            {
                Teams = State.League.Teams
                    .Select(leagueTeam => rivals.FirstOrDefault(rival => rival.Id == leagueTeam.Id) is { } rival
                        ? leagueTeam with { Strength = CareerRules.Average(rival.Car.Attributes) }
                        : leagueTeam)
                    .ToArray()
            };

        // The archive keeps results, standings and the review; the race
        // replays, race summaries and weekend details are dropped to keep saves small.
        Season archived = finished with
        {
            Calendar = finished.Calendar
                .Select(seasonEvent => seasonEvent with { CommandHistory = null, Weekend = null, Practice = null, Report = null })
                .ToArray()
        };

        State = State with
        {
            SeasonNumber = nextSeason,
            CareerHistory = (State.CareerHistory ?? Array.Empty<Season>()).Append(archived).ToArray(),
            Season = null,
            Phase = GamePhase.Management,
            PlayerTeam = player,
            AiTeams = State.AiTeams is null ? null : rivals,
            League = league,
            AvailableDrivers = market
                .OrderBy(driver => driver.Name, StringComparer.Ordinal)
                .ToArray()
        };
        ResetOpenTalks();
        events.AddRange(SettleWinterDrivers(before));
        player = State.PlayerTeam;

        AddNews(
            NewsKind.Team,
            $"Season {nextSeason}: the board wants P{review.NextConstructorsTarget} or better. {StaffRules.Short(review.NextSeasonFunding)} of season funding is in the bank");
        Driver[] released = before.Drivers.Where(driver => player.Drivers.All(kept => kept.Id != driver.Id)).ToArray();
        foreach (Driver driver in released)
        {
            CloseMail(driver.Id, $"{driver.Name} left at the end of the season.");
        }

        SendNewSeasonMail(review, released);
        var prepared = new NextSeasonPreparedEvent(
            DateTimeOffset.UtcNow,
            nextSeason,
            review.NextConstructorsTarget,
            review.NextSeasonFunding);
        _events.Add(prepared);
        events.Add(prepared);
        return new CommandResult(true, null, events);
    }

    /// <summary>
    /// One team's winter. Deals count down a season and those that end free
    /// their drivers (a rival first keeps a driver who is quick enough for
    /// its car). The car keeps half of what its parts added, starts again on
    /// new v1 parts, and unfinished projects are refunded. Rivals' cars then
    /// drift a little. The season's funding is paid and the sponsors' and
    /// board's targets move to <paramref name="target"/>.
    /// </summary>
    private Team Winter(
        Team team,
        int nextSeason,
        int funding,
        int target,
        List<Driver> market,
        bool rival,
        List<GameEvent> events)
    {
        FinancialState finances = team.Finances ??
            new FinancialState(team.Budget, Array.Empty<FinancialTransaction>());
        void Pay(TransactionKind kind, int amount, string category, string description)
        {
            Guid transactionId = _random.NextGuid();
            finances = FinanceRules.ApplyTransaction(finances, kind, amount, category, description, transactionId);
            var transaction = new FinancialTransactionEvent(
                DateTimeOffset.UtcNow, team.Id, transactionId, kind, amount, category, description);
            _events.Add(transaction);
            events.Add(transaction);
        }

        // Contracts.
        int carLevel = CareerRules.Average(team.Car.Attributes);
        int renewals = NextSeasonRules.OpenSeats(team, State.NextSeasonDeals);
        var drivers = team.Drivers.ToList();
        var contracts = new List<DriverContract>();
        foreach (DriverContract contract in GetDriverContracts(team))
        {
            Driver? driver = drivers.FirstOrDefault(item => item.Id == contract.DriverId);
            if (driver is null)
            {
                continue;
            }

            DriverContract deal = contract;
            if (rival && deal.SeasonsRemaining <= 1 && driver.Pace >= carLevel - 2 &&
                DealFor(driver.Id) is null && renewals-- > 0)
            {
                deal = deal with
                {
                    SalaryPerRace = Math.Max(deal.SalaryPerRace, DriverContractRules.SuggestedSalaryPerRace(driver.Pace)),
                    SeasonsRemaining = 1 + (driver.Pace >= 70 ? 2 : 1)
                };
            }

            deal = deal with { SeasonsRemaining = deal.SeasonsRemaining - 1 };
            bool promiseBroken = !rival && deal.WantsFirstSeat && team.Drivers.ElementAtOrDefault(1)?.Id == driver.Id;
            if (deal.SeasonsRemaining > 0 && !promiseBroken)
            {
                contracts.Add(deal);
                continue;
            }

            drivers.Remove(driver);
            market.Add(driver);
            var expired = new DriverContractExpiredEvent(DateTimeOffset.UtcNow, team.Id, driver.Id, driver.Name);
            _events.Add(expired);
            events.Add(expired);
            if (!rival)
            {
                AddNews(NewsKind.Team, promiseBroken
                    ? $"{driver.Name} wanted to be the number one driver and leaves after a season in car 2"
                    : $"{driver.Name}'s contract has ended");
            }
        }

        // The car.
        foreach (PartProject project in CarDevelopment.ProjectsOf(team))
        {
            Pay(
                TransactionKind.Income,
                project.Cost,
                "R&D",
                $"Refund: {CarDevelopment.PartName(project.Part).ToLowerInvariant()} {project.Spec} unfinished at the season's end");
        }

        CarAttributes car = CareerRules.CarriedOver(team);
        if (rival)
        {
            car = CareerRules.Shift(car, CareerRules.RivalDrift(car, _random));
        }

        // Money and targets.
        Pay(TransactionKind.Income, funding, "Funding", $"Season {nextSeason} funding");
        string objective = target == 1 ? "Win the constructors' championship" : $"Finish in the top {target}";
        return team with
        {
            Drivers = drivers,
            DriverContracts = contracts,
            Car = new Car(car),
            Parts = CarDevelopment.AllParts
                .Select(part => new FittedPart(part, CarDevelopment.BaseSpec, 100))
                .ToArray(),
            PartProjects = Array.Empty<PartProject>(),
            Budget = finances.Balance,
            Finances = finances,
            Sponsors = team.Sponsors?
                .Select(sponsor => sponsor with
                {
                    MinimumPosition = target,
                    ObjectiveDescription = objective,
                    Paid = false,
                    ObjectiveMet = false
                })
                .ToArray(),
            Objectives = team.Objectives?
                .Select(item => item with
                {
                    TargetPosition = item.Type == ObjectiveType.ConstructorsPosition ? target : item.TargetPosition,
                    CurrentPosition = 0,
                    Completed = false,
                    Evaluated = false
                })
                .ToArray()
        };
    }

    private CommandResult ExecuteExtendDriverContract(ExtendDriverContractCommand command)
    {
        if (State.PlayerTeam is null || State.Phase == GamePhase.TeamCreation)
        {
            return Fail("Create a team before extending a contract.");
        }

        if (CareerOver())
        {
            return Fail("The career is over.");
        }

        if (command.Seasons < 1)
        {
            return Fail("Extend a deal by at least one season.");
        }

        Team team = State.PlayerTeam;
        Driver? driver = team.Drivers.FirstOrDefault(item => item.Id == command.DriverId);
        if (driver is null)
        {
            return Fail("That driver is not on the team.");
        }

        IReadOnlyList<DriverContract> contracts = GetDriverContracts(team);
        DriverContract? contract = contracts.FirstOrDefault(item => item.DriverId == driver.Id);
        if (contract is null)
        {
            return Fail("The driver does not have an active contract.");
        }

        int seasons = contract.SeasonsRemaining + command.Seasons;
        if (seasons > CareerRules.MaxContractSeasons)
        {
            return Fail(
                $"A deal runs at most {CareerRules.MaxContractSeasons} seasons, counting this one; " +
                $"{driver.Name} has {CareerRules.Seasons(contract.SeasonsRemaining)} left.");
        }

        if (DealFor(driver.Id) is NextSeasonDeal elsewhere)
        {
            return Fail($"{driver.Name} has signed for {elsewhere.TeamName} for next season.");
        }

        int car = team.Drivers.ToList().FindIndex(item => item.Id == driver.Id) + 1;
        if (contract.SeasonsRemaining <= 1 &&
            (PlayerDeals().FirstOrDefault(deal => deal.Seat == car) ?? PlayerDeals().FirstOrDefault()) is NextSeasonDeal taken &&
            (taken.Seat == car || NextSeasonRules.OpenSeats(team, State.NextSeasonDeals) == 0))
        {
            return Fail($"{taken.DriverName} has signed for that seat next season.");
        }

        int salary = ExtensionSalary(contract, driver);
        MarkContractsWork();
        team = State.PlayerTeam!;
        DriverContract extended = contract with { SalaryPerRace = salary, SeasonsRemaining = seasons };
        Team updated = team with
        {
            DriverContracts = contracts
                .Select(item => item.DriverId == driver.Id ? extended : item)
                .ToArray()
        };
        State = State with { PlayerTeam = updated };
        AddNews(
            NewsKind.Team,
            $"{driver.Name} extends to the end of season {State.SeasonNumber + seasons - 1} at {StaffRules.Short(salary)} a race");
        CloseMail(driver.Id, $"You agreed a deal to the end of season {State.SeasonNumber + seasons - 1}.");
        var extendedEvent = new DriverContractExtendedEvent(
            DateTimeOffset.UtcNow, team.Id, driver.Id, driver.Name, salary, seasons);
        _events.Add(extendedEvent);
        return new CommandResult(true, null, new GameEvent[] { extendedEvent });
    }

    private static ChampionshipStanding[] OrderConstructors(IEnumerable<ChampionshipStanding> standings) =>
        standings
            .OrderByDescending(standing => standing.Points)
            .ThenByDescending(standing => standing.Wins)
            .ThenBy(standing => standing.TeamName, StringComparer.Ordinal)
            .ToArray();

    private static ChampionshipStanding[] OrderDrivers(IEnumerable<ChampionshipStanding> standings) =>
        standings
            .OrderByDescending(standing => standing.Points)
            .ThenByDescending(standing => standing.Wins)
            .ThenBy(standing => standing.TeamName, StringComparer.Ordinal)
            .ThenBy(standing => standing.Name, StringComparer.Ordinal)
            .ToArray();
}
