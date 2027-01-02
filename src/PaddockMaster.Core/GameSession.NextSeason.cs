namespace PaddockMaster.Core;

/// <summary>
/// Next season's drivers: deals signed while this season runs, interviews,
/// what the rivals do, and the winter in which drivers age, retire and arrive.
/// </summary>
public sealed partial class GameSession
{
    private NextSeasonDeal? DealFor(Guid driverId) => State.NextSeasonDeals?.FirstOrDefault(deal => deal.DriverId == driverId);

    private IEnumerable<NextSeasonDeal> PlayerDeals() =>
        (State.NextSeasonDeals ?? Array.Empty<NextSeasonDeal>()).Where(deal => deal.TeamId == State.PlayerTeam?.Id);

    /// <summary>The driver signed for one of your cars next season, or null.</summary>
    private NextSeasonDeal? SeatTaken(int car) => PlayerDeals().FirstOrDefault(deal => deal.Seat == car);

    private string? SigningClosed(int fromRound, string what)
    {
        if (State.Season is not Season season)
        {
            return $"{what} open after round {fromRound}.";
        }

        if (CareerOver())
        {
            return "The career is over.";
        }

        return RacesRun() < Math.Min(fromRound, season.Calendar.Count)
            ? $"{what} open after round {fromRound}."
            : null;
    }

    private string? NextSeasonClosed() => SigningClosed(NextSeasonRules.OpensAfterRound, "Deals for next season");

    private int? PlayerPlace()
    {
        if (State.Season is not Season season || State.PlayerTeam is null)
        {
            return null;
        }

        int index = Array.FindIndex(OrderConstructors(season.ConstructorStandings), standing => standing.TeamName == State.PlayerTeam.Name);
        return index < 0 ? null : index + 1;
    }

    private static string? WontJoin(Driver driver, Team? team, int? place) =>
        team is not null && NextSeasonRules.WantedPlace(driver) is int wanted && (place ?? int.MaxValue) > wanted
            ? $"wants a top {wanted} team"
            : null;

    /// <summary>Everyone whose deal ends with this season, and every free agent.</summary>
    private IEnumerable<(Driver Driver, Team? Team)> FreeNextSeason() =>
        (State.AiTeams ?? Array.Empty<Team>())
            .SelectMany(team => GetDriverContracts(team)
                .Where(contract => contract.SeasonsRemaining <= 1)
                .Select(contract => team.Drivers.FirstOrDefault(driver => driver.Id == contract.DriverId))
                .OfType<Driver>()
                .Select(driver => (driver, (Team?)team)))
            .Concat((State.AvailableDrivers ?? Array.Empty<Driver>()).Select(driver => (driver, (Team?)null)));

    private void AddDeal(NextSeasonDeal deal, List<GameEvent>? events = null)
    {
        State = State with { NextSeasonDeals = (State.NextSeasonDeals ?? Array.Empty<NextSeasonDeal>()).Append(deal).ToArray() };
        var signed = new NextSeasonDealEvent(
            DateTimeOffset.UtcNow, deal.TeamId, deal.TeamName, deal.DriverId, deal.DriverName, deal.SalaryPerRace, deal.Seasons);
        _events.Add(signed);
        events?.Add(signed);
    }

    private CommandResult ExecuteSignNextSeasonDriver(SignNextSeasonDriverCommand command)
    {
        if (State.PlayerTeam is not Team team)
        {
            return Fail("Create a team before signing a driver.");
        }

        if (NextSeasonClosed() is string closed)
        {
            return Fail(closed);
        }

        if (command.Seat is not (1 or 2))
        {
            return Fail("Choose car 1 or car 2.");
        }

        if (command.Seasons is < 1 or > CareerRules.MaxContractSeasons)
        {
            return Fail($"Contract length must be between 1 and {CareerRules.MaxContractSeasons} seasons.");
        }

        if (command.SalaryPerRace <= 0)
        {
            return Fail("Salary per race must be positive.");
        }

        if (FreeNextSeason().Where(item => item.Driver.Id == command.DriverId).Select(item => ((Driver, Team?)?)item).FirstOrDefault()
            is not var (driver, from))
        {
            return Fail("That driver is not free next season.");
        }

        if (DealFor(driver.Id) is NextSeasonDeal deal)
        {
            return Fail($"{driver.Name} has signed for {deal.TeamName}.");
        }

        if (SeatTaken(command.Seat) is NextSeasonDeal taken)
        {
            return Fail($"{taken.DriverName} has signed for car {command.Seat}.");
        }

        Driver? holder = team.Drivers.ElementAtOrDefault(command.Seat - 1);
        if (holder is not null && GetDriverContracts(team).Any(item => item.DriverId == holder.Id && item.SeasonsRemaining > 1))
        {
            return Fail($"{holder.Name} is signed for car {command.Seat} next season.");
        }

        if (NextSeasonRules.OpenSeats(team, State.NextSeasonDeals) == 0)
        {
            return Fail("Both seats are taken for next season.");
        }

        if (TalksClosed(driver.Id, driver.Name) is string noTalks)
        {
            return Fail(noTalks);
        }

        if (WontJoin(driver, from, PlayerPlace()) is string refusal)
        {
            return Fail($"{driver.Name} {refusal}.");
        }

        DriverCharacter character = DriverCharacter.Of(driver.Id);
        int longest = character.LongestDealAt(driver.Age);
        if (command.Seasons > longest)
        {
            return Fail($"{driver.Name} signs for {CareerRules.Seasons(longest)} at most.");
        }

        if (Negotiate(driver.Id, driver.Name, NextSeasonRules.OpeningAsk(driver, from is not null), command.SalaryPerRace)
            is ContractOfferRefusedEvent refused)
        {
            return Done(refused);
        }

        var events = new List<GameEvent>();
        AddDeal(new NextSeasonDeal(
            driver.Id, driver.Name, team.Id, team.Name, command.Seat, command.SalaryPerRace, command.Seasons), events);
        RemoveCandidate(driver.Id);
        if (holder is not null)
        {
            CloseMail(holder.Id, $"You signed {driver.Name} for the seat instead.");
        }

        AddNews(NewsKind.Team, $"{driver.Name} signs for {team.Name} from season {State.SeasonNumber + 1}");
        return new CommandResult(true, null, events);
    }

    // ---- Interviews ------------------------------------------------------

    private CommandResult ExecuteStartInterviews(StartInterviewsCommand command)
    {
        if (InterviewsClosed() is string closed)
        {
            return Fail(closed);
        }

        Guid[] ids = command.DriverIds.Distinct().ToArray();
        if (ids.Length is < 1 or > NextSeasonRules.MaximumCandidates)
        {
            return Fail($"Pick one to {NextSeasonRules.MaximumCandidates} drivers to interview.");
        }

        var candidates = new List<InterviewCandidate>();
        foreach (Guid id in ids)
        {
            (Driver Driver, Team? Team)[] found = FreeNextSeason().Where(item => item.Driver.Id == id).ToArray();
            if (found.Length == 0 || DealFor(id) is not null)
            {
                return Fail("One of those drivers is not free next season.");
            }

            candidates.Add(new InterviewCandidate(id, found[0].Driver.Name, Array.Empty<InterviewQuestion>()));
        }

        Team team = State.PlayerTeam!;
        if (team.Budget < NextSeasonRules.RoundCost)
        {
            return Fail($"An interview round costs {NextSeasonRules.RoundCost:N0}.");
        }

        if (HrManager is { JobBusy: true } busy)
        {
            return Fail($"{busy.Name} is busy with the new contracts until after the next race.");
        }

        var events = new List<GameEvent>();
        State = State with
        {
            PlayerTeam = Pay(team, TransactionKind.Expense, NextSeasonRules.RoundCost, "Staff", "Driver interviews", events),
            Interviews = new InterviewRound(InterviewStep.Call, candidates)
        };
        UpdateStaff(HrManager! with { Job = StaffJob.Interviews });
        return new CommandResult(true, null, events);
    }

    /// <summary>Why no interview round can start now, or null.</summary>
    private string? InterviewsClosed()
    {
        if (State.PlayerTeam is not Team team)
        {
            return "Create a team first.";
        }

        return SigningClosed(NextSeasonRules.InterviewsAfterRound, "Interviews") ??
            (State.Interviews is not null ? "An interview round is already running."
                : State.Season!.Outcome != SeasonOutcome.InProgress ? "There are no races left for interviews this season."
                : NextSeasonRules.OpenSeats(team, State.NextSeasonDeals) == 0 ? "Both seats are taken for next season."
                : HrManager is null ? "Interviews need an HR manager."
                : null);
    }

    private InterviewCandidate? CandidateFor(Guid driverId) =>
        State.Interviews?.Candidates.FirstOrDefault(candidate => candidate.DriverId == driverId);

    private void UpdateCandidate(InterviewCandidate updated) => State = State with
    {
        Interviews = State.Interviews! with
        {
            Candidates = State.Interviews.Candidates
                .Select(candidate => candidate.DriverId == updated.DriverId ? updated : candidate)
                .ToArray()
        }
    };

    private CommandResult ExecuteAskInterviewQuestion(AskInterviewQuestionCommand command)
    {
        if (CandidateFor(command.DriverId) is not InterviewCandidate candidate)
        {
            return Fail("That driver is not in the interviews.");
        }

        if (!Enum.IsDefined(command.Question))
        {
            return Fail("Choose a question.");
        }

        if (State.Interviews!.Step != InterviewStep.Interview)
        {
            return Fail(State.Interviews.Step == InterviewStep.Call
                ? "They have only been called: ask your questions after the next race."
                : "The interviews are over.");
        }

        if (candidate.Asked.Contains(command.Question))
        {
            return Fail("You have asked that already.");
        }

        int questions = NextSeasonRules.Questions(StaffRules.RatingOf(State.PlayerTeam!, StaffRules.HrRecruitment));
        if (candidate.Asked.Count >= questions)
        {
            return Fail($"{candidate.Name} has answered {questions} questions.");
        }

        UpdateCandidate(candidate with { Asked = candidate.Asked.Append(command.Question).ToArray() });
        return Done();
    }

    private CommandResult ExecuteBookTestDay(BookTestDayCommand command)
    {
        if (CandidateFor(command.DriverId) is not InterviewCandidate candidate)
        {
            return Fail("That driver is not in the interviews.");
        }

        if (State.Interviews!.Step != InterviewStep.TestDay)
        {
            return Fail(State.Interviews.Step == InterviewStep.Offer ? "The test day has gone." : "The test day comes after the interviews.");
        }

        if (candidate.TestBooked)
        {
            return Fail($"{candidate.Name} already has a test day.");
        }

        if (State.PlayerTeam!.Budget < NextSeasonRules.TestDayCost)
        {
            return Fail($"A test day costs {NextSeasonRules.TestDayCost:N0}.");
        }

        var events = new List<GameEvent>();
        State = State with
        {
            PlayerTeam = Pay(
                State.PlayerTeam, TransactionKind.Expense, NextSeasonRules.TestDayCost, "Staff", $"Test day: {candidate.Name}", events)
        };
        UpdateCandidate(candidate with { TestBooked = true });
        return new CommandResult(true, null, events);
    }

    private CommandResult ExecuteDropInterview(DropInterviewCommand command)
    {
        if (CandidateFor(command.DriverId) is null)
        {
            return Fail("That driver is not in the interviews.");
        }

        RemoveCandidate(command.DriverId);
        return Done();
    }

    /// <summary>Takes a driver out of the interviews; the round ends with its last driver.</summary>
    private void RemoveCandidate(Guid driverId)
    {
        if (State.Interviews is not InterviewRound round)
        {
            return;
        }

        InterviewCandidate[] left = round.Candidates.Where(candidate => candidate.DriverId != driverId).ToArray();
        State = State with { Interviews = left.Length == 0 ? null : round with { Candidates = left } };
    }

    /// <summary>HR moves the interviews on a step after a race.</summary>
    private void MoveInterviewsOn()
    {
        if (State.Interviews is not InterviewRound round || round.Step == InterviewStep.Offer)
        {
            return;
        }

        foreach (InterviewCandidate booked in round.Candidates.Where(candidate => candidate.TestBooked && !candidate.Tested))
        {
            UpdateDriver(booked.DriverId, driver => DriverGrowthRules.Narrow(driver, 99, NextSeasonRules.TestedRange));
        }

        InterviewStep next = round.Step + 1;
        State = State with
        {
            Interviews = new InterviewRound(
                next,
                round.Candidates.Select(candidate => candidate.TestBooked ? candidate with { Tested = true } : candidate).ToArray())
        };
        string names = MailRules.List(round.Candidates.Select(candidate => candidate.Name).ToArray());
        (string subject, string body) = next switch
        {
            InterviewStep.Interview => (
                "The interviews are ready",
                $"I have called {names}. They will talk to us before the next race.\nChoose your questions: each driver answers only a few."),
            InterviewStep.TestDay => (
                "Shall we test them?",
                $"The talking is done. A test day shows how good a driver could become. It costs {StaffRules.Short(NextSeasonRules.TestDayCost)} each.\n" +
                "Book it before the next race, or we go on without."),
            _ => (
                "Time to make an offer",
                $"We know what we can know about {names}.\nChoose one and make an offer before another team does.")
        };
        SendMail(MailKind.Market, MailRules.Sender(State.PlayerTeam!, StaffRules.HrRecruitment), subject, body);
    }

    private string Answer(Driver driver, Team? team, InterviewQuestion question)
    {
        DriverCharacter character = DriverCharacter.Of(driver.Id);
        switch (question)
        {
            case InterviewQuestion.WhatWouldMakeYouSign:
                return character.WantsFirstSeat
                    ? "Wants to be the number one: leaves after a season in car 2"
                    : "Is happy next to a faster driver";
            case InterviewQuestion.LowestPay:
                return $"Takes {StaffRules.Short(LowestPay(driver, team))} a race";
            case InterviewQuestion.HowLong:
                int longest = character.LongestDealAt(driver.Age);
                return $"Signs for up to {CareerRules.Seasons(longest)}";
            default:
                string with = State.PlayerTeam!.Staff.FirstOrDefault(member => member.Role == StaffRules.RaceEngineer)?.Name ?? "an engineer";
                return character.Learning switch
                {
                    >= 4 => $"Would learn fast with {with} (+{character.Learning}%)",
                    <= -4 => $"Would learn slowly with {with} ({character.Learning}%)",
                    _ => $"Would learn like most with {with}"
                };
        }
    }

    private int LowestPay(Driver driver, Team? team) =>
        LowestSalary(driver.Id, NextSeasonRules.OpeningAsk(driver, team is not null));

    // ---- What the rivals do ----------------------------------------------

    /// <summary>
    /// Once drivers may sign for next season, one rival a round fills a seat,
    /// the best-placed first: it keeps its own driver unless someone clearly
    /// better would come.
    /// </summary>
    private IReadOnlyList<GameEvent> RivalsSignForNextSeason(IReadOnlyList<ChampionshipStanding> constructors, bool finalEvent)
    {
        var events = new List<GameEvent>();
        int round = CurrentRound;
        if (round < NextSeasonRules.OpensAfterRound || finalEvent || State.AiTeams is null)
        {
            return events;
        }

        if (round == NextSeasonRules.OpensAfterRound)
        {
            SendMarketMail();
        }

        ChampionshipStanding[] table = OrderConstructors(constructors);
        int Place(Team team) => Array.FindIndex(table, standing => standing.TeamName == team.Name) + 1;
        Team? rival = State.AiTeams
            .Where(team => NextSeasonRules.OpenSeats(team, State.NextSeasonDeals) > 0)
            .OrderBy(Place)
            .FirstOrDefault();
        if (rival is null)
        {
            return events;
        }

        IEnumerable<(Driver Driver, Team? Team)> yours = round >= NextSeasonRules.YourDriversLeaveAfterRound
            ? GetDriverContracts(State.PlayerTeam!)
                .Where(contract => contract.SeasonsRemaining <= 1)
                .Select(contract => State.PlayerTeam!.Drivers.FirstOrDefault(driver => driver.Id == contract.DriverId))
                .OfType<Driver>()
                .Select(driver => (driver, (Team?)State.PlayerTeam))
            : Array.Empty<(Driver, Team?)>();
        (Driver Driver, Team? Team)[] free = FreeNextSeason().Concat(yours)
            .Where(item => DealFor(item.Driver.Id) is null)
            .OrderByDescending(item => NextSeasonRules.Value(item.Driver))
            .ThenBy(item => item.Driver.Name, StringComparer.Ordinal)
            .ToArray();
        Driver? own = free.Where(item => item.Team?.Id == rival.Id).Select(item => item.Driver).FirstOrDefault();
        (Driver Driver, Team? Team) best = free.FirstOrDefault(item =>
            item.Team?.Id != rival.Id && WontJoin(item.Driver, item.Team, Place(rival)) is null);
        if (own is not null &&
            (best.Driver is null || NextSeasonRules.Value(best.Driver) < NextSeasonRules.Value(own) + 3))
        {
            int seasons = own.Age >= 35 ? 1 : own.Pace >= 70 ? 2 : 1;
            State = State with
            {
                AiTeams = State.AiTeams.Select(team => team.Id != rival.Id ? team : team with
                {
                    DriverContracts = GetDriverContracts(team)
                        .Select(contract => contract.DriverId != own.Id ? contract : contract with
                        {
                            SeasonsRemaining = 1 + seasons,
                            SalaryPerRace = Math.Max(contract.SalaryPerRace, DriverContractRules.SuggestedSalaryPerRace(own.Pace))
                        })
                        .ToArray()
                }).ToArray()
            };
            RemoveCandidate(own.Id);
            AddNews(NewsKind.Rival, $"{own.Name} stays at {rival.Name} until the end of season {State.SeasonNumber + seasons}");
            return events;
        }

        if (best.Driver is not Driver signed)
        {
            return events;
        }

        int length = signed.Age >= 35 ? 1 : signed.Pace >= 70 ? 2 : 1;
        bool interviewed = CandidateFor(signed.Id) is not null;
        AddDeal(new NextSeasonDeal(
            signed.Id, signed.Name, rival.Id, rival.Name, 1,
            NextSeasonRules.OpeningAsk(signed, best.Team is not null), length), events);
        RemoveCandidate(signed.Id);
        AddNews(NewsKind.Rival, $"{signed.Name} signs for {rival.Name} from season {State.SeasonNumber + 1}");
        if (best.Team?.Id == State.PlayerTeam!.Id)
        {
            CloseMail(signed.Id, $"{signed.Name} signed for {rival.Name}.");
            SendMail(
                MailKind.Market,
                (signed.Name, "Driver"),
                $"I have signed for {rival.Name}",
                $"We had no deal for next season, and {rival.Name} did not wait. I join them in the winter.\n" +
                "I will race for you until the end of this one. You need someone for my seat.");
        }
        else if (interviewed)
        {
            SendMail(
                MailKind.Market,
                MailRules.Sender(State.PlayerTeam, StaffRules.HrRecruitment),
                $"{signed.Name} has signed elsewhere",
                $"{rival.Name} were quicker: {signed.Name} joins them next season and is out of our interviews.");
        }

        return events;
    }

    private void SendMarketMail()
    {
        int count = FreeNextSeason().Count(item => item.Team is not null);
        int open = NextSeasonRules.OpenSeats(State.PlayerTeam!, State.NextSeasonDeals);
        SendMail(
            MailKind.Market,
            MailRules.Sender(State.PlayerTeam!, StaffRules.HrRecruitment),
            count == 1 ? "One rival driver is free next season" : $"{count} rival drivers are free next season",
            "Drivers in the last season of a deal may now sign for next year. The Driver market lists them, and we can interview three.\n" +
            (open == 0
                ? "Both our drivers are signed for next season, so there is no hurry."
                : $"We have {(open == 1 ? "one seat" : "two seats")} to fill. The best teams choose first, one a round."));
    }

    // ---- The winter ------------------------------------------------------

    /// <summary>
    /// After the teams' deals have been counted down: next season's drivers
    /// arrive, everyone is a year older, some without a team retire, and
    /// rookies take their place on the market.
    /// </summary>
    private IReadOnlyList<GameEvent> SettleWinterDrivers(Team before)
    {
        var events = new List<GameEvent>();
        List<Driver> market = (State.AvailableDrivers ?? Array.Empty<Driver>()).ToList();
        Team Arrive(Team team, IReadOnlyList<Driver> earlier)
        {
            NextSeasonDeal[] deals = (State.NextSeasonDeals ?? Array.Empty<NextSeasonDeal>()).Where(deal => deal.TeamId == team.Id).ToArray();
            if (deals.Length == 0)
            {
                return team;
            }

            // Whoever stays keeps the car they had.
            var seats = new Driver?[2];
            foreach (Driver driver in team.Drivers)
            {
                int had = earlier.ToList().FindIndex(item => item.Id == driver.Id);
                seats[had is 0 or 1 && seats[had] is null ? had : seats[0] is null ? 0 : 1] = driver;
            }

            List<DriverContract> contracts = GetDriverContracts(team).ToList();
            foreach (NextSeasonDeal deal in deals)
            {
                int seat = seats[deal.Seat - 1] is null ? deal.Seat - 1 : Array.IndexOf(seats, null);
                if (seat < 0 || market.FirstOrDefault(driver => driver.Id == deal.DriverId) is not Driver driver)
                {
                    continue;
                }

                market.Remove(driver);
                seats[seat] = driver;
                contracts.Add(new DriverContract(
                    driver.Id, deal.SalaryPerRace, deal.Seasons, DriverCharacter.Of(driver.Id).WantsFirstSeat));
            }

            return team with { Drivers = seats.OfType<Driver>().ToArray(), DriverContracts = contracts };
        }

        Team player = Arrive(State.PlayerTeam!, before.Drivers);
        Team[]? rivals = State.AiTeams?.Select(team => Arrive(team, team.Drivers)).ToArray();

        static Team Older(Team team) => team with { Drivers = team.Drivers.Select(DriverGrowthRules.Older).ToArray() };
        player = Older(player);
        rivals = rivals?.Select(Older).ToArray();
        market = market.Select(DriverGrowthRules.Older).ToList();

        // Its own dice, so the career's other draws stay as they were.
        var random = new SeededRandom(StaffRules.StableHash($"winter:{State.Seed}:{State.SeasonNumber}"));
        foreach (Driver driver in market.OrderBy(driver => driver.Name, StringComparer.Ordinal).ToArray())
        {
            if (random.NextInt(0, 100) >= DriverGrowthRules.RetirementChance(driver.Age))
            {
                continue;
            }

            market.Remove(driver);
            AddNews(NewsKind.Rival, $"{driver.Name} retires at {driver.Age}");
            var retired = new DriverRetiredEvent(DateTimeOffset.UtcNow, driver.Id, driver.Name, driver.Age);
            _events.Add(retired);
            events.Add(retired);
        }

        const int MarketSize = 18;
        const int FewestRookies = 2;
        // Older drivers nobody wanted move to another sport and make room.
        while (market.Count > MarketSize - FewestRookies &&
            market.Where(driver => driver.Age > 24).OrderBy(driver => driver.Pace).ThenBy(driver => driver.Name, StringComparer.Ordinal).FirstOrDefault() is Driver slowest)
        {
            market.Remove(slowest);
        }

        var taken = new HashSet<string>(
            market.Concat(player.Drivers).Concat(rivals?.SelectMany(team => team.Drivers) ?? Array.Empty<Driver>()).Select(driver => driver.Name)
                .Concat((State.StaffMarket ?? NoStaff).Concat(player.Staff).Concat(rivals?.SelectMany(team => team.Staff) ?? NoStaff).Select(member => member.Name))
                .Concat((State.CareerHistory ?? Array.Empty<Season>()).SelectMany(season => season.DriverStandings).Select(standing => standing.Name)),
            StringComparer.Ordinal);
        // Careers with drivers from before they had ages keep the market they have.
        int rookies = market.Concat(player.Drivers).All(driver => driver.Age <= 0) ? 0 : Math.Max(FewestRookies, MarketSize - market.Count);
        for (int index = 0; index < rookies; index++)
        {
            string name = StaffRules.Unique(StaffRules.PersonName($"rookie:{State.Seed}:{State.SeasonNumber}:{index}"), taken);
            market.Add(DriverGrowthRules.Rookie(random, name));
        }

        State = State with
        {
            PlayerTeam = player,
            AiTeams = rivals,
            AvailableDrivers = market.OrderBy(driver => driver.Name, StringComparer.Ordinal).ToArray(),
            NextSeasonDeals = null,
            Interviews = null,
            Later = null,
            ScoutTarget = State.ScoutTarget is Guid target && market.Any(driver => driver.Id == target) ? target : null
        };
        return events;
    }

    // ---- Screens ---------------------------------------------------------

    /// <summary>Who could drive for you next season, the quickest first, and the seats you have for them.</summary>
    public NextSeasonSnapshot GetNextSeasonMarket()
    {
        Team team = State.PlayerTeam ?? throw new InvalidOperationException("Create a team first.");
        IReadOnlyList<DriverContract> contracts = GetDriverContracts(team);
        NextSeatSnapshot[] seats = new[] { 1, 2 }.Select(car =>
        {
            Driver? holder = team.Drivers.ElementAtOrDefault(car - 1);
            int left = holder is null ? 0 : contracts.FirstOrDefault(item => item.DriverId == holder.Id)?.SeasonsRemaining ?? 1;
            if (holder is not null && left > 1)
            {
                return new NextSeatSnapshot(car, holder.Name, State.SeasonNumber + left - 1, null);
            }

            NextSeasonDeal? deal = SeatTaken(car);
            return new NextSeatSnapshot(car, deal?.DriverName, deal is null ? 0 : State.SeasonNumber + deal.Seasons, holder?.Name);
        }).ToArray();
        return new NextSeasonSnapshot(
            State.SeasonNumber + 1,
            FreeNextSeason()
                .Select(item => ToNextSeason(item.Driver, item.Team))
                .OrderByDescending(driver => driver.Pace)
                .ThenByDescending(driver => driver.Potential.Maximum)
                .ThenBy(driver => driver.Name, StringComparer.Ordinal)
                .ToArray(),
            seats,
            NextSeasonClosed(),
            InterviewsClosed(),
            State.AiTeams?.Sum(rival => NextSeasonRules.OpenSeats(rival, State.NextSeasonDeals)) ?? 0);
    }

    private NextSeasonDriverSnapshot ToNextSeason(Driver driver, Team? from)
    {
        InterviewCandidate? candidate = CandidateFor(driver.Id);
        bool Asked(InterviewQuestion question) => candidate?.Asked.Contains(question) == true;
        DriverCharacter character = DriverCharacter.Of(driver.Id);
        int rating = StaffRules.RatingOf(State.PlayerTeam!, StaffRules.RaceEngineer, 1);
        // The winter comes first, then four seasons in your car.
        IReadOnlyList<PacePoint> ahead = Forecast(driver, rating, false, State.SeasonNumber + 3);
        return new NextSeasonDriverSnapshot(
            driver.Id, driver.Name, driver.Age, from?.Name, driver.Pace, driver.Potential,
            DriverGrowthRules.SeasonLoss(driver.Age) > 0 ? -1
                : DriverGrowthRules.SeasonShare(driver.Age) > 0 && Guess(driver) - driver.Pace >= 1 ? 1 : 0,
            CurrentAsk(driver.Id, NextSeasonRules.OpeningAsk(driver, from is not null)),
            OffersLeft(driver.Id),
            WontJoin(driver, from, PlayerPlace()),
            DealFor(driver.Id)?.TeamName,
            TalksClosed(driver.Id, driver.Name),
            candidate is not null,
            Asked(InterviewQuestion.WhatWouldMakeYouSign) ? character.WantsFirstSeat : null,
            Asked(InterviewQuestion.LowestPay) ? LowestPay(driver, from) : null,
            Asked(InterviewQuestion.HowLong) ? character.LongestDealAt(driver.Age) : 0,
            Enumerable.Range(0, 4)
                .Select(year => (int)Math.Floor(ahead.LastOrDefault(point => point.Season == State.SeasonNumber + year)?.Pace ?? DriverGrowthRules.Exact(driver)))
                .ToArray());
    }

    /// <summary>The interview round in progress, or null.</summary>
    public InterviewsSnapshot? GetInterviews()
    {
        if (State.Interviews is not InterviewRound round || State.PlayerTeam is null)
        {
            return null;
        }

        int hr = StaffRules.RatingOf(State.PlayerTeam, StaffRules.HrRecruitment);
        return new InterviewsSnapshot(
            round.Step,
            round.Candidates
                .Select(candidate => FindDriver(candidate.DriverId) is not var (driver, team) ? null : new InterviewCandidateSnapshot(
                    ToNextSeason(driver, team),
                    candidate.Asked.Select(question => new InterviewAnswer(question, Answer(driver, team, question))).ToArray(),
                    candidate.TestBooked,
                    candidate.Tested))
                .OfType<InterviewCandidateSnapshot>()
                .ToArray(),
            NextSeasonRules.Questions(hr),
            HrManager?.Name,
            hr,
            HrManager?.Job == StaffJob.Interviews);
    }
}
