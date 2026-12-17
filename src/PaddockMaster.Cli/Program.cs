using System.Reflection;
using PaddockMaster.Cli;
using PaddockMaster.Cli.Help;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commentary;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;

PitWallDisplayOptions displayOptions = PitWallDisplayOptions.Parse(args);
if (displayOptions.NoColor)
{
    AnsiConsole.Console = displayOptions.CreateConsole();
}

string contentPath = Path.Combine(AppContext.BaseDirectory, "content", "name-pools.json");
NamePools pools = ContentLoader.LoadNamePools(contentPath);
HelpContent helpContent = HelpContent.Load(HelpContent.DefaultPath);
var saveSlots = new SaveSlotStore(SaveSlotStore.DefaultDirectory);
var titleScreen = new TitleScreen(
    AnsiConsole.Console,
    new ConsoleKeyReader(),
    GetVersion(),
    animate: !Console.IsOutputRedirected);

while (true)
{
    if (!Console.IsOutputRedirected)
    {
        Console.Clear();
    }

    TitleSelection selection = titleScreen.Run(saveSlots.List(), saveSlots.Exists);
    GameSession session;
    string slotName;
    switch (selection)
    {
        case ExitSelection:
            return 0;
        case NewGameSelection newGame:
        {
            // The seed only makes a career repeatable; players never need to pick it.
            session = GameSession.Create(Random.Shared.Next(1, int.MaxValue), pools);
            CommandResult created = session.Execute(new CreateTeamCommand(newGame.TeamName));
            if (!created.Succeeded)
            {
                AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(created.Error ?? "Unable to create team.")}");
                _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Back to title?");
                continue;
            }

            slotName = newGame.TeamName;
            saveSlots.Save(slotName, session.State);
            break;
        }
        case ContinueSelection { Slot: var slot }:
            session = saveSlots.Load(slot.Name, pools);
            slotName = slot.Name;
            break;
        case LoadSelection { Slot: var slot }:
            session = saveSlots.Load(slot.Name, pools);
            slotName = slot.Name;
            break;
        default:
            throw new InvalidOperationException($"Unknown title selection {selection}.");
    }

    await RunCareerAsync(session, slotName);
}

static string GetVersion()
{
    string version = typeof(TitleScreen).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
        .InformationalVersion ?? "0.0.0";
    int metadata = version.IndexOf('+');
    return metadata < 0 ? version : version[..metadata];
}

async Task RunCareerAsync(GameSession session, string slotName)
{
    string lastSaved = GameStore.Serialize(session.State);
    Theme theme = displayOptions.CreateTheme();
    var screen = new ManagementScreen(
        AnsiConsole.Console,
        new ConsoleKeyReader(),
        theme,
        session.GetSnapshot,
        animate: !Console.IsOutputRedirected);
    if (!Console.IsOutputRedirected && !Console.IsInputRedirected)
    {
        Console.Clear();
        BootSequence.Play(
            AnsiConsole.Console,
            session.GetSnapshot(),
            theme,
            () =>
            {
                if (!Console.KeyAvailable)
                {
                    return false;
                }

                Console.ReadKey(intercept: true);
                return true;
            },
            Thread.Sleep);
        Console.Clear();
    }

    void SaveCareer()
    {
        saveSlots.Save(slotName, session.State);
        lastSaved = GameStore.Serialize(session.State);
    }

    void Report(CommandResult result, string success, string failure)
    {
        if (result.Succeeded)
        {
            screen.SetStatus(success, StatusKind.Good);
        }
        else
        {
            screen.SetStatus(result.Error ?? failure, StatusKind.Warning);
        }
    }

    int? ChooseRaceSpeed()
    {
        int? picked = screen.Choose(
            "Race speed",
            new[]
            {
                "1x   a lap every 30 seconds",
                "2x   a lap every 15 seconds",
                "4x   a lap every 7.5 seconds",
                "8x   a lap every 3.75 seconds"
            },
            detail: "You can change it during the race with `speed 1|2|4|8`.");
        return picked is int index ? 1 << index : null;
    }

    while (true)
    {
        List<MenuItem> items = HomeMenu.Build(session);
        if (Console.IsInputRedirected)
        {
            screen.RenderStatic(items);
            return;
        }

        string choice = screen.Home(items);
        switch (choice)
        {
            case "Drivers":
                TeamView(TeamTab.Drivers);
                break;
            case "Driver market":
                DriverMarket();
                break;
            case "Staff":
                StaffScreen();
                break;
            case "Staff market":
                StaffMarket();
                break;
            case "Standings":
                TeamView(TeamTab.Standings);
                break;
            case "Finances":
                TeamView(TeamTab.Finances);
                break;
            case "Facilities":
            case "Upgrade facility":
                TeamView(TeamTab.Facilities);
                break;
            case "View":
                TeamView();
                break;
            case "Calendar":
            case "Season calendar":
                if (session.GetSnapshot().Team is null)
                {
                    screen.ShowSection(DashboardSection.Calendar);
                }
                else
                {
                    TeamView(TeamTab.Calendar);
                }

                break;
            case "Help":
                HelpBrowser.Run(AnsiConsole.Console, new ConsoleKeyReader(), helpContent, theme);
                break;
            case "Save game":
            case "Save team":
                SaveCareer();
                screen.SetStatus($"Saved to slot \"{slotName}\".", StatusKind.Good);
                break;
            case "Exit":
            {
                if (GameStore.Serialize(session.State) != lastSaved)
                {
                    int? answer = screen.Choose(
                        "Save before quitting?",
                        new[] { "Save and quit", "Quit without saving", "Cancel" });
                    if (answer is null or 2)
                    {
                        break;
                    }

                    if (answer == 0)
                    {
                        SaveCareer();
                    }
                }

                return;
            }
            case "Advance to Management":
            case "Back to factory":
            case "Return to Management":
                Report(
                    session.Execute(new AdvancePhaseCommand(GamePhase.Management)),
                    "Back at the factory: management phase.",
                    "Unable to return to management.");
                break;
            case "Continue race weekend":
                Report(
                    session.Execute(new AdvancePhaseCommand(GamePhase.RaceWeekend)),
                    "Race weekend: run practice, then the race.",
                    "Unable to return to the race weekend.");
                break;
            case "Continue between-races":
                Report(
                    session.Execute(new AdvancePhaseCommand(GamePhase.BetweenRaces)),
                    "Between races.",
                    "Unable to go to between races.");
                break;
            case "Apply recurring costs":
                Report(
                    session.Execute(new ApplyRecurringCostsCommand()),
                    "Recurring costs paid.",
                    "Unable to apply costs.");
                break;
            case "Process sponsor payments":
                Report(
                    session.Execute(new ProcessSponsorPaymentsCommand()),
                    "Sponsor payments processed.",
                    "Unable to process sponsors.");
                break;
            case "Start season":
                Report(
                    session.Execute(new StartSeasonCommand(8, 6)),
                    "Season started. Targets: a driver in the top 8 and P6 in the constructors.",
                    "Unable to start the season.");
                break;
            case "Next round":
            case "Advance to next season event":
                Report(
                    session.Execute(new AdvanceToNextSeasonEventCommand()),
                    "On to the next round.",
                    "Unable to advance.");
                break;
            case "Practice":
                await RunTrackSessionAsync(SessionKind.Practice, live: true);
                break;
            case "Sim practice":
                await RunTrackSessionAsync(SessionKind.Practice, live: false);
                break;
            case "Qualifying":
                await RunTrackSessionAsync(SessionKind.Qualifying, live: true);
                break;
            case "Sim qualifying":
                await RunTrackSessionAsync(SessionKind.Qualifying, live: false);
                break;
            case "Start the race":
            case "Complete current race":
                await RunSeasonRaceAsync();
                break;
            case "Tutorial race":
            case "Demo race":
            case "Run demo race":
            {
                // A guided race away from the career: it starts paused at 1x
                // and the tutorial teaches the speed command itself.
                ClearScreen();
                await new RaceViewer().RunAsync(RaceViewer.TutorialLaps, session.State.Seed, 1, theme);
                screen.SetStatus("Tutorial race over. It does not count for your career.");
                break;
            }
            case "Car & parts":
                CarAndParts();
                break;
            case "Circuit guide":
            {
                Season guideSeason = session.State.Season!;
                SeasonEvent guideEvent = guideSeason.Calendar[guideSeason.CurrentEventIndex];
                Circuit guideCircuit = SeasonCalendar.Find(guideEvent.Name);
                IReadOnlyList<string> lines = new CircuitPreviewRenderer(theme).Lines(
                    guideCircuit,
                    guideSeason.CurrentEventIndex + 1,
                    guideSeason.Calendar.Count,
                    guideEvent.LapCount,
                    session.GetWeekendForecast(),
                    guideEvent.Weekend,
                    session.State.PlayerTeam!.Name);
                screen.ShowPage($"Circuit guide · {guideCircuit.Name}", new Markup(string.Join("\n", lines)));
                break;
            }
            case "Sign driver":
                DriverMarket();
                break;
            case "Release driver":
            {
                DriverContractSnapshot[] contracts =
                    session.GetSnapshot().Team?.DriverContracts?.ToArray() ??
                    Array.Empty<DriverContractSnapshot>();
                int? picked = screen.Choose(
                    "Release driver",
                    contracts.Select(contract =>
                        $"{contract.DriverName,-24} release fee {contract.ReleaseFee:C0}").ToArray());
                if (picked is not int index)
                {
                    break;
                }

                ReleaseDriver(contracts[index]);
                break;
            }
        }
    }

    void ReleaseDriver(DriverContractSnapshot contract)
    {
        CommandResult result = session.Execute(new ReleaseDriverCommand(contract.DriverId));
        if (result.Succeeded && session.State.PlayerTeam!.Drivers.Count < 2)
        {
            screen.SetStatus(
                $"Released {contract.DriverName}. Sign a replacement before the next race.",
                StatusKind.Warning);
        }
        else
        {
            Report(
                result,
                $"Released {contract.DriverName} for {contract.ReleaseFee:C0}.",
                "Unable to release driver.");
        }
    }

    // The team view: one screen per tab, LEFT/RIGHT (or TAB) to switch.
    void TeamView(TeamTab tab = TeamTab.Drivers)
    {
        var view = new TeamViewRenderer(theme);
        var selectedByTab = new Dictionary<TeamTab, int>();
        while (true)
        {
            GameSnapshot snapshot = session.GetSnapshot();
            TeamTab current = tab;
            CarProfileSnapshot? car = current == TeamTab.Car && snapshot.Team is not null
                ? session.GetCarProfile()
                : null;
            var picked = screen.Browse(
                "Team view",
                TeamViewRenderer.Count(snapshot, current, car),
                selectedByTab.TryGetValue(current, out int remembered)
                    ? remembered
                    : TeamViewRenderer.Initial(snapshot, current),
                (index, width) => view.Body(session.GetSnapshot(), current, index, width, screen.BodyRows, car),
                TeamViewRenderer.Hints(current),
                key => key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.Tab ||
                    (current is TeamTab.Drivers or TeamTab.Staff && char.ToUpperInvariant(key.KeyChar) == 'M') ||
                    (current == TeamTab.Car && char.ToUpperInvariant(key.KeyChar) == 'P'),
                index => TeamViewRenderer.Advice(session.GetSnapshot(), current, index, car));
            if (picked is not var (key, selected))
            {
                return;
            }

            selectedByTab[current] = selected;
            if (key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.Tab)
            {
                bool back = key.Key == ConsoleKey.LeftArrow ||
                    (key.Key == ConsoleKey.Tab && key.Modifiers.HasFlag(ConsoleModifiers.Shift));
                tab = TeamViewRenderer.Step(current, back ? -1 : 1);
                continue;
            }

            switch (current)
            {
                case TeamTab.Drivers when char.ToUpperInvariant(key.KeyChar) == 'M':
                    DriverMarket();
                    break;
                case TeamTab.Drivers when key.Key == ConsoleKey.Enter:
                    DriverOptions(selected);
                    break;
                case TeamTab.Car when char.ToUpperInvariant(key.KeyChar) == 'P':
                    CarAndParts();
                    break;
                case TeamTab.Car when key.Key == ConsoleKey.Enter:
                    DevelopSuggestion(car, selected);
                    break;
                case TeamTab.Facilities when key.Key == ConsoleKey.Enter:
                    UpgradeFacility(selected);
                    break;
                case TeamTab.Staff when char.ToUpperInvariant(key.KeyChar) == 'M':
                    StaffMarket();
                    break;
                case TeamTab.Staff when key.Key == ConsoleKey.Enter:
                    StaffScreen();
                    break;
            }
        }
    }

    // Staff: the roster by department, a card for the chosen seat.
    void StaffScreen(int selected = 0)
    {
        var renderer = new StaffRenderer(theme);
        if (session.GetSnapshot().StaffOffer is StaffOfferSnapshot pending)
        {
            int offered = StaffRules.Seats.ToList().FindIndex(seat =>
                session.GetSnapshot().Team!.Staff.Any(member =>
                    member.Id == pending.StaffId && member.Role == seat.Role && member.Seat == seat.Seat));
            selected = offered >= 0 ? offered : selected;
        }

        while (true)
        {
            var picked = screen.Browse(
                "Staff",
                StaffRenderer.SeatCount,
                selected,
                (index, width) => renderer.Roster(session.GetSnapshot(), index, width),
                StaffRenderer.RosterHints,
                key => char.ToUpperInvariant(key.KeyChar) is 'M' or 'F',
                _ => StaffRenderer.Advice(session.GetSnapshot()));
            if (picked is not var (key, index))
            {
                return;
            }

            selected = index;
            GameSnapshot snapshot = session.GetSnapshot();
            StaffSnapshot? member = StaffRenderer.Holder(snapshot.Team!, index);
            (string role, int seat) = StaffRules.Seats[index];
            switch (char.ToUpperInvariant(key.KeyChar))
            {
                case 'M':
                    StaffMarket(role, seat);
                    break;
                case 'F' when member is not null:
                    ReleaseStaff(member);
                    break;
                case 'F':
                    screen.SetStatus("That seat is already empty.", StatusKind.Info);
                    break;
                default:
                    StaffOptions(snapshot, member, role, seat);
                    break;
            }
        }
    }

    void StaffOptions(GameSnapshot snapshot, StaffSnapshot? member, string role, int seat)
    {
        if (member is null)
        {
            StaffMarket(role, seat);
            return;
        }

        var options = new List<(string Label, Action Run)>();
        if (snapshot.StaffOffer is StaffOfferSnapshot offer && offer.StaffId == member.Id)
        {
            options.Add(($"Match {offer.RivalTeam}: pay {CarPartsRenderer.Money(offer.OfferedSalary)} a race", () => Report(
                session.Execute(new AnswerStaffOfferCommand(true)),
                $"{member.Name} stays on {CarPartsRenderer.Money(offer.OfferedSalary)} a race.",
                "Unable to match the offer.")));
            options.Add(($"Let {member.Name} go: {offer.RivalTeam} pay {CarPartsRenderer.Money(offer.ReleaseFee)}", () =>
            {
                Report(
                    session.Execute(new AnswerStaffOfferCommand(false)),
                    $"{member.Name} leaves for {offer.RivalTeam}. Hire a replacement from the market (M).",
                    "Unable to answer the offer.");
            }));
        }

        options.Add(("Find a replacement in the market", () => StaffMarket(role, seat)));
        options.Add(($"Release {member.Name} (severance {CarPartsRenderer.Money(member.Severance)})", () => ReleaseStaff(member)));
        options.Add(("Back", () => { }));
        int? answer = screen.Choose(
            $"{member.Name}, {StaffRenderer.SeatLabel(role, seat).ToLowerInvariant()}",
            options.Select(option => option.Label).ToArray(),
            detail: $"Rating {member.Rating}, {member.RacesRemaining} races left at {CarPartsRenderer.Money(member.SalaryPerRace)} a race. " +
                "Contracts renew by themselves at the going rate.");
        if (answer is int chosen)
        {
            options[chosen].Run();
        }
    }

    void ReleaseStaff(StaffSnapshot member)
    {
        int? answer = screen.Choose(
            $"Release {member.Name}?",
            new[] { $"Release for {CarPartsRenderer.Money(member.Severance)} severance", "Keep" },
            detail: "The seat stays empty until you hire someone: the team works as if it had a 30-rated stand-in.");
        if (answer == 0)
        {
            Report(
                session.Execute(new FireStaffCommand(member.Id)),
                $"{member.Name} has left. Hire a replacement from the market (M).",
                "Unable to release them.");
        }
    }

    // The staff market: LEFT/RIGHT for the role, UP/DOWN for a candidate.
    void StaffMarket(string? role = null, int seat = 0)
    {
        var renderer = new StaffRenderer(theme);
        int roleIndex = Math.Max(0, StaffRules.Roles.ToList().FindIndex(item => item.Name == role));
        var selectedByRole = new Dictionary<int, int>();
        while (true)
        {
            int current = roleIndex;
            int currentSeat = seat;
            var picked = screen.Browse(
                "Staff market",
                StaffRenderer.Candidates(session.GetSnapshot(), current).Count,
                selectedByRole.GetValueOrDefault(current),
                (index, width) => renderer.Market(session.GetSnapshot(), current, index, currentSeat, width),
                StaffRenderer.MarketHints,
                key => key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.Tab);
            if (picked is not var (key, selected))
            {
                return;
            }

            selectedByRole[current] = selected;
            if (key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.Tab)
            {
                bool back = key.Key == ConsoleKey.LeftArrow ||
                    (key.Key == ConsoleKey.Tab && key.Modifiers.HasFlag(ConsoleModifiers.Shift));
                roleIndex = StaffRenderer.StepRole(current, back ? -1 : 1);
                seat = 0;
                continue;
            }

            GameSnapshot snapshot = session.GetSnapshot();
            IReadOnlyList<StaffCandidateSnapshot> candidates = StaffRenderer.Candidates(snapshot, current);
            if (selected >= candidates.Count)
            {
                continue;
            }

            if (SignStaff(snapshot, candidates[selected], currentSeat))
            {
                return;
            }
        }
    }

    bool SignStaff(GameSnapshot snapshot, StaffCandidateSnapshot candidate, int seat)
    {
        TeamSnapshot team = snapshot.Team!;
        if (candidate.Role == StaffRules.RaceEngineer && seat == 0 &&
            team.Staff.Count(member => member.Role == StaffRules.RaceEngineer) >= 2)
        {
            StaffSnapshot[] engineers = team.Staff
                .Where(member => member.Role == StaffRules.RaceEngineer)
                .OrderBy(member => member.Seat)
                .ToArray();
            int? which = screen.Choose(
                "Which car?",
                engineers.Select(member => $"Car {member.Seat}: replace {member.Name} ({member.Rating})").ToArray());
            if (which is not int pickedSeat)
            {
                return false;
            }

            seat = engineers[pickedSeat].Seat;
        }

        (int fee, int severance, StaffSnapshot? outgoing) = StaffRenderer.SigningCost(team, candidate, seat);
        string costs = string.Join(", ", new[]
        {
            fee > 0 ? $"release fee {CarPartsRenderer.Money(fee)} to {candidate.TeamName}" : null,
            severance > 0 ? $"severance {CarPartsRenderer.Money(severance)} to {outgoing!.Name}" : null,
            $"{CarPartsRenderer.Money(candidate.AskingSalary)} a race for {StaffRules.ContractRaces} races"
        }.Where(item => item is not null));
        int? answer = screen.Choose(
            $"Sign {candidate.Name}?",
            new[] { $"Sign for {CarPartsRenderer.Money(candidate.AskingSalary)} a race", "Not now" },
            detail: $"Costs: {costs}." + (outgoing is null ? string.Empty : $" {outgoing.Name} goes to the market."));
        if (answer != 0)
        {
            return false;
        }

        CommandResult result = session.Execute(new HireStaffCommand(candidate.Id, seat));
        Report(result, $"{candidate.Name} joins the team.", "Unable to sign them.");
        return result.Succeeded;
    }

    void DriverOptions(int index)
    {
        TeamSnapshot team = session.GetSnapshot().Team!;
        if (index >= team.Drivers.Count)
        {
            return;
        }

        DriverSnapshot driver = team.Drivers[index];
        DriverContractSnapshot? contract = team.DriverContracts?.FirstOrDefault(item =>
            item.DriverId == driver.Id || item.DriverName == driver.Name);
        if (contract is null)
        {
            screen.SetStatus($"{driver.Name} has no contract on file.", StatusKind.Warning);
            return;
        }

        if (team.Drivers.Count < 2)
        {
            screen.SetStatus("Sign a second driver before releasing one.", StatusKind.Warning);
            return;
        }

        int? answer = screen.Choose(
            $"{driver.Name}",
            new[] { $"Release {driver.Name} for {contract.ReleaseFee:C0}", "Keep" },
            detail: $"{contract.RacesRemaining} races left at {contract.SalaryPerRace:C0} a race. " +
                "After a release, sign a replacement from the market (M) before the next race.");
        if (answer == 0)
        {
            ReleaseDriver(contract);
        }
    }

    // The driver market: UP/DOWN through free agents, a face card for each.
    void DriverMarket()
    {
        var renderer = new DriverMarketRenderer(theme);
        int selected = 0;
        while (true)
        {
            var picked = screen.Browse(
                "Driver market",
                DriverMarketRenderer.Drivers(session.GetSnapshot()).Count,
                selected,
                (index, width) => renderer.Body(session.GetSnapshot(), index, width),
                DriverMarketRenderer.Hints,
                advice: _ => DriverMarketRenderer.Advice(session.GetSnapshot()));
            if (picked is not var (_, index))
            {
                return;
            }

            selected = index;
            GameSnapshot snapshot = session.GetSnapshot();
            IReadOnlyList<DriverMarketSnapshot> drivers = DriverMarketRenderer.Drivers(snapshot);
            if (index >= drivers.Count)
            {
                continue;
            }

            if (DriverMarketRenderer.SeatsFull(snapshot))
            {
                screen.SetStatus("Your seats are full: release a driver before signing one.", StatusKind.Warning);
                continue;
            }

            if (snapshot.MaximumContractRaces <= 0)
            {
                screen.SetStatus("There are no races left this season to sign a driver for.", StatusKind.Warning);
                continue;
            }

            if (SignDriver(snapshot, drivers[index]))
            {
                return;
            }
        }
    }

    void UpgradeFacility(int index)
    {
        FacilitySnapshot[] facilities = session.GetSnapshot().Team!.Facilities.ToArray();
        if (index >= facilities.Length)
        {
            return;
        }

        FacilitySnapshot facility = facilities[index];
        if (facility.Level >= 5)
        {
            screen.SetStatus($"{facility.Name} is already at the top level.", StatusKind.Warning);
            return;
        }

        int? answer = screen.Choose(
            $"Upgrade {facility.Name}?",
            new[] { $"Upgrade to level {facility.Level + 1} for {facility.NextUpgradeCost:C0}", "Not now" },
            detail: "Upgrades work at once and last the whole career.");
        if (answer == 0)
        {
            Report(
                session.Execute(new UpgradeFacilityCommand(facility.Name)),
                $"{facility.Name} upgraded to level {facility.Level + 1}.",
                "Upgrade failed.");
        }
    }

    // ENTER on a suggested upgrade in the car view: confirm, then start the project.
    void DevelopSuggestion(CarProfileSnapshot? car, int selected)
    {
        if (car is null || car.Suggestions.Count == 0)
        {
            CarAndParts();
            return;
        }

        UpgradeSuggestionSnapshot pick = car.Suggestions[Math.Clamp(selected, 0, car.Suggestions.Count - 1)];
        string spec = $"{pick.PartName} {pick.SpecId} {pick.SpecName}";
        if (pick.Building)
        {
            screen.SetStatus($"{spec} is already being built.", StatusKind.Warning);
            return;
        }

        if (pick.BlockReason is not null)
        {
            screen.SetStatus(pick.BlockReason, StatusKind.Warning);
            return;
        }

        PartTreeSnapshot tree = session.GetPartTree(pick.Part);
        SpecNodeSnapshot node = tree.Specs.First(item => item.Id == pick.SpecId);
        int? answer = screen.Choose(
            $"Develop {spec}?",
            new[]
            {
                $"Start for {CarPartsRenderer.Money(node.Cost)}: {node.BuildRaces} races, {node.SuccessChance}% success",
                "Cancel"
            },
            detail: $"{pick.Person} asks for it. {node.Changes}. {node.Summary} A failed build refunds half the cost.");
        if (answer == 0)
        {
            Report(
                session.Execute(new StartPartProjectCommand(pick.Part, pick.SpecId)),
                $"{spec} in development: ready in {node.BuildRaces} races.",
                "Unable to start the project.");
        }
    }

    void CarAndParts(int selected = 0)
    {
        var renderer = new CarPartsRenderer(theme);
        string carName = CarProfile.CarName(session.GetSnapshot().Team!.Name);
        while (true)
        {
            CarDevelopmentSnapshot development = session.GetSnapshot().Team!.Development!;
            IReadOnlyList<PartSnapshot> parts = development.Parts;
            var picked = screen.Browse(
                $"Car & parts · {carName}",
                parts.Count,
                selected,
                (index, width) => renderer.CarParts(session.GetSnapshot().Team!, index, width, screen.BodyRows),
                "ARROWS move  ENTER select  R replace  D detail  ESC back",
                key => char.ToUpperInvariant(key.KeyChar) is 'R' or 'D' or 'S',
                index => CarPartsRenderer.PartAdvice(parts[index], development.NextCircuit));
            if (picked is not var (key, index))
            {
                return;
            }

            selected = index;
            PartSnapshot part = parts[index];
            CarPartsRenderer.PartAction action = char.ToUpperInvariant(key.KeyChar) switch
            {
                'R' => CarPartsRenderer.PartAction.Replace,
                'D' => CarPartsRenderer.PartAction.Detail,
                'S' => CarPartsRenderer.PartAction.StartProject,
                _ => CarPartsRenderer.PrimaryAction(part)
            };
            if (action != CarPartsRenderer.PartAction.Replace)
            {
                PartTree(part.Part, renderer);
                continue;
            }

            string name = part.Name.ToLowerInvariant();
            int? answer = screen.Choose(
                $"Replace the {name}?",
                new[] { $"Fit a new {name} ({part.Spec}) for {CarPartsRenderer.Money(part.ReplaceCost)}", "Keep it" },
                detail: $"Condition {part.Condition}%, about {part.RacesLeft} races left. " +
                    "Worn parts below 30% cost reliability; a new one starts at 100%.");
            if (answer == 0)
            {
                Report(
                    session.Execute(new ReplacePartCommand(part.Part)),
                    $"New {name} fitted.",
                    "Unable to replace the part.");
            }
        }
    }

    void PartTree(CarPart part, CarPartsRenderer renderer)
    {
        CarPart[] allParts = CarDevelopment.AllParts.ToArray();
        int FirstReady(PartTreeSnapshot tree) => Math.Max(0, CarPartsRenderer.Ordered(tree)
            .ToList()
            .FindIndex(spec => spec.Status == SpecStatus.Available));

        int selected = FirstReady(session.GetPartTree(part));
        while (true)
        {
            PartTreeSnapshot tree = session.GetPartTree(part);
            IReadOnlyList<SpecNodeSnapshot> ordered = CarPartsRenderer.Ordered(tree);
            string? next = session.GetSnapshot().Team!.Development!.NextCircuitCode;
            var picked = screen.Browse(
                $"Development · {tree.Name}",
                ordered.Count,
                selected,
                (index, width) => renderer.Tree(session.GetPartTree(part), index, next, width),
                "ARROWS pick  ENTER start  LEFT/RIGHT other part  ESC back",
                key => key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow,
                index => ordered[index].BlockReason ?? TreeAdvice(tree, ordered[index]));
            if (picked is not var (key, index))
            {
                return;
            }

            if (key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow)
            {
                int step = key.Key == ConsoleKey.RightArrow ? 1 : -1;
                part = allParts[(Array.IndexOf(allParts, part) + step + allParts.Length) % allParts.Length];
                selected = FirstReady(session.GetPartTree(part));
                continue;
            }

            selected = index;
            SpecNodeSnapshot spec = ordered[index];
            if (spec.BlockReason is not null)
            {
                screen.SetStatus(spec.BlockReason, StatusKind.Warning);
                continue;
            }

            string[] closes = tree.Specs
                .Where(other => other.Parent == spec.Parent && other.Id != spec.Id)
                .Select(other => other.Id)
                .ToArray();
            string detail = $"{spec.Changes}. {spec.Summary}" +
                (closes.Length == 0
                    ? string.Empty
                    : $" Once fitted, {string.Join(" and ", closes)} close for good.") +
                " A failed build refunds half the cost.";
            int? answer = screen.Choose(
                $"Start {spec.Id} {spec.Name}?",
                new[]
                {
                    $"Start for {CarPartsRenderer.Money(spec.Cost)}: {spec.BuildRaces} races, {spec.SuccessChance}% success",
                    "Cancel"
                },
                detail: detail);
            if (answer == 0)
            {
                Report(
                    session.Execute(new StartPartProjectCommand(part, spec.Id)),
                    $"{tree.Name} {spec.Id} {spec.Name} in development: ready in {spec.BuildRaces} races.",
                    "Unable to start the project.");
            }
        }
    }

    // "Picking v2a closes v2b and v2c." when a choice shuts other branches.
    static string TreeAdvice(PartTreeSnapshot tree, SpecNodeSnapshot spec)
    {
        string[] closes = tree.Specs
            .Where(other => other.Parent == spec.Parent && other.Id != spec.Id && other.Status != SpecStatus.Closed)
            .Select(other => other.Id)
            .ToArray();
        return closes.Length == 0
            ? $"ENTER starts {spec.Id} {spec.Name} for {CarPartsRenderer.Money(spec.Cost)}."
            : $"Picking {spec.Id} closes {string.Join(" and ", closes)}. ENTER starts it for {CarPartsRenderer.Money(spec.Cost)}.";
    }

    bool SignDriver(GameSnapshot market, DriverMarketSnapshot candidate)
    {
        string detail = $"{candidate.Name}: pace {candidate.Pace}, potential " +
            $"{candidate.Potential.Minimum}-{candidate.Potential.Maximum}.";
        int? salary = screen.AskNumber(
            "Sign driver",
            "Salary per race:",
            1,
            1_000_000_000,
            candidate.SuggestedSalaryPerRace,
            detail);
        if (salary is null)
        {
            return false;
        }

        int? races = screen.AskNumber(
            "Sign driver",
            "Contract length, in races:",
            1,
            market.MaximumContractRaces,
            market.MaximumContractRaces,
            detail);
        if (races is null)
        {
            return false;
        }

        CommandResult result = session.Execute(new SignDriverCommand(candidate.Id, salary.Value, races.Value));
        Report(
            result,
            $"Signed {candidate.Name}: {salary:C0} per race for {races} races.",
            "Unable to sign driver.");
        return result.Succeeded;
    }

    async Task RunTrackSessionAsync(SessionKind kind, bool live)
    {
        string name = kind == SessionKind.Practice ? "practice" : "qualifying";
        TrackSession track;
        try
        {
            track = session.CreateTrackSession(kind, simulate: !live);
        }
        catch (InvalidOperationException exception)
        {
            screen.SetStatus(exception.Message, StatusKind.Warning);
            return;
        }

        Season season = session.State.Season!;
        string circuit = SeasonCalendar.Find(season.Calendar[season.CurrentEventIndex].Name).Name;
        if (live)
        {
            if (ChooseRaceSpeed() is not int speed)
            {
                return;
            }

            var host = new SessionScreenHost(
                AnsiConsole.Console,
                track,
                session.State.PlayerTeam!.Name,
                circuit,
                theme,
                helpContent);
            ClearScreen();
            using var cancellation = new CancellationTokenSource();
            ConsoleCancelEventHandler cancel = (_, eventArgs) =>
            {
                eventArgs.Cancel = true;
                cancellation.Cancel();
            };
            Console.CancelKeyPress += cancel;
            try
            {
                await host.RunAsync(speed, cancellation.Token);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
            }
            finally
            {
                Console.CancelKeyPress -= cancel;
            }

            // Leaving early hands the cars to the team for the rest of the session.
            if (!track.IsFinished)
            {
                host.SkipToEnd();
            }
        }
        else
        {
            track.RunToEnd();
        }

        CommandResult result = session.Execute(new RunTrackSessionCommand(
            kind,
            Simulate: !live,
            Commands: live ? track.CommandHistory : null));
        if (!result.Succeeded)
        {
            screen.SetStatus(result.Error ?? $"Unable to record {name}.", StatusKind.Warning);
            return;
        }

        WeekendState weekend = session.CurrentWeekend()!;
        if (kind == SessionKind.Qualifying &&
            !track.Grid().Select(slot => slot.DriverName).SequenceEqual(weekend.Grid!.Select(slot => slot.DriverName)))
        {
            throw new InvalidOperationException("The qualifying shown differs from the recorded grid.");
        }

        SaveCareer();
        TrackSessionCompletedEvent done = result.Events.OfType<TrackSessionCompletedEvent>().Single();
        string places = string.Join(" and ", done.PlayerPositions.Select(position => $"P{position}"));
        screen.SetStatus(kind == SessionKind.Practice
            ? $"Practice done: {places} on the timesheet, setup {string.Join("% / ", weekend.Cars.Select(car => car.Setup))}%. Autosaved."
            : $"Qualifying done: you start {places}. Autosaved.", StatusKind.Good);
        screen.ShowPage(
            $"{(kind == SessionKind.Practice ? "Practice" : "Qualifying")} · {circuit}",
            SessionResultsRenderer.Build(track.GetSnapshot(), session.State.PlayerTeam!.Name, theme));
    }

    async Task RunSeasonRaceAsync()
    {
        SeasonEvent upcoming = session.State.Season!.Calendar[session.State.Season.CurrentEventIndex];
        if (upcoming.Weekend?.Grid is null && session.GetTrackSessionValidationError(SessionKind.Qualifying) is null)
        {
            // No qualifying run: the team sets a grid first.
            session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true));
        }

        Season season = session.State.Season!;
        string eventName = season.Calendar[season.CurrentEventIndex].Name;
        RaceSimulation race;
        try
        {
            race = session.CreateCurrentSeasonRaceSimulation();
        }
        catch (InvalidOperationException exception)
        {
            screen.SetStatus(exception.Message, StatusKind.Warning);
            return;
        }

        if (ChooseRaceSpeed() is not int speedMultiplier)
        {
            return;
        }

        Team playerTeam = session.State.PlayerTeam!;
        CommentaryService commentary = CommentaryService.Load(
            Path.Combine(AppContext.BaseDirectory, "content", "commentary.json"),
            session.State.Seed);
        var raceDisplaySession = new RaceSimulationSession(
            race,
            playerTeam.Id,
            playerTeam.Name,
            playerTeam.Drivers.Take(2).Select(driver => driver.Name).ToArray(),
            commentary,
            SeasonCalendar.Find(eventName).Code);
        var raceHost = new PitWallScreenHost(
            AnsiConsole.Console,
            raceDisplaySession,
            playerTeam.Id,
            theme,
            help: helpContent);
        ClearScreen();
        await raceHost.RunUntilInterruptedAsync(speedMultiplier);

        // Leaving early is a DNF for both cars, never a free re-roll.
        bool retired = !raceDisplaySession.IsFinished;
        if (retired)
        {
            raceDisplaySession.RetirePlayerCarsAndFinish();
        }

        CommandResult completed = session.Execute(
            new CompleteCurrentSeasonRaceCommand(
                ScheduledCommands: raceDisplaySession.CommandHistory));
        if (!completed.Succeeded)
        {
            screen.SetStatus(completed.Error ?? "Unable to record race results.", StatusKind.Warning);
            return;
        }

        SeasonRaceCompletedEvent raceCompleted = completed.Events
            .OfType<SeasonRaceCompletedEvent>()
            .Single();
        if (!race.GetResults().SequenceEqual(raceCompleted.Results))
        {
            throw new InvalidOperationException(
                "Displayed race results differ from the recorded championship results.");
        }

        SaveCareer();
        if (retired)
        {
            screen.SetStatus($"You left {eventName}: both cars retired (DNF). Autosaved.", StatusKind.Warning);
            screen.ShowPage(
                $"Results · {eventName}",
                SeasonRaceResultsRenderer.Build(raceCompleted.Results, playerTeam.Name, theme));
            return;
        }

        int points = raceCompleted.Results
            .Where(result => result.TeamName == playerTeam.Name)
            .Sum(result => SeasonEngine.GetPoints(result.Position));
        screen.SetStatus($"Chequered flag. {points} points for the team. Autosaved.", StatusKind.Good);
        screen.ShowPage(
            $"Results · {eventName}",
            SeasonRaceResultsRenderer.Build(raceCompleted.Results, playerTeam.Name, theme));
        screen.SetStatus($"{eventName} done: {points} points. Autosaved.", StatusKind.Good);
    }
}

static void ClearScreen()
{
    if (!Console.IsOutputRedirected)
    {
        Console.Clear();
    }
}
