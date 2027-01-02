namespace PaddockMaster.Core;

public sealed partial class GameSession
{
    /// <summary>
    /// Gives every team a full thirteen-seat staff and the game a staff
    /// market: a new team's first roster, and old saves (two staff in the old
    /// roles) converted when they load. A game that already has a market came
    /// with the thirteen seats, so it is left as it is: a seat that is empty
    /// was left empty by a firing or a departure, and stays empty until
    /// someone is hired.
    /// </summary>
    internal static GameState WithFullStaff(GameState state)
    {
        if (state.StaffMarket is not null)
        {
            return state;
        }

        static int Level(Team team, int fallback) => team.Staff.Count == 0
            ? fallback
            : (int)Math.Round(team.Staff.Average(member => member.Rating));

        Team? player = state.PlayerTeam is null ? null : StaffRules.EnsureRoster(state.PlayerTeam, Level(state.PlayerTeam, 65));
        Team[]? rivals = state.AiTeams?
            .Select(team => StaffRules.EnsureRoster(team, Level(team, 60)))
            .ToArray();
        IReadOnlyList<Staff>? market = player is null
            ? null
            : StaffRules.RefreshMarket(null, state.Seed, 0, StaffRules.RatingOf(player, StaffRules.HrRecruitment));

        return state with { PlayerTeam = player, AiTeams = rivals, StaffMarket = market };
    }

    /// <summary>
    /// Gives everyone after the first holder of a name another one: your
    /// staff keep theirs, then the rivals', then the market's.
    /// </summary>
    internal static GameState WithUniqueNames(GameState state)
    {
        if (state.StaffMarket is null)
        {
            return state;
        }

        var taken = new HashSet<string>(StringComparer.Ordinal);
        IReadOnlyList<Staff> Rename(IReadOnlyList<Staff> staff)
        {
            Staff[] renamed = staff.Select(member => member with { Name = StaffRules.Unique(member.Name, taken) }).ToArray();
            return renamed.SequenceEqual(staff) ? staff : renamed;
        }

        Team Named(Team team) => Rename(team.Staff) is var staff && ReferenceEquals(staff, team.Staff) ? team : team with { Staff = staff };
        return state with
        {
            PlayerTeam = state.PlayerTeam is null ? null : Named(state.PlayerTeam),
            AiTeams = state.AiTeams?.Select(Named).ToArray(),
            StaffMarket = Rename(state.StaffMarket)
        };
    }

    /// <summary>Staff named after a team in an older save get a person's name; nothing else about them changes.</summary>
    private static GameState WithPersonNames(GameState state)
    {
        static Team Rename(Team team) => team with { Staff = team.Staff.Select(StaffRules.WithPersonName).ToArray() };
        return state with
        {
            PlayerTeam = state.PlayerTeam is null ? null : Rename(state.PlayerTeam),
            AiTeams = state.AiTeams?.Select(Rename).ToArray(),
            StaffMarket = state.StaffMarket?.Select(StaffRules.WithPersonName).ToArray()
        };
    }

    private int CurrentRound => State.Season is null ? 0 : State.Season.CurrentEventIndex + 1;

    private CommandResult ExecuteHireStaff(HireStaffCommand command)
    {
        if (State.PlayerTeam is null || State.Phase == GamePhase.TeamCreation)
        {
            return Fail("Create a team before hiring staff.");
        }

        Team team = State.PlayerTeam;
        int hr = StaffRules.RatingOf(team, StaffRules.HrRecruitment);
        Staff? candidate = State.StaffMarket?.FirstOrDefault(member => member.Id == command.StaffId);
        Team? rival = candidate is null
            ? State.AiTeams?.FirstOrDefault(item => item.Staff.Any(member => member.Id == command.StaffId))
            : null;
        candidate ??= rival?.Staff.First(member => member.Id == command.StaffId);
        if (candidate is null)
        {
            return Fail("That person is not on the market.");
        }

        if (TalksClosed(candidate.Id, candidate.Name) is string closed)
        {
            return Fail(closed);
        }

        int seat = candidate.Role == StaffRules.RaceEngineer
            ? command.Seat is 1 or 2 ? command.Seat : StaffRules.Holder(team, StaffRules.RaceEngineer, 1) is null ? 1 : 2
            : 0;
        int asking = StaffRules.AskingSalary(candidate, rival is not null, hr);
        int salary = command.SalaryPerRace ?? CurrentAsk(candidate.Id, asking);
        if (salary <= 0)
        {
            return Fail("Salary per race must be positive.");
        }

        int fee = rival is null ? 0 : StaffRules.ReleaseFee(candidate);
        Staff? outgoing = StaffRules.Holder(team, candidate.Role, seat);
        int severance = outgoing is null ? 0 : StaffRules.Severance(outgoing);
        if (team.Budget < fee + severance + salary)
        {
            return Fail($"Signing {candidate.Name} needs {fee + severance + salary:N0} now; the team has {team.Budget:N0}.");
        }

        if (Negotiate(candidate.Id, candidate.Name, asking, salary) is ContractOfferRefusedEvent refused)
        {
            return new CommandResult(true, null, new GameEvent[] { refused });
        }

        var events = new List<GameEvent>();
        if (fee > 0)
        {
            team = Pay(team, TransactionKind.Expense, fee, "Staff", $"Release fee: {candidate.Name} from {rival!.Name}", events);
        }

        var market = (State.StaffMarket ?? Array.Empty<Staff>()).Where(member => member.Id != candidate.Id).ToList();
        if (outgoing is not null)
        {
            if (severance > 0)
            {
                team = Pay(team, TransactionKind.Expense, severance, "Staff", $"Severance: {outgoing.Name}", events);
            }

            market.Add(JobRules.Freed(outgoing));
            events.Add(new StaffLeftEvent(DateTimeOffset.UtcNow, team.Id, outgoing.Id, outgoing.Name, outgoing.Role, null, severance));
        }

        Staff signed = JobRules.Freed(candidate) with
        {
            Seat = seat,
            SalaryPerRace = salary,
            RacesRemaining = StaffRules.ContractRaces
        };
        team = team with
        {
            Staff = team.Staff
                .Where(member => member.Id != outgoing?.Id)
                .Append(signed)
                .OrderBy(member => StaffRules.SeatIndex(member.Role, member.Seat))
                .ToArray()
        };

        Team[]? rivals = State.AiTeams?.ToArray();
        if (rival is not null && rivals is not null)
        {
            // The rival takes the fee and fills the seat from the market.
            Team paid = rival with
            {
                Budget = rival.Budget + fee,
                Staff = rival.Staff.Where(member => member.Id != candidate.Id).ToArray()
            };
            (Team refilled, IReadOnlyList<Staff> left, _) = StaffRules.FillVacancies(paid, market);
            market = left.ToList();
            rivals = rivals.Select(item => item.Id == rival.Id ? refilled : item).ToArray();
        }

        State = State with
        {
            PlayerTeam = team,
            AiTeams = rivals,
            StaffMarket = market,
            StaffOffer = State.StaffOffer?.StaffId == outgoing?.Id ? null : State.StaffOffer
        };
        if (outgoing is not null)
        {
            CloseTalks(outgoing.Id, TalksClosedReason.Released);
            CloseMail(outgoing.Id, $"You replaced {outgoing.Name} with {signed.Name}.");
        }

        string role = StaffRules.Role(signed.Role).Short.ToLowerInvariant();
        AddNews(NewsKind.Team, rival is null
            ? $"{signed.Name} joins {team.Name} as {role}"
            : $"{signed.Name} leaves {rival.Name} to join {team.Name} as {role}");
        events.Add(new StaffHiredEvent(DateTimeOffset.UtcNow, team.Id, signed.Id, signed.Name, signed.Role, salary, fee));
        _events.AddRange(events.Where(item => item is not FinancialTransactionEvent));
        return new CommandResult(true, null, events);
    }

    private CommandResult ExecuteFireStaff(FireStaffCommand command)
    {
        if (State.PlayerTeam is null || State.Phase == GamePhase.TeamCreation)
        {
            return Fail("Create a team before changing staff.");
        }

        Team team = State.PlayerTeam;
        Staff? member = team.Staff.FirstOrDefault(item => item.Id == command.StaffId);
        if (member is null)
        {
            return Fail("That person is not on your staff.");
        }

        int severance = StaffRules.Severance(member);
        if (team.Budget < severance)
        {
            return Fail($"Letting {member.Name} go costs {severance:N0} in severance.");
        }

        var events = new List<GameEvent>();
        if (severance > 0)
        {
            team = Pay(team, TransactionKind.Expense, severance, "Staff", $"Severance: {member.Name}", events);
        }

        team = team with { Staff = team.Staff.Where(item => item.Id != member.Id).ToArray() };
        State = State with
        {
            PlayerTeam = team,
            StaffMarket = (State.StaffMarket ?? Array.Empty<Staff>()).Append(JobRules.Freed(member)).ToArray(),
            StaffOffer = State.StaffOffer?.StaffId == member.Id ? null : State.StaffOffer
        };
        CloseTalks(member.Id, TalksClosedReason.Released);
        CloseMail(member.Id, $"You released {member.Name}.");
        AddNews(NewsKind.Team, $"{member.Name} leaves the team");
        var left = new StaffLeftEvent(DateTimeOffset.UtcNow, team.Id, member.Id, member.Name, member.Role, null, severance);
        events.Add(left);
        _events.Add(left);
        return new CommandResult(true, null, events);
    }

    private CommandResult ExecuteAnswerStaffOffer(AnswerStaffOfferCommand command)
    {
        if (State.PlayerTeam is null || State.StaffOffer is not StaffOffer offer)
        {
            return Fail("There is no offer to answer.");
        }

        Team team = State.PlayerTeam;
        Staff? member = team.Staff.FirstOrDefault(item => item.Id == offer.StaffId);
        if (member is null)
        {
            State = State with { StaffOffer = null };
            return Fail("They have already gone.");
        }

        var events = new List<GameEvent>();
        if (command.Match)
        {
            Staff kept = member with
            {
                SalaryPerRace = offer.SalaryPerRace,
                RacesRemaining = Math.Max(member.RacesRemaining, StaffRules.ContractRaces),
                DealEnd = member.DealEnd == DealEnd.Leaves ? DealEnd.Asks : member.DealEnd
            };
            State = State with
            {
                PlayerTeam = team with { Staff = team.Staff.Select(item => item.Id == kept.Id ? kept : item).ToArray() },
                StaffOffer = null
            };
            AddNews(NewsKind.Team, $"{member.Name} stays: new deal at {StaffRules.Short(offer.SalaryPerRace)} a race");
            CloseMail(member.Id, $"You matched the offer. {member.Name} stays at {StaffRules.Short(offer.SalaryPerRace)} a race.");
        }
        else
        {
            LetGo(member, offer, events);
            CloseMail(member.Id, $"You let {member.Name} join {offer.TeamName}.");
        }

        var answered = new StaffOfferAnsweredEvent(DateTimeOffset.UtcNow, team.Id, member.Id, command.Match, offer.SalaryPerRace);
        events.Add(answered);
        _events.Add(answered);
        return new CommandResult(true, null, events);
    }

    /// <summary>Your staff member joins the rival, who pays you the release fee.</summary>
    private void LetGo(Staff member, StaffOffer offer, List<GameEvent> events)
    {
        Team team = State.PlayerTeam!;
        int fee = StaffRules.ReleaseFee(member);
        team = Pay(team, TransactionKind.Income, fee, "Staff", $"Release fee: {member.Name} to {offer.TeamName}", events);
        team = team with { Staff = team.Staff.Where(item => item.Id != member.Id).ToArray() };

        var market = (State.StaffMarket ?? Array.Empty<Staff>()).ToList();
        Team[]? rivals = State.AiTeams?.Select(rival =>
        {
            if (rival.Id != offer.TeamId)
            {
                return rival;
            }

            Staff? replaced = StaffRules.Holder(rival, member.Role, member.Seat);
            if (replaced is not null)
            {
                market.Add(JobRules.Freed(replaced));
            }

            return rival with
            {
                Budget = rival.Budget - fee,
                Staff = rival.Staff
                    .Where(item => item.Id != replaced?.Id)
                    .Append(JobRules.Freed(member) with
                    {
                        Seat = member.Seat,
                        SalaryPerRace = offer.SalaryPerRace,
                        RacesRemaining = StaffRules.ContractRaces
                    })
                    .OrderBy(item => StaffRules.SeatIndex(item.Role, item.Seat))
                    .ToArray()
            };
        }).ToArray();

        State = State with { PlayerTeam = team, AiTeams = rivals, StaffMarket = market, StaffOffer = null };
        CloseTalks(member.Id, TalksClosedReason.LeftForRival);
        AddNews(NewsKind.Team, $"{member.Name} leaves for {offer.TeamName}; they pay {StaffRules.Short(fee)}");
        events.Add(new StaffLeftEvent(DateTimeOffset.UtcNow, team.Id, member.Id, member.Name, member.Role, offer.TeamName, fee));
    }

    /// <summary>
    /// After a race: contracts run down, an unanswered offer is taken, a new
    /// offer may come in, rivals fill empty seats and the market moves on.
    /// </summary>
    private IReadOnlyList<GameEvent> ApplyStaffRace()
    {
        var events = new List<GameEvent>();
        if (State.PlayerTeam is null)
        {
            return events;
        }

        int round = CurrentRound;
        EndStaffDeals(events);
        (Team team, IReadOnlyList<Staff> renewed) = StaffRules.TickContracts(State.PlayerTeam);
        State = State with { PlayerTeam = team };
        if (renewed.Count == 1)
        {
            AddNews(NewsKind.Team, $"{renewed[0].Name} signs on for {StaffRules.ContractRaces} more races at {StaffRules.Short(renewed[0].SalaryPerRace)} a race");
        }
        else if (renewed.Count > 1)
        {
            AddNews(NewsKind.Team, $"{renewed.Count} staff contracts renewed for {StaffRules.ContractRaces} races: {string.Join(", ", renewed.Select(member => member.Name))}");
        }

        SendStaffContractMails();

        // An offer left unanswered for a race is accepted.
        if (State.StaffOffer is StaffOffer pending && pending.Round < round &&
            State.PlayerTeam.Staff.FirstOrDefault(item => item.Id == pending.StaffId) is Staff leaving)
        {
            LetGo(leaving, pending, events);
            CloseMail(leaving.Id, $"You did not answer. {leaving.Name} joined {pending.TeamName}.");
            SendGoodbyeMail(leaving, pending.TeamName, StaffRules.ReleaseFee(leaving));
        }

        var market = (State.StaffMarket ?? Array.Empty<Staff>()).ToList();
        var rivals = new List<Team>();
        foreach (Team rival in State.AiTeams ?? Array.Empty<Team>())
        {
            (Team ticked, _) = StaffRules.TickContracts(rival);
            (Team filled, IReadOnlyList<Staff> left, _) = StaffRules.FillVacancies(ticked, market);
            market = left.ToList();
            rivals.Add(filled);
        }

        // Each season draws its own market and offers; the first keeps the career's seed.
        int seed = CareerRules.SeasonSeed(State.Seed, State.SeasonNumber);
        int hr = StaffRules.RatingOf(State.PlayerTeam, StaffRules.HrRecruitment);
        IEnumerable<string> employed = rivals.Append(State.PlayerTeam).SelectMany(item => item.Staff).Select(member => member.Name);
        State = State with
        {
            AiTeams = State.AiTeams is null ? null : rivals,
            StaffMarket = StaffRules.RefreshMarket(market, seed, round, hr, employed)
        };

        if (State.StaffOffer is null && State.AiTeams is { Count: > 0 } &&
            StaffRules.RollOffer(State.PlayerTeam, State.AiTeams, seed, round) is StaffOffer offer)
        {
            Staff target = State.PlayerTeam.Staff.First(item => item.Id == offer.StaffId);
            State = State with { StaffOffer = offer };
            AddNews(NewsKind.Team, $"{offer.TeamName} want {target.Name}: {StaffRules.Short(offer.SalaryPerRace)} a race to join them");
            SendOfferMail(target, offer);
            var offered = new StaffOfferEvent(DateTimeOffset.UtcNow, State.PlayerTeam.Id, target.Id, offer.TeamName, offer.SalaryPerRace);
            events.Add(offered);
            _events.Add(offered);
        }

        return events;
    }

    private Team Pay(Team team, TransactionKind kind, int amount, string category, string description, List<GameEvent> events)
    {
        FinancialState finances = team.Finances ?? new FinancialState(team.Budget, Array.Empty<FinancialTransaction>());
        Guid id = _random.NextGuid();
        finances = FinanceRules.ApplyTransaction(finances, kind, amount, category, description, id);
        var transaction = new FinancialTransactionEvent(DateTimeOffset.UtcNow, team.Id, id, kind, amount, category, description);
        events.Add(transaction);
        _events.Add(transaction);
        return team with { Budget = finances.Balance, Finances = finances };
    }

    private static CommandResult Fail(string error) => new(false, error, Array.Empty<GameEvent>());

    // ---- Snapshots -------------------------------------------------------

    private static StaffSnapshot ToSnapshot(Staff member) => new(
        member.Name,
        member.Role,
        member.Rating,
        member.Engineering,
        member.Strategy,
        member.Development,
        member.Id,
        member.Seat,
        member.SalaryPerRace,
        member.RacesRemaining,
        member.Age,
        StaffRules.Role(member.Role).Department,
        StaffRules.Describe(member.Role, member.Rating, member.Seat),
        StaffRules.Severance(member),
        member.DealEnd,
        member.Job);

    private IReadOnlyList<StaffCandidateSnapshot>? StaffMarketSnapshot()
    {
        if (State.PlayerTeam is null)
        {
            return null;
        }

        int hr = StaffRules.RatingOf(State.PlayerTeam, StaffRules.HrRecruitment);
        IEnumerable<StaffCandidateSnapshot> free = (State.StaffMarket ?? Array.Empty<Staff>())
            .Select(member => ToCandidate(member, null, hr));
        IEnumerable<StaffCandidateSnapshot> poachable = (State.AiTeams ?? Array.Empty<Team>())
            .SelectMany(rival => rival.Staff.Select(member => ToCandidate(member, rival, hr)))
            .GroupBy(candidate => candidate.Role)
            .SelectMany(group => group.OrderByDescending(candidate => candidate.ShownRating).Take(4));
        return free.Concat(poachable)
            .OrderBy(candidate => StaffRules.SeatIndex(candidate.Role, candidate.Role == StaffRules.RaceEngineer ? 1 : 0))
            .ThenBy(candidate => candidate.TeamName is null ? 0 : 1)
            .ThenByDescending(candidate => candidate.ShownRating)
            .ToArray();
    }

    /// <summary>Someone else's staff, or a free agent, as your scouts see them.</summary>
    private StaffCandidateSnapshot ToCandidate(Staff member, Team? rival, int hr)
    {
        int shown = StaffRules.ScoutedRating(member, hr);
        ContractTalks? talks = TalksWith(member.Id);
        return new StaffCandidateSnapshot(
            member.Id,
            member.Name,
            member.Role,
            member.Age,
            rival?.Name,
            shown,
            StaffRules.ScoutSpread(hr) > 0,
            CurrentAsk(member.Id, StaffRules.AskingSalary(member, rival is not null, hr)),
            rival is null ? 0 : StaffRules.ReleaseFee(member),
            StaffRules.Describe(member.Role, shown, member.Seat),
            OffersLeft(member.Id),
            talks?.ClosedReason,
            talks?.ClosedRaces ?? 0,
            member.Seat);
    }

    /// <summary>Every rival's drivers and staff, best-placed team first.</summary>
    private IReadOnlyList<RivalTeamSnapshot>? RivalsSnapshot()
    {
        if (State.PlayerTeam is null || State.AiTeams is null)
        {
            return null;
        }

        int hr = StaffRules.RatingOf(State.PlayerTeam, StaffRules.HrRecruitment);
        static (int? Position, ChampionshipStanding? Standing) Place(IReadOnlyList<ChampionshipStanding>? table, string name)
        {
            int index = table?.ToList().FindIndex(standing => standing.Name == name) ?? -1;
            return index < 0 ? (null, null) : (index + 1, table![index]);
        }

        return State.AiTeams
            .Select(rival =>
            {
                IReadOnlyList<DriverContract> contracts = GetDriverContracts(rival);
                (int? position, ChampionshipStanding? team) = Place(State.Season?.ConstructorStandings, rival.Name);
                return new RivalTeamSnapshot(
                    rival.Name,
                    rival.Drivers
                        .Select(driver =>
                        {
                            DriverContract? contract = contracts.FirstOrDefault(item => item.DriverId == driver.Id);
                            (int? place, ChampionshipStanding? standing) = Place(State.Season?.DriverStandings, driver.Name);
                            return new RivalDriverSnapshot(
                                driver.Id,
                                driver.Name,
                                driver.Pace,
                                driver.Potential,
                                contract?.SalaryPerRace ?? 0,
                                contract?.SeasonsRemaining ?? 0,
                                place,
                                standing?.Points ?? 0,
                                standing?.Wins ?? 0,
                                driver.Age);
                        })
                        .ToArray(),
                    rival.Staff.Select(member => ToCandidate(member, rival, hr)).ToArray(),
                    position,
                    team?.Points ?? 0);
            })
            .OrderBy(rival => rival.Position ?? int.MaxValue)
            .ToArray();
    }

    private StaffOfferSnapshot? StaffOfferSnapshot()
    {
        if (State.StaffOffer is not StaffOffer offer ||
            State.PlayerTeam?.Staff.FirstOrDefault(member => member.Id == offer.StaffId) is not Staff member)
        {
            return null;
        }

        return new StaffOfferSnapshot(
            member.Id,
            member.Name,
            member.Role,
            offer.TeamName,
            member.SalaryPerRace,
            offer.SalaryPerRace,
            StaffRules.ReleaseFee(member));
    }
}
