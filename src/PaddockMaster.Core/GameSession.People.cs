namespace PaddockMaster.Core;

/// <summary>
/// The people between races: how drivers grow, what the race engineers and HR
/// work on, staff deals that run out, and the player's to-do list.
/// </summary>
public sealed partial class GameSession
{
    private static readonly Staff[] NoStaff = Array.Empty<Staff>();

    /// <summary>Gives drivers in a new career their age and limit; anyone who has one keeps it.</summary>
    private static GameState WithFutures(GameState state)
    {
        static Driver Future(Driver driver) => driver.Age > 0 ? driver : DriverGrowthRules.WithFuture(driver);
        static Team Team(Team team) => team with { Drivers = team.Drivers.Select(Future).ToArray() };
        return state with
        {
            PlayerTeam = state.PlayerTeam is null ? null : Team(state.PlayerTeam),
            AiTeams = state.AiTeams?.Select(Team).ToArray(),
            AvailableDrivers = state.AvailableDrivers?.Select(Future).ToArray()
        };
    }

    private Staff? HrManager => State.PlayerTeam is null ? null : StaffRules.Holder(State.PlayerTeam, StaffRules.HrRecruitment);

    private void UpdateStaff(Staff updated) => State = State with
    {
        PlayerTeam = State.PlayerTeam! with
        {
            Staff = State.PlayerTeam.Staff.Select(member => member.Id == updated.Id ? updated : member).ToArray()
        }
    };

    private void UpdateDriver(Guid id, Func<Driver, Driver> change)
    {
        Driver[] In(IEnumerable<Driver> drivers) => drivers.Select(driver => driver.Id == id ? change(driver) : driver).ToArray();
        State = State with
        {
            PlayerTeam = State.PlayerTeam! with { Drivers = In(State.PlayerTeam.Drivers) },
            AiTeams = State.AiTeams?.Select(team => team with { Drivers = In(team.Drivers) }).ToArray(),
            AvailableDrivers = State.AvailableDrivers is null ? null : In(State.AvailableDrivers)
        };
    }

    /// <summary>A driver anywhere in the sport, with their team; no team for a free agent.</summary>
    private (Driver Driver, Team? Team)? FindDriver(Guid id)
    {
        foreach (Team team in (State.AiTeams ?? Array.Empty<Team>()).Prepend(State.PlayerTeam!))
        {
            if (team.Drivers.FirstOrDefault(driver => driver.Id == id) is Driver driver)
            {
                return (driver, team);
            }
        }

        return State.AvailableDrivers?.FirstOrDefault(driver => driver.Id == id) is Driver free ? (free, null) : null;
    }

    private static CommandResult Done(params GameEvent[] events) => new(true, null, events);

    // ---- A race ----------------------------------------------------------

    /// <summary>
    /// After a race: every driver grows or fades a little, engineers know their
    /// driver a race better, and the jobs in hand do their work.
    /// </summary>
    private IReadOnlyList<GameEvent> ApplyPeopleRace()
    {
        var events = new List<GameEvent>();
        if (State.PlayerTeam is null)
        {
            return events;
        }

        Driver[] before = State.PlayerTeam.Drivers.ToArray();
        State = State with
        {
            PlayerTeam = JobRules.AfterRace(Grown(State.PlayerTeam, coaching: true)),
            AiTeams = State.AiTeams?.Select(team => JobRules.AfterRace(Grown(team, coaching: false))).ToArray(),
            AvailableDrivers = State.AvailableDrivers?
                .Select(driver => DriverGrowthRules.AfterRace(driver, null, false))
                .ToArray()
        };
        int round = CurrentRound;
        foreach (Driver old in before)
        {
            Driver driver = State.PlayerTeam.Drivers.First(item => item.Id == old.Id);
            if (round % DriverGrowthRules.RacesPerPointSeen == 0)
            {
                UpdateDriver(driver.Id, item => DriverGrowthRules.Narrow(item, 1));
            }

            LogPace(driver, round);
            if (driver.Pace == old.Pace)
            {
                continue;
            }

            var changed = new DriverPaceChangedEvent(
                DateTimeOffset.UtcNow, State.PlayerTeam.Id, driver.Id, driver.Name, old.Pace, driver.Pace);
            _events.Add(changed);
            events.Add(changed);
            SendGrowthMail(driver, old.Pace);
        }

        Staff? hr = HrManager;
        if (hr?.Job == StaffJob.Scout && State.ScoutTarget is Guid target)
        {
            UpdateDriver(target, driver => DriverGrowthRules.Narrow(driver, JobRules.ScoutedPoints));
        }

        if (hr?.Job == StaffJob.Interviews)
        {
            MoveInterviewsOn();
        }

        State = State with
        {
            PlayerTeam = State.PlayerTeam with
            {
                Staff = State.PlayerTeam.Staff.Select(member => member.JobBusy ? member with { JobBusy = false } : member).ToArray()
            }
        };
        return events;
    }

    private static Team Grown(Team team, bool coaching) => team with
    {
        Drivers = team.Drivers.Select((driver, index) => DriverGrowthRules.AfterRace(
            driver,
            StaffRules.RatingOf(team, StaffRules.RaceEngineer, index + 1),
            coaching && StaffRules.Holder(team, StaffRules.RaceEngineer, index + 1)?.Job == StaffJob.Coach)).ToArray()
    };

    /// <summary>Keeps a driver's pace for the growth chart: this season and the three before it.</summary>
    private void LogPace(Driver driver, int round)
    {
        int oldest = State.SeasonNumber - 3;
        State = State with
        {
            PaceLog = (State.PaceLog ?? Array.Empty<PacePoint>())
                .Where(point => point.Season >= oldest &&
                    (point.DriverId, point.Season, point.Round) != (driver.Id, State.SeasonNumber, round))
                .Append(new PacePoint(driver.Id, State.SeasonNumber, round, Math.Round(DriverGrowthRules.Exact(driver), 2)))
                .ToArray()
        };
    }

    /// <summary>The weekend as a session starts it: an engineer who prepared the setup has part of it done.</summary>
    private WeekendState Prepared(WeekendState weekend)
    {
        if (weekend.PracticeDone || weekend.Grid is not null || State.PlayerTeam is not Team team)
        {
            return weekend;
        }

        bool Ready(string driverName)
        {
            int index = team.Drivers.ToList().FindIndex(driver => driver.Name == driverName);
            return index >= 0 && StaffRules.Holder(team, StaffRules.RaceEngineer, index + 1)?.Job == StaffJob.Setup;
        }

        return weekend.Cars.Any(car => car.Setup == 0 && Ready(car.DriverName))
            ? weekend with
            {
                Cars = weekend.Cars
                    .Select(car => car.Setup == 0 && Ready(car.DriverName) ? car with { Setup = JobRules.PreparedSetup } : car)
                    .ToArray()
            }
            : weekend;
    }

    /// <summary>The weekend a race runs on: null when no session was run and nobody prepared a setup.</summary>
    private WeekendState? RaceWeekendState(SeasonEvent seasonEvent)
    {
        WeekendState weekend = WeekendRules.For(seasonEvent, State.PlayerTeam!);
        WeekendState prepared = Prepared(weekend);
        return ReferenceEquals(prepared, weekend) ? seasonEvent.Weekend : prepared;
    }

    // ---- Jobs ------------------------------------------------------------

    private CommandResult ExecuteSetStaffJob(SetStaffJobCommand command)
    {
        if (State.PlayerTeam?.Staff.FirstOrDefault(member => member.Id == command.StaffId) is not Staff member)
        {
            return Fail("That person is not on your staff.");
        }

        if (!JobRules.JobsFor(member.Role).Contains(command.Job))
        {
            return Fail($"{member.Name} does not do that job.");
        }

        if (member.JobBusy && member.Job != command.Job)
        {
            return Fail($"{member.Name} is busy with the new contracts until after the next race.");
        }

        if (command.Job == StaffJob.Scout)
        {
            Guid? target = command.DriverId ?? State.ScoutTarget;
            if (target is not Guid id || FindDriver(id) is not var (driver, _))
            {
                return Fail("Choose a driver to scout on the Driver market.");
            }

            if (driver.Potential.Maximum - driver.Potential.Minimum <= DriverGrowthRules.NarrowestRange)
            {
                return Fail($"The scouts know all they can about {driver.Name}.");
            }

            State = State with { ScoutTarget = id };
        }

        UpdateStaff(member with { Job = command.Job });
        return Done();
    }

    private CommandResult ExecuteSwapRaceEngineers()
    {
        if (State.PlayerTeam is not Team team ||
            StaffRules.Holder(team, StaffRules.RaceEngineer, 1) is not { } first ||
            StaffRules.Holder(team, StaffRules.RaceEngineer, 2) is not { } second)
        {
            return Fail("You need two race engineers to swap them.");
        }

        State = State with
        {
            PlayerTeam = team with
            {
                Staff = team.Staff
                    .Select(member => member.Id == first.Id || member.Id == second.Id
                        ? member with { Seat = 3 - member.Seat, PartnerId = null, RacesTogether = 0 }
                        : member)
                    .OrderBy(member => StaffRules.SeatIndex(member.Role, member.Seat))
                    .ToArray()
            }
        };
        AddNews(NewsKind.Team, $"{first.Name} and {second.Name} change cars");
        return Done();
    }

    // ---- Staff deals -----------------------------------------------------

    /// <summary>What a renewed deal costs with HR working on contracts.</summary>
    private int Discounted(int salary) => HrManager?.Job == StaffJob.Contracts
        ? (int)Math.Round(salary * (1 - JobRules.ContractDiscount) / 1_000, MidpointRounding.AwayFromZero) * 1_000
        : salary;

    /// <summary>HR earned a discount: the job cannot be handed back before the next race.</summary>
    private void MarkContractsWork()
    {
        if (HrManager is { Job: StaffJob.Contracts } hr)
        {
            UpdateStaff(hr with { JobBusy = true });
        }
    }

    private int RenewalSalary(Staff member, int races)
    {
        int rate = Math.Max(member.SalaryPerRace, StaffRules.SalaryFor(member.Rating));
        return Discounted(races > StaffRules.ContractRaces
            ? (int)Math.Round(rate * (1 + JobRules.LongRenewalPremium) / 1_000, MidpointRounding.AwayFromZero) * 1_000
            : rate);
    }

    private static bool CanRenew(Staff member) => member.RacesRemaining <= JobRules.RenewalRaces;

    private static bool AsksForDeal(Staff member) => member.DealEnd == DealEnd.Asks && CanRenew(member);

    private CommandResult ExecuteRenewStaff(RenewStaffCommand command)
    {
        if (State.PlayerTeam?.Staff.FirstOrDefault(item => item.Id == command.StaffId) is not Staff member)
        {
            return Fail("That person is not on your staff.");
        }

        if (CareerOver())
        {
            return Fail("The career is over.");
        }

        if (command.Races is not (StaffRules.ContractRaces or JobRules.LongRenewal))
        {
            return Fail($"A new deal runs {StaffRules.ContractRaces} or {JobRules.LongRenewal} races.");
        }

        if (!CanRenew(member))
        {
            return Fail($"{member.Name} has {NegotiationRules.Races(member.RacesRemaining)} left and will talk with {JobRules.RenewalRaces} to go.");
        }

        if (State.StaffOffer?.StaffId == member.Id)
        {
            return Fail($"{State.StaffOffer.TeamName} want {member.Name}: answer their offer first.");
        }

        int salary = RenewalSalary(member, command.Races);
        MarkContractsWork();
        member = State.PlayerTeam!.Staff.First(item => item.Id == member.Id);
        Staff renewed = member with
        {
            SalaryPerRace = salary,
            RacesRemaining = member.RacesRemaining + command.Races,
            DealEnd = member.DealEnd == DealEnd.Leaves ? DealEnd.Asks : member.DealEnd
        };
        UpdateStaff(renewed);
        CloseMail(member.Id, $"You agreed {command.Races} more races at {StaffRules.Short(salary)} a race.");
        AddNews(NewsKind.Team, $"{member.Name} signs on for {command.Races} more races at {StaffRules.Short(salary)} a race");
        var signed = new StaffDealRenewedEvent(
            DateTimeOffset.UtcNow, State.PlayerTeam.Id, member.Id, member.Name, salary, renewed.RacesRemaining);
        _events.Add(signed);
        return Done(signed);
    }

    private CommandResult ExecuteSetDealEnd(SetDealEndCommand command)
    {
        if (State.PlayerTeam?.Staff.FirstOrDefault(item => item.Id == command.StaffId) is not Staff member)
        {
            return Fail("That person is not on your staff.");
        }

        if (!Enum.IsDefined(command.AtTheEnd))
        {
            return Fail("Choose what happens at the end of the deal.");
        }

        if (member.DealEnd == command.AtTheEnd)
        {
            return Done();
        }

        UpdateStaff(member with { DealEnd = command.AtTheEnd });
        switch (command.AtTheEnd)
        {
            case DealEnd.Asks when CanRenew(member):
                SendStaffContractMail(State.PlayerTeam.Staff.First(item => item.Id == member.Id));
                break;
            case DealEnd.Renews:
                CloseMail(member.Id, $"You let {member.Name}'s deal renew by itself.");
                break;
            case DealEnd.Leaves:
                CloseMail(member.Id, $"You let {member.Name}'s deal run out.");
                break;
        }

        return Done();
    }

    /// <summary>Staff whose last race has gone and who were not given a new deal leave for the market.</summary>
    private void EndStaffDeals(List<GameEvent> events)
    {
        Team team = State.PlayerTeam!;
        Staff[] leaving = team.Staff.Any(member => member.DealEnd != DealEnd.Renews && member.RacesRemaining <= 1)
            ? team.Staff.Where(member => member.DealEnd != DealEnd.Renews && member.RacesRemaining <= 1).ToArray()
            : NoStaff;
        foreach (Staff member in leaving)
        {
            State = State with
            {
                PlayerTeam = State.PlayerTeam! with
                {
                    Staff = State.PlayerTeam.Staff.Where(item => item.Id != member.Id).ToArray()
                },
                StaffMarket = (State.StaffMarket ?? NoStaff).Append(JobRules.Freed(member)).ToArray(),
                StaffOffer = State.StaffOffer?.StaffId == member.Id ? null : State.StaffOffer
            };
            CloseMail(member.Id, $"The deal ended and {member.Name} left.");
            AddNews(NewsKind.Team, $"{member.Name}'s contract has ended: the seat is empty");
            SendMail(
                MailKind.Contract,
                (member.Name, member.Role),
                "My contract has ended",
                "That was my last race for you. Nobody offered me a new deal, so I am leaving today.\n" +
                "My seat is empty until you hire someone. Thank you for everything.");
            var left = new StaffLeftEvent(DateTimeOffset.UtcNow, team.Id, member.Id, member.Name, member.Role, null, 0);
            events.Add(left);
            _events.Add(left);
        }
    }

    private void SendStaffContractMails()
    {
        foreach (Staff member in State.PlayerTeam!.Staff
            .Where(member => member.DealEnd == DealEnd.Asks && member.RacesRemaining == JobRules.RenewalRaces)
            .ToArray())
        {
            SendStaffContractMail(member);
        }
    }

    private void SendStaffContractMail(Staff member) => SendMail(
        MailKind.Contract,
        (member.Name, member.Role),
        "My contract is running out",
        $"I have {NegotiationRules.Races(member.RacesRemaining)} left, and I would like to stay.\n" +
        $"I would sign for {StaffRules.ContractRaces} more races at {StaffRules.Short(RenewalSalary(member, StaffRules.ContractRaces))} a race; " +
        $"now I earn {StaffRules.Short(member.SalaryPerRace)}.\n" +
        "If I hear nothing before my last race, I will leave after it.",
        member.Id);

    private void SendGrowthMail(Driver driver, int before)
    {
        Team team = State.PlayerTeam!;
        int car = team.Drivers.ToList().FindIndex(item => item.Id == driver.Id) + 1;
        Staff? engineer = StaffRules.Holder(team, StaffRules.RaceEngineer, car);
        (string, string) from = engineer is null ? ("Team office", "Administration") : (engineer.Name, engineer.Role);
        if (driver.Pace < before)
        {
            SendMail(
                MailKind.Growth,
                from,
                $"{driver.Name} is down to pace {driver.Pace}",
                $"{driver.Name} is {driver.Age} and has lost a step: pace {driver.Pace}, from {before}.\n" +
                "It happens to everyone in the end, and training will not bring it back. Think about who comes next.");
            return;
        }

        int room = driver.Potential.Maximum - driver.Pace;
        string advice = room <= 1
            ? "That is close to the best the scouts think possible."
            : engineer?.Job == StaffJob.Coach
                ? "The coaching helps. I would keep at it."
                : "More would come faster if I spent my time coaching: see Who works where.";
        SendMail(
            MailKind.Growth,
            from,
            $"{driver.Name} is up to pace {driver.Pace}",
            $"{driver.Name} is now at pace {driver.Pace}. The scouts think {Range(driver.Potential)} is possible.\n{advice}");
    }

    private static string Range(PotentialRange range) =>
        range.Minimum == range.Maximum ? $"{range.Minimum}" : $"{range.Minimum} to {range.Maximum}";

    // ---- The to-do list --------------------------------------------------

    private CommandResult ExecutePutOffTodo(PutOffTodoCommand command)
    {
        if (Todos().FirstOrDefault(item => item.Key == command.Key) is not TodoSnapshot todo)
        {
            return Fail("That is no longer on the list.");
        }

        if (!todo.CanWait)
        {
            return Fail("This cannot wait: it is for before the next race.");
        }

        State = State with
        {
            Later = (State.Later ?? Array.Empty<LaterItem>())
                .Where(item => item.Key != todo.Key && item.Season == State.SeasonNumber && item.UntilRound > RacesRun())
                .Append(new LaterItem(todo.Key, State.SeasonNumber, RacesRun() + 1))
                .ToArray()
        };
        return Done();
    }

    private int RacesRun() => State.Season?.Calendar.Count(seasonEvent => seasonEvent.RaceCompleted) ?? 0;

    /// <summary>Everything that waits for the player now, the most urgent first. Nothing here is saved: it is read from the career.</summary>
    private IReadOnlyList<TodoSnapshot> Todos()
    {
        if (State.PlayerTeam is not Team team || CareerOver())
        {
            return Array.Empty<TodoSnapshot>();
        }

        var items = new List<TodoSnapshot>();
        int racesLeft = RacesLeftThisSeason();
        bool running = State.Season is { Outcome: SeasonOutcome.InProgress };
        if (State.StaffOffer is StaffOffer offer && team.Staff.FirstOrDefault(member => member.Id == offer.StaffId) is Staff wanted)
        {
            items.Add(new TodoSnapshot(
                $"offer:{wanted.Id}", TodoPlace.StaffOffer, $"{offer.TeamName} want {wanted.Name}", StaffRules.Role(wanted.Role).Short,
                $"They offer {StaffRules.Short(offer.SalaryPerRace)} a race. Match it, or {wanted.Name} leaves after the next race.",
                1, wanted.Id));
        }

        foreach (Staff member in team.Staff.Where(member => AsksForDeal(member) && member.Id != State.StaffOffer?.StaffId))
        {
            items.Add(new TodoSnapshot(
                $"staff:{member.Id}", TodoPlace.Contracts, $"{member.Name}: contract ends", StaffRules.Role(member.Role).Short,
                $"{NegotiationRules.Races(member.RacesRemaining)} left. {member.Name} asks {StaffRules.Short(RenewalSalary(member, StaffRules.ContractRaces))} a race to stay. " +
                "No answer, and the seat is empty.",
                Math.Max(1, member.RacesRemaining), member.Id));
        }

        if (running && racesLeft <= MailRules.ContractReminderRaces && racesLeft > 0)
        {
            foreach ((Driver driver, int index) in team.Drivers.Select((driver, index) => (driver, index)))
            {
                DriverContract? contract = GetDriverContracts(team).FirstOrDefault(item => item.DriverId == driver.Id);
                if (contract is not { SeasonsRemaining: <= 1 } || DealFor(driver.Id) is not null || SeatTaken(index + 1) is not null)
                {
                    continue;
                }

                items.Add(new TodoSnapshot(
                    $"driver:{driver.Id}", TodoPlace.Contracts, $"{driver.Name}: contract ends", $"Car {index + 1}, asks {StaffRules.Short(ExtensionSalary(contract, driver))}",
                    $"{driver.Name}'s deal ends with the season. Agree a new one, or sign someone else for car {index + 1}. " +
                    $"After round {NextSeasonRules.YourDriversLeaveAfterRound} a rival may sign them.",
                    racesLeft, driver.Id));
            }
        }

        if (State.Interviews is InterviewRound round)
        {
            int questions = NextSeasonRules.Questions(StaffRules.RatingOf(team, StaffRules.HrRecruitment));
            (string Subject, string Body)? step = round.Step switch
            {
                InterviewStep.Interview when round.Candidates.Any(candidate => candidate.Asked.Count < questions) =>
                    ("Interviews are ready", $"Ask each driver up to {questions} questions before the next race. After it, the round moves on to the test day."),
                InterviewStep.TestDay when !round.Candidates.Any(candidate => candidate.TestBooked) =>
                    ("Book a test day", $"A test day costs {StaffRules.Short(NextSeasonRules.TestDayCost)} a driver and shows how good they could become."),
                InterviewStep.Offer => ("Make an offer", "The interviews are done. Offer one of them the seat before a rival does."),
                _ => null
            };
            if (step is not null)
            {
                items.Add(new TodoSnapshot(
                    "interviews", TodoPlace.Interviews, step.Value.Subject,
                    $"{round.Candidates.Count} driver{(round.Candidates.Count == 1 ? string.Empty : "s")} for next season",
                    step.Value.Body, round.Step == InterviewStep.Offer ? Math.Max(1, racesLeft) : 1));
            }
        }

        if (running && NextRaceIndex is int next)
        {
            string circuit = SeasonCalendar.Find(State.Season!.Calendar[next].Name).Name;
            Staff[] idle = team.Staff.Where(member => member.Role == StaffRules.RaceEngineer && member.Job == StaffJob.None).ToArray();
            if (idle.Length > 0 && State.Season.Calendar[next].Weekend?.PracticeDone != true)
            {
                items.Add(new TodoSnapshot(
                    "jobs", TodoPlace.Jobs,
                    idle.Length == 2 ? "Your race engineers have no job" : $"{idle[0].Name} has no job",
                    $"Before {circuit}",
                    $"An engineer can prepare the setup for {circuit} or coach the driver. They keep the job until you change it.",
                    1));
            }

            FittedPart[] worn = CarDevelopment.PartsOf(team).Where(part => part.Condition < CarDevelopment.WornThreshold).ToArray();
            if (worn.Length > 0)
            {
                items.Add(new TodoSnapshot(
                    "parts", TodoPlace.Parts,
                    worn.Length == 1 ? $"{CarDevelopment.PartName(worn[0].Part)} worn to {worn[0].Condition}%" : $"{worn.Length} worn parts",
                    "Chief Mechanic",
                    $"Worn parts cost reliability and may break: {MailRules.List(worn.Select(part => $"{MailRules.PartName(part.Part)} ({part.Condition}%)").ToArray())}.",
                    1));
            }
        }

        int run = RacesRun();
        return items
            .Where(item => !item.CanWait || State.Later?.Any(later =>
                later.Key == item.Key && later.Season == State.SeasonNumber && later.UntilRound > run) != true)
            .OrderBy(item => item.RacesLeft)
            .ToArray();
    }

    /// <summary>One email before a race with everything for it. A single thing is left to the to-do list.</summary>
    private void SendWeekendMail()
    {
        TodoSnapshot[] now = Todos().Where(item => item.RacesLeft <= 1).ToArray();
        if (now.Length < 2 || NextRaceIndex is not int next)
        {
            return;
        }

        const int Listed = 4;
        string circuit = SeasonCalendar.Find(State.Season!.Calendar[next].Name).Name;
        string body = $"{circuit} is next. Before practice I would look at:\n" +
            string.Join('\n', now.Take(Listed).Select((item, index) => $"{index + 1}. {item.Subject}")) +
            (now.Length > Listed ? $"\nand {now.Length - Listed} more" : string.Empty);
        SendMail(
            MailKind.Weekend,
            MailRules.Sender(State.PlayerTeam!, StaffRules.SportingDirector),
            $"Before {circuit}: {now.Length} things",
            body);
    }

    // ---- Screens ---------------------------------------------------------

    /// <summary>Every deal on the team and when it ends.</summary>
    public ContractBoardSnapshot GetContractBoard()
    {
        Team team = State.PlayerTeam ?? throw new InvalidOperationException("Create a team first.");
        int racesLeft = State.Season is { Outcome: not SeasonOutcome.InProgress } ? 0 : RacesLeftThisSeason();
        IReadOnlyList<DriverContract> contracts = GetDriverContracts(team);
        IEnumerable<DealSnapshot> drivers = team.Drivers.Select((driver, index) =>
        {
            DriverContract contract = contracts.FirstOrDefault(item => item.DriverId == driver.Id) ?? new DriverContract(driver.Id, 0, 1);
            string? note = DealFor(driver.Id) is NextSeasonDeal deal
                ? $"signed for {deal.TeamName}"
                : contract.SeasonsRemaining <= 1 && SeatTaken(index + 1) is NextSeasonDeal taken ? $"{taken.DriverName} takes the seat" : null;
            int ask = ExtensionSalary(contract, driver);
            return new DealSnapshot(
                driver.Id, driver.Name, "Driver", index + 1, true, driver.Pace, driver.Age, contract.SalaryPerRace,
                racesLeft + (contract.SeasonsRemaining - 1) * SeasonEngine.EventCount,
                DealEnd.Asks, ask > 0 && note is null && !CareerOver(), ask, 0, note);
        });
        IEnumerable<DealSnapshot> staff = team.Staff.Select(member => new DealSnapshot(
            member.Id, member.Name, member.Role, member.Seat, false, member.Rating, member.Age, member.SalaryPerRace,
            member.RacesRemaining, member.DealEnd, CanRenew(member) && State.StaffOffer?.StaffId != member.Id && !CareerOver(),
            RenewalSalary(member, StaffRules.ContractRaces), RenewalSalary(member, JobRules.LongRenewal),
            State.StaffOffer?.StaffId == member.Id ? $"{State.StaffOffer.TeamName} made an offer" : null));
        return new ContractBoardSnapshot(drivers.Concat(staff).ToArray(), racesLeft, SeasonEngine.EventCount, State.SeasonNumber);
    }

    /// <summary>How each of your drivers grows: the pace so far and a forecast to the end of the season after next.</summary>
    public IReadOnlyList<DriverGrowthSnapshot> GetDriverGrowth()
    {
        Team team = State.PlayerTeam ?? throw new InvalidOperationException("Create a team first.");
        int season = State.SeasonNumber;
        return team.Drivers.Select((driver, index) =>
        {
            Staff? engineer = StaffRules.Holder(team, StaffRules.RaceEngineer, index + 1);
            int rating = engineer?.Rating ?? StaffRules.VacantRating;
            double exact = DriverGrowthRules.Exact(driver);
            double guess = Guess(driver);
            GrowthStep Step(bool coached) => DriverGrowthRules.Step(driver.Age, exact, guess, rating, coached);
            PacePoint[] raced = (State.PaceLog ?? Array.Empty<PacePoint>()).Where(point => point.DriverId == driver.Id).ToArray();
            double Gained(int year, double end) =>
                raced.FirstOrDefault(point => point.Season == year) is PacePoint first ? Math.Round(end - first.Pace, 1) : 0;
            PacePoint? lastYear = raced.LastOrDefault(point => point.Season == season - 1);
            return new DriverGrowthSnapshot(
                driver.Id, driver.Name, index + 1, driver.Age, exact, driver.Potential,
                Gained(season, exact),
                lastYear is null ? null : Gained(season - 1, lastYear.Pace),
                engineer?.Name, rating, engineer?.Job ?? StaffJob.None,
                season + Math.Max(0, (GetDriverContracts(team).FirstOrDefault(item => item.DriverId == driver.Id)?.SeasonsRemaining ?? 1) - 1),
                GetDriverContracts(team).FirstOrDefault(item => item.DriverId == driver.Id)?.SalaryPerRace ?? 0,
                Step(engineer?.Job == StaffJob.Coach),
                Step(true).Coaching,
                DriverGrowthRules.Step(driver.Age, exact, guess, null, false).Total,
                raced,
                Forecast(driver, rating, engineer?.Job == StaffJob.Coach, season + 2));
        }).ToArray();
    }

    /// <summary>The best guess at a driver's limit from what the scouts say.</summary>
    private static double Guess(Driver driver) => (driver.Potential.Minimum + driver.Potential.Maximum) / 2d;

    /// <summary>The pace expected after each race from the next one to the end of <paramref name="lastSeason"/>, racing every round.</summary>
    private IReadOnlyList<PacePoint> Forecast(Driver driver, int engineerRating, bool coached, int lastSeason)
    {
        var points = new List<PacePoint>();
        (double pace, int age, double guess) = (DriverGrowthRules.Exact(driver), driver.Age, Guess(driver));
        for (int season = State.SeasonNumber; season <= lastSeason; season++)
        {
            for (int round = season == State.SeasonNumber ? RacesRun() + 1 : 1; round <= SeasonEngine.EventCount; round++)
            {
                pace += DriverGrowthRules.Step(age, pace, guess, engineerRating, coached).Total;
                points.Add(new PacePoint(driver.Id, season, round, Math.Round(pace, 2)));
            }

            age++;
        }

        return points;
    }

    /// <summary>The cars' engineers and everyone who can be given a job.</summary>
    public WorkBoardSnapshot GetWorkBoard()
    {
        Team team = State.PlayerTeam ?? throw new InvalidOperationException("Create a team first.");
        static int Percent(int rating) => (int)Math.Round(DriverGrowthRules.EngineerShare(rating) * 100);
        Team swapped = team with
        {
            Staff = team.Staff
                .Select(member => member.Role == StaffRules.RaceEngineer
                    ? member with { Seat = 3 - member.Seat, PartnerId = null, RacesTogether = 0 }
                    : member)
                .ToArray()
        };
        WorkCarSnapshot[] cars = new[] { 1, 2 }.Select(car =>
        {
            Driver? driver = team.Drivers.ElementAtOrDefault(car - 1);
            Staff? engineer = StaffRules.Holder(team, StaffRules.RaceEngineer, car);
            int together = JobRules.RacesTogether(team, car);
            int bonus = StaffRules.PaceBonus(team, car);
            return new WorkCarSnapshot(
                car, driver?.Name, driver?.Age ?? 0, driver?.Pace ?? 0,
                driver is null ? 0 : driver.Potential.Maximum - driver.Pace,
                engineer?.Name, engineer?.Rating ?? StaffRules.VacantRating,
                bonus - JobRules.TogetherBonus(together), together, JobRules.TogetherBonus(together),
                Percent(StaffRules.RatingOf(team, StaffRules.RaceEngineer, car)),
                (driver?.Pace ?? 0) + bonus,
                (driver?.Pace ?? 0) + StaffRules.PaceBonus(swapped, car),
                Percent(StaffRules.RatingOf(swapped, StaffRules.RaceEngineer, car)));
        }).ToArray();
        string? target = State.ScoutTarget is Guid id && FindDriver(id) is var (scouted, _) ? scouted.Name : null;
        string next = NextCircuit()?.Name ?? "the next circuit";
        WorkJobSnapshot[] jobs = team.Staff
            .Where(member => JobRules.JobsFor(member.Role).Count > 0)
            .Select(member =>
            {
                WorkCarSnapshot? car = cars.FirstOrDefault(item => item.Car == member.Seat);
                StaffJob suggested = member.Role == StaffRules.RaceEngineer
                    ? car is { DriverAge: > 0 and < 28, Room: >= 3 } ? StaffJob.Coach : StaffJob.Setup
                    : State.Interviews is not null ? StaffJob.Interviews : State.ScoutTarget is not null ? StaffJob.Scout : StaffJob.Contracts;
                return new WorkJobSnapshot(
                    member.Id, member.Name, member.Role, member.Seat, member.Job, suggested, member.JobBusy,
                    member.Job switch
                    {
                        StaffJob.Setup => $"Car {member.Seat} starts practice at {next} with {JobRules.PreparedSetup}% of the setup done: +1 pace",
                        StaffJob.Coach => $"{car?.DriverName ?? "The driver"} grows a quarter faster",
                        StaffJob.Rest => "Nothing to gain or lose today",
                        StaffJob.Interviews => State.Interviews is null ? "No interviews: start a round on the Driver market" : "The interview round moves on a step after the race",
                        StaffJob.Scout => target is null ? "Nobody to watch: pick a driver on the Driver market" : $"The range for {target} closes in by {JobRules.ScoutedPoints}",
                        StaffJob.Contracts => $"{JobRules.ContractDiscount * 100:0}% off what people ask to renew",
                        _ => "No job yet"
                    },
                    JobRules.JobsFor(member.Role));
            })
            .ToArray();
        return new WorkBoardSnapshot(cars, jobs, NextCircuit()?.Name, target);
    }
}
