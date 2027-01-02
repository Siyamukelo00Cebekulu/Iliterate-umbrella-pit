using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;

namespace PaddockMaster.Cli.Screens;

/// <summary>What the people screens open that lives elsewhere in the game.</summary>
/// <param name="Driver">Contract options for the driver in a seat (0 or 1).</param>
/// <param name="StaffRole">The staff market for a role and seat.</param>
/// <param name="AnswerOffer">A rival's offer for one of the staff.</param>
/// <param name="Parts">Car and parts.</param>
/// <param name="SignFree">Talks with a free driver for a seat that is empty now; true when they sign.</param>
/// <param name="Read">Marks an email as read.</param>
public sealed record PeopleLinks(
    Action<int> Driver,
    Action<string, int> StaffRole,
    Action AnswerOffer,
    Action Parts,
    Func<DriverMarketSnapshot, bool> SignFree,
    Action<int> Read);

/// <summary>
/// The screens about people: the inbox with its to-do list, contracts, driver
/// growth, the driver market, interviews and who works where. Each one turns
/// keys into commands; the renderers draw them.
/// </summary>
public sealed class PeopleScreens
{
    private readonly GameSession _session;
    private readonly ManagementScreen _screen;
    private readonly Theme _theme;
    private readonly PeopleLinks _links;
    private readonly HashSet<Guid> _picked = new();

    public PeopleScreens(GameSession session, ManagementScreen screen, Theme theme, PeopleLinks links)
    {
        _session = session;
        _screen = screen;
        _theme = theme;
        _links = links;
    }

    private static bool Sideways(ConsoleKeyInfo key) => key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.Tab;

    private static int Way(ConsoleKeyInfo key) =>
        key.Key == ConsoleKey.LeftArrow || (key.Key == ConsoleKey.Tab && key.Modifiers.HasFlag(ConsoleModifiers.Shift)) ? -1 : 1;

    private static char Letter(ConsoleKeyInfo key) => char.ToUpperInvariant(key.KeyChar);

    private bool Report(CommandResult result, string success)
    {
        _screen.SetStatus(result.Succeeded ? success : result.Error ?? "That did not work.", result.Succeeded ? StatusKind.Good : StatusKind.Warning);
        return result.Succeeded;
    }

    // ---- The inbox -------------------------------------------------------

    /// <summary>An email counts as read once it is on screen. ENTER answers it, or opens the screen it is about.</summary>
    public void Inbox(InboxFolder folder = InboxFolder.All)
    {
        var renderer = new InboxRenderer(_theme);
        int selected = folder == InboxFolder.All ? InboxRenderer.Initial(_session.GetSnapshot()) : 0;
        while (true)
        {
            InboxFolder current = folder;
            var picked = _screen.Browse(
                InboxRenderer.MenuLabel,
                InboxRenderer.Count(_session.GetSnapshot(), current),
                selected,
                (index, width) => renderer.Body(_session.GetSnapshot(), index, width, _screen.BodyRows, current),
                current == InboxFolder.ToDo ? InboxRenderer.TodoHints : InboxRenderer.Hints,
                key => Sideways(key) || (current == InboxFolder.ToDo && Letter(key) == 'L'),
                index => InboxRenderer.Advice(_session.GetSnapshot(), index, current),
                index => MarkRead(current, index));
            if (picked is not var (key, row))
            {
                return;
            }

            selected = row;
            if (Sideways(key))
            {
                folder = InboxRenderer.Step(current, Way(key));
                selected = 0;
                continue;
            }

            GameSnapshot snapshot = _session.GetSnapshot();
            if (current == InboxFolder.ToDo)
            {
                if (InboxRenderer.Todos(snapshot).ElementAtOrDefault(row) is not TodoSnapshot todo)
                {
                    continue;
                }

                if (Letter(key) == 'L')
                {
                    Report(_session.Execute(new PutOffTodoCommand(todo.Key)), $"Put off until after the next race: {todo.Subject}.");
                }
                else
                {
                    Open(todo);
                }
            }
            else if (InboxRenderer.Mails(snapshot, current).ElementAtOrDefault(row) is MailSnapshot mail)
            {
                if (mail is { NeedsReply: false, Kind: MailKind.Weekend })
                {
                    folder = InboxFolder.ToDo;
                    selected = 0;
                }
                else
                {
                    Open(snapshot, mail);
                }
            }
        }
    }

    private void MarkRead(InboxFolder folder, int index)
    {
        if (folder != InboxFolder.ToDo && InboxRenderer.Mails(_session.GetSnapshot(), folder).ElementAtOrDefault(index) is { Read: false } mail)
        {
            _links.Read(mail.Id);
        }
    }

    private void Open(TodoSnapshot todo)
    {
        switch (todo.Place)
        {
            case TodoPlace.StaffOffer:
                _links.AnswerOffer();
                break;
            case TodoPlace.Contracts:
                Contracts(todo.PersonId);
                break;
            case TodoPlace.Interviews:
                Interviews();
                break;
            case TodoPlace.Jobs:
                Work();
                break;
            case TodoPlace.Parts:
                _links.Parts();
                break;
            default:
                Market(MarketTab.NextSeason);
                break;
        }
    }

    private void Open(GameSnapshot snapshot, MailSnapshot mail)
    {
        switch (mail.Kind)
        {
            case MailKind.Driver or MailKind.Contract when mail.NeedsReply:
                Contracts(mail.PersonId);
                break;
            case MailKind.Growth:
                Growth();
                break;
            case MailKind.Market when snapshot.Season is not null:
                if (_session.GetInterviews() is null)
                {
                    Market(MarketTab.NextSeason);
                }
                else
                {
                    Interviews();
                }

                break;
            case MailKind.Staff when mail.NeedsReply:
                _links.AnswerOffer();
                break;
            default:
                _screen.SetStatus("Nothing to answer in this email.");
                break;
        }
    }

    // ---- Contracts -------------------------------------------------------

    public void Contracts(Guid? person = null)
    {
        var renderer = new ContractsRenderer(_theme);
        int selected = Math.Max(0, _session.GetContractBoard().Deals.ToList().FindIndex(deal => deal.PersonId == person));
        while (true)
        {
            var picked = _screen.Browse(
                ContractsRenderer.MenuLabel,
                _session.GetContractBoard().Deals.Count,
                selected,
                (index, width) => renderer.Body(_session.GetSnapshot(), _session.GetContractBoard(), index, width, _screen.BodyRows),
                ContractsRenderer.Hints,
                key => Letter(key) is 'A' or 'M',
                index => ContractsRenderer.Advice(_session.GetContractBoard(), index));
            if (picked is not var (key, row))
            {
                return;
            }

            selected = row;
            if (_session.GetContractBoard().Deals.ElementAtOrDefault(row) is not DealSnapshot deal)
            {
                continue;
            }

            switch (Letter(key))
            {
                case 'M' when deal.IsDriver:
                    Market(MarketTab.NextSeason);
                    break;
                case 'M':
                    _links.StaffRole(deal.Role, deal.Seat);
                    break;
                case 'A' when deal.IsDriver:
                    _screen.SetStatus("Drivers always ask you: a driver's deal never renews by itself.");
                    break;
                case 'A':
                    SetEnd(deal, deal.AtTheEnd == DealEnd.Renews ? DealEnd.Asks : DealEnd.Renews);
                    break;
                default:
                    Talk(deal);
                    break;
            }
        }
    }

    private void SetEnd(DealSnapshot deal, DealEnd end) => Report(
        _session.Execute(new SetDealEndCommand(deal.PersonId, end)),
        end switch
        {
            DealEnd.Renews => $"{deal.Name}'s deal renews by itself.",
            DealEnd.Asks => $"{deal.Name} will ask you, and leaves if you do not answer.",
            _ => $"{deal.Name} leaves when the deal ends."
        });

    private void Talk(DealSnapshot deal)
    {
        if (deal.IsDriver)
        {
            if (deal.Note is string note)
            {
                _screen.SetStatus($"{deal.Name}: {note}.", StatusKind.Warning);
                return;
            }

            _links.Driver(deal.Seat - 1);
            return;
        }

        if (_session.GetSnapshot().StaffOffer?.StaffId == deal.PersonId)
        {
            _links.AnswerOffer();
            return;
        }

        var options = new List<(string Label, Action Run)>();
        void Renew(int races, int salary) => options.Add((
            $"Renew for {races} races at {PeopleLayout.Money(salary)} a race",
            () => Report(
                _session.Execute(new RenewStaffCommand(deal.PersonId, races)),
                $"{deal.Name} signs for {races} more races at {PeopleLayout.Money(salary)} a race.")));
        if (deal.CanTalk)
        {
            Renew(StaffRules.ContractRaces, deal.Renewal);
            Renew(JobRules.LongRenewal, deal.LongRenewal);
        }

        void End(DealEnd end, string label)
        {
            if (deal.AtTheEnd != end)
            {
                options.Add((label, () => SetEnd(deal, end)));
            }
        }

        End(DealEnd.Renews, "Let the deal renew by itself");
        End(DealEnd.Asks, "Ask me before it ends");
        End(DealEnd.Leaves, "Let them go when it ends");
        options.Add(("See who else there is", () => _links.StaffRole(deal.Role, deal.Seat)));
        options.Add(("Back", () => { }));
        int? answer = _screen.Choose(
            $"{deal.Name}, {StaffRenderer.SeatLabel(deal.Role, deal.Seat).ToLowerInvariant()}",
            options.Select(option => option.Label).ToArray(),
            detail: $"Rating {deal.Rating}, {PeopleLayout.Races(deal.RacesLeft)} left at {PeopleLayout.Money(deal.SalaryPerRace)} a race." +
                (deal.CanTalk ? string.Empty : $" Talks about a new deal with {JobRules.RenewalRaces} races left."));
        if (answer is int chosen)
        {
            options[chosen].Run();
        }
    }

    // ---- Driver growth ---------------------------------------------------

    public void Growth(int driver = 0)
    {
        var renderer = new DriverGrowthRenderer(_theme);
        while (true)
        {
            IReadOnlyList<DriverGrowthSnapshot> drivers = _session.GetDriverGrowth();
            int current = Math.Clamp(driver, 0, Math.Max(0, drivers.Count - 1));
            var picked = _screen.Browse(
                DriverGrowthRenderer.MenuLabel,
                0,
                0,
                (_, width) => renderer.Body(drivers, current, _session.State.SeasonNumber, width, _screen.BodyRows),
                DriverGrowthRenderer.Hints,
                key => Sideways(key) || Letter(key) is 'J' or 'C',
                _ => DriverGrowthRenderer.Advice(drivers, current));
            if (picked is not var (key, _))
            {
                return;
            }

            if (Sideways(key) && drivers.Count > 0)
            {
                driver = (current + Way(key) + drivers.Count) % drivers.Count;
            }
            else if (Letter(key) == 'J')
            {
                Work(current);
            }
            else if (Letter(key) == 'C')
            {
                Contracts(drivers.ElementAtOrDefault(current)?.Id);
            }
        }
    }

    // ---- The driver market -----------------------------------------------

    /// <summary>Next season's drivers once they may sign, unless a seat is empty today.</summary>
    public void Market()
    {
        bool full = DriverMarketRenderer.SeatsFull(_session.GetSnapshot());
        Market(full && _session.GetNextSeasonMarket().Closed is null ? MarketTab.NextSeason : MarketTab.FreeNow);
    }

    public void Market(MarketTab tab)
    {
        var selected = new Dictionary<MarketTab, int>();
        while (true)
        {
            MarketTab current = tab;
            (ConsoleKeyInfo Key, int Selected)? picked = current == MarketTab.FreeNow
                ? BrowseFree(selected.GetValueOrDefault(current))
                : BrowseNext(current, selected.GetValueOrDefault(current));
            if (picked is not var (key, row))
            {
                return;
            }

            selected[current] = row;
            if (Sideways(key))
            {
                tab = NextSeasonRenderer.Step(current, Way(key));
            }
            else if (current != MarketTab.FreeNow)
            {
                NextSeasonKey(current, key, row);
            }
            else if (SignNow(row))
            {
                return;
            }
        }
    }

    private (ConsoleKeyInfo, int)? BrowseFree(int selected)
    {
        var renderer = new DriverMarketRenderer(_theme);
        return _screen.Browse(
            "Driver market",
            DriverMarketRenderer.Drivers(_session.GetSnapshot()).Count,
            selected,
            (index, width) => renderer.Body(_session.GetSnapshot(), index, width, _screen.BodyRows - 1)
                .Prepend(NextSeasonRenderer.TabStrip(_theme, MarketTab.FreeNow, width)).ToArray(),
            DriverMarketRenderer.Hints,
            Sideways,
            _ => DriverMarketRenderer.Advice(_session.GetSnapshot()));
    }

    private (ConsoleKeyInfo, int)? BrowseNext(MarketTab tab, int selected)
    {
        var renderer = new NextSeasonRenderer(_theme);
        return _screen.Browse(
            "Driver market",
            NextSeasonRenderer.Drivers(_session.GetNextSeasonMarket(), tab).Count,
            selected,
            (index, width) => renderer.Body(
                _session.GetNextSeasonMarket(), _session.GetContractBoard(), tab, index, _picked, width, _screen.BodyRows),
            _screen.IsNarrow ? NextSeasonRenderer.ShortHints : NextSeasonRenderer.Hints,
            key => Sideways(key) || key.Key == ConsoleKey.Spacebar || Letter(key) is ' ' or 'I' or 'S' or 'C',
            index => NextSeasonRenderer.Advice(_session.GetNextSeasonMarket(), tab, index));
    }

    /// <summary>Talks for a seat that is empty today. True when both seats are filled and the market can close.</summary>
    private bool SignNow(int row)
    {
        GameSnapshot snapshot = _session.GetSnapshot();
        if (DriverMarketRenderer.Drivers(snapshot).ElementAtOrDefault(row) is not DriverMarketSnapshot driver)
        {
            return false;
        }

        if (DriverMarketRenderer.SeatsFull(snapshot))
        {
            _screen.SetStatus("Your seats are full: release a driver first, or sign for next season (LEFT).", StatusKind.Warning);
            return false;
        }

        if (snapshot.MaximumContractSeasons <= 0)
        {
            _screen.SetStatus("The season is over: set up the next season before signing drivers.", StatusKind.Warning);
            return false;
        }

        // With a seat still empty, the market stays open for the second driver.
        return _links.SignFree(driver) && DriverMarketRenderer.SeatsFull(_session.GetSnapshot());
    }

    private void NextSeasonKey(MarketTab tab, ConsoleKeyInfo key, int row)
    {
        if (Letter(key) == 'I')
        {
            StartInterviews();
            return;
        }

        if (Letter(key) == 'C')
        {
            ContractBoardSnapshot board = _session.GetContractBoard();
            Contracts(board.Deals.FirstOrDefault(deal => deal.IsDriver && deal.RacesLeft <= board.RacesThisSeason)?.PersonId);
            return;
        }

        if (NextSeasonRenderer.Drivers(_session.GetNextSeasonMarket(), tab).ElementAtOrDefault(row) is not NextSeasonDriverSnapshot driver)
        {
            return;
        }

        if (key.Key == ConsoleKey.Spacebar || key.KeyChar == ' ')
        {
            Pick(driver);
        }
        else if (Letter(key) == 'S')
        {
            Scout(driver);
        }
        else
        {
            OfferNextSeason(driver.Id);
        }
    }

    private void Pick(NextSeasonDriverSnapshot driver)
    {
        if (_session.GetInterviews() is not null)
        {
            _screen.SetStatus(driver.Interviewing
                ? $"{driver.Name} is in your interviews. I opens them."
                : "An interview round is already running. I opens it.");
        }
        else if (_picked.Remove(driver.Id))
        {
            _screen.SetStatus($"{driver.Name} is off the interview list.");
        }
        else if (driver.SignedFor is string team)
        {
            _screen.SetStatus($"{driver.Name} has signed for {team}.", StatusKind.Warning);
        }
        else if (_picked.Count >= NextSeasonRules.MaximumCandidates)
        {
            _screen.SetStatus($"Three drivers are enough for a round. SPACE on one of them takes them off.", StatusKind.Warning);
        }
        else
        {
            _picked.Add(driver.Id);
            string count = $"{driver.Name} is on the interview list ({_picked.Count} of {NextSeasonRules.MaximumCandidates})";
            if (driver.WontJoin is string reason)
            {
                _screen.SetStatus($"{count}, but {reason}: move up the table or they will not sign.", StatusKind.Warning);
            }
            else
            {
                _screen.SetStatus($"{count}. I starts the round.", StatusKind.Good);
            }
        }
    }

    private void Scout(NextSeasonDriverSnapshot driver)
    {
        if (_session.GetWorkBoard().Jobs.FirstOrDefault(job => job.Jobs.Contains(StaffJob.Scout)) is not WorkJobSnapshot hr)
        {
            _screen.SetStatus("Scouting needs an HR manager: hire one on the Staff market.", StatusKind.Warning);
            return;
        }

        if (hr.Job == StaffJob.Interviews && _session.GetInterviews() is not null &&
            _screen.Choose(
                $"Scout {driver.Name}?",
                new[] { "Scout, and let the interviews wait", "Keep the interviews going" },
                detail: $"{hr.Name} runs the interviews and can only do one job before each race.") != 0)
        {
            return;
        }

        Report(
            _session.Execute(new SetStaffJobCommand(hr.StaffId, StaffJob.Scout, driver.Id)),
            $"{hr.Name} scouts {driver.Name}: the range closes in by {JobRules.ScoutedPoints} after each race.");
    }

    private void StartInterviews()
    {
        if (_session.GetInterviews() is not null)
        {
            Interviews();
            return;
        }

        NextSeasonSnapshot market = _session.GetNextSeasonMarket();
        if (market.InterviewsClosed is string closed)
        {
            _screen.SetStatus(closed, StatusKind.Warning);
            return;
        }

        NextSeasonDriverSnapshot[] drivers = market.Drivers.Where(driver => _picked.Contains(driver.Id) && driver.SignedFor is null).ToArray();
        if (drivers.Length == 0)
        {
            _screen.SetStatus("Mark one to three drivers with SPACE first, then I starts their interviews.");
            return;
        }

        int? answer = _screen.Choose(
            "Start an interview round?",
            new[] { $"Start for {PeopleLayout.Money(NextSeasonRules.RoundCost)}", "Not yet" },
            detail: $"{string.Join(", ", drivers.Select(driver => driver.Name))}. HR calls them now, and each race moves the round on a step: " +
                "questions, a test day, then the offer. Other teams keep signing drivers in the meantime.");
        if (answer == 0 && Report(
            _session.Execute(new StartInterviewsCommand(drivers.Select(driver => driver.Id).ToArray())),
            "The round has started: HR is calling them."))
        {
            _picked.Clear();
            Interviews();
        }
    }

    /// <summary>A deal from next season: the car, the seasons, then pay until they agree or walk out.</summary>
    private void OfferNextSeason(Guid id)
    {
        NextSeasonSnapshot market = _session.GetNextSeasonMarket();
        if (market.Drivers.FirstOrDefault(item => item.Id == id) is not NextSeasonDriverSnapshot driver)
        {
            _screen.SetStatus("That driver is not free next season.", StatusKind.Warning);
            return;
        }

        string? no = market.Closed ?? driver.ClosedMessage ??
            (driver.SignedFor is string team ? $"{driver.Name} has signed for {team}." : driver.WontJoin is string reason ? $"{driver.Name} {reason}." : null);
        NextSeatSnapshot[] open = market.Seats.Where(seat => seat.DriverName is null).ToArray();
        if (no is null && open.Length == 0)
        {
            no = "Both your seats are taken for next season.";
        }

        if (no is not null)
        {
            _screen.SetStatus(no, StatusKind.Warning);
            return;
        }

        string title = $"Offer {driver.Name} a deal";
        string promise = driver.WantsFirstSeat switch
        {
            true => $"{driver.Name} wants car 1, and leaves after a season in car 2.",
            false => $"{driver.Name} is happy in either car.",
            _ => $"Nobody has asked {driver.Name} which car they want."
        };
        int seat = open[0].Car;
        int? which = _screen.Choose(
            $"Which car for {driver.Name}?",
            open.Select(item => $"Car {item.Car}" + (item.Leaving is string leaving ? $": in place of {leaving}" : ": open")).Append("Not now").ToArray(),
            detail: $"From season {market.Season}. {promise}");
        if (which is not int chosen || chosen >= open.Length)
        {
            return;
        }

        seat = open[chosen].Car;
        int longest = driver.LongestDeal > 0 ? driver.LongestDeal : CareerRules.MaxContractSeasons;
        if (_screen.AskNumber(
            title,
            $"Contract length, in seasons (from season {market.Season}):",
            1,
            longest,
            1,
            $"Pace {driver.Pace}, could be {PeopleLayout.Range(driver.Potential)}.") is not int seasons)
        {
            return;
        }

        string reply = driver.LowestPay is int lowest ? $"They said {PeopleLayout.Money(lowest)} is the least they take." : string.Empty;
        while (_session.GetNextSeasonMarket().Drivers.FirstOrDefault(item => item.Id == id) is NextSeasonDriverSnapshot current)
        {
            if (_screen.AskNumber(
                title,
                "Salary per race:",
                1,
                1_000_000_000,
                current.AskingSalary,
                $"{reply} {TalksText.OfferDetail(current.AskingSalary, current.OffersLeft)}".Trim()) is not int salary)
            {
                return;
            }

            CommandResult result = _session.Execute(new SignNextSeasonDriverCommand(id, seat, salary, seasons));
            if (result.Events.OfType<ContractOfferRefusedEvent>().FirstOrDefault() is ContractOfferRefusedEvent refused)
            {
                if (refused.WalkedOut)
                {
                    _screen.SetStatus(TalksText.WalkedOut(driver.Name), StatusKind.Warning);
                    return;
                }

                reply = TalksText.Countered(refused);
                continue;
            }

            Report(result, $"{driver.Name} signs for car {seat} from season {market.Season}: {PeopleLayout.Money(salary)} a race for {CareerRules.Seasons(seasons)}.");
            return;
        }
    }

    // ---- Interviews ------------------------------------------------------

    public void Interviews()
    {
        var renderer = new InterviewsRenderer(_theme);
        int candidate = 0;
        int question = 0;
        while (_session.GetInterviews() is InterviewsSnapshot round)
        {
            int current = Math.Clamp(candidate, 0, round.Candidates.Count - 1);
            var picked = _screen.Browse(
                InterviewsRenderer.MenuLabel,
                InterviewsRenderer.Questions.Count,
                question,
                (index, width) => renderer.Body(_session.GetSnapshot(), round, current, index, width, _screen.BodyRows),
                _screen.IsNarrow ? InterviewsRenderer.ShortHints : InterviewsRenderer.Hints,
                key => Sideways(key) || Letter(key) is 'T' or 'X' or 'O' or 'J',
                _ => InterviewsRenderer.Advice(round, current));
            if (picked is not var (key, row))
            {
                return;
            }

            question = row;
            candidate = current;
            NextSeasonDriverSnapshot driver = round.Candidates[current].Driver;
            switch (Letter(key))
            {
                case 'T':
                    BookTest(driver);
                    break;
                case 'O':
                    OfferNextSeason(driver.Id);
                    break;
                case 'J':
                    Work(2);
                    break;
                case 'X':
                    if (_screen.Choose(
                        $"Drop {driver.Name}?",
                        new[] { "Drop them from the interviews", "Keep them" },
                        detail: "You can still make them an offer on the Driver market. What they told you is forgotten.") == 0)
                    {
                        Report(_session.Execute(new DropInterviewCommand(driver.Id)), $"{driver.Name} is out of the interviews.");
                    }

                    break;
                default:
                    if (Sideways(key))
                    {
                        candidate = (current + Way(key) + round.Candidates.Count) % round.Candidates.Count;
                    }
                    else if (round.Step == InterviewStep.TestDay)
                    {
                        BookTest(driver);
                    }
                    else if (round.Step == InterviewStep.Offer)
                    {
                        OfferNextSeason(driver.Id);
                    }
                    else
                    {
                        Ask(driver, InterviewsRenderer.Questions[row].Question);
                    }

                    break;
            }
        }

        if (_screen.Status is null)
        {
            _screen.SetStatus("No interviews are running. Pick drivers on the Driver market with SPACE, then press I.");
        }
    }

    private void Ask(NextSeasonDriverSnapshot driver, InterviewQuestion question)
    {
        CommandResult result = _session.Execute(new AskInterviewQuestionCommand(driver.Id, question));
        string answer = _session.GetInterviews()?.Candidates.FirstOrDefault(item => item.Driver.Id == driver.Id)?
            .Answers.FirstOrDefault(item => item.Question == question)?.Text ?? string.Empty;
        Report(result, $"{driver.Name}: {answer}.");
    }

    private void BookTest(NextSeasonDriverSnapshot driver) => Report(
        _session.Execute(new BookTestDayCommand(driver.Id)),
        $"Test day booked for {driver.Name}: {PeopleLayout.Money(NextSeasonRules.TestDayCost)}. You know more after the next race.");

    // ---- Who works where -------------------------------------------------

    public void Work(int selected = 0)
    {
        var renderer = new WorkRenderer(_theme);
        while (true)
        {
            WorkBoardSnapshot board = _session.GetWorkBoard();
            var picked = _screen.Browse(
                WorkRenderer.MenuLabel,
                board.Jobs.Count,
                selected,
                (index, width) => renderer.Body(_session.GetSnapshot(), board, index, width, _screen.BodyRows),
                _screen.IsNarrow ? WorkRenderer.ShortHints : WorkRenderer.Hints,
                key => Sideways(key) || Letter(key) == 'X',
                index => WorkRenderer.Advice(board, index));
            if (picked is not var (key, row))
            {
                return;
            }

            selected = row;
            if (Letter(key) == 'X')
            {
                if (_screen.Choose(
                    "Swap the race engineers?",
                    new[] { "Swap them", "Leave them where they are" },
                    detail: "Each engineer takes their job with them and starts again on knowing the driver.") == 0)
                {
                    Report(_session.Execute(new SwapRaceEngineersCommand()), "The race engineers have changed cars.");
                }

                continue;
            }

            if (board.Jobs.ElementAtOrDefault(row) is WorkJobSnapshot person)
            {
                Give(person, Sideways(key) ? Way(key) : null);
            }
        }
    }

    /// <summary>The suggested job, or the next one that way that can be done today.</summary>
    private void Give(WorkJobSnapshot person, int? way)
    {
        string? error = null;
        int at = person.Jobs.ToList().IndexOf(person.Job);
        IEnumerable<StaffJob> tries = way is not int step
            ? new[] { person.Suggested }
            : Enumerable.Range(1, person.Jobs.Count).Select(more =>
                person.Jobs[((at < 0 && step < 0 ? 0 : at) + step * more + person.Jobs.Count * 2) % person.Jobs.Count]);
        foreach (StaffJob job in tries)
        {
            if (job == person.Job)
            {
                break;
            }

            CommandResult result = _session.Execute(new SetStaffJobCommand(person.StaffId, job));
            if (result.Succeeded)
            {
                _screen.SetStatus(error ?? $"{person.Name}: {_session.GetWorkBoard().Jobs.First(item => item.StaffId == person.StaffId).Worth}.",
                    error is null ? StatusKind.Good : StatusKind.Warning);
                return;
            }

            error ??= result.Error;
        }

        _screen.SetStatus(error ?? $"{person.Name} already has that job.", error is null ? StatusKind.Info : StatusKind.Warning);
    }
}
