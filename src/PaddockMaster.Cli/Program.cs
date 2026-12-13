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
        List<MenuItem> items = BuildMenu(session);
        if (Console.IsInputRedirected)
        {
            screen.RenderStatic(items);
            return;
        }

        string choice = screen.Home(items);
        switch (choice)
        {
            case "View":
                if (session.GetSnapshot().Team is null)
                {
                    screen.ShowSection(DashboardSection.Overview);
                }
                else
                {
                    TeamView();
                }

                break;
            case "Season calendar":
                screen.ShowSection(DashboardSection.Calendar);
                break;
            case "Help":
                HelpBrowser.Run(AnsiConsole.Console, new ConsoleKeyReader(), helpContent, theme);
                break;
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
                    session.Execute(new StartSeasonCommand(8, 8)),
                    "Season started. Targets: a driver in the top 8 and P8 in the constructors.",
                    "Unable to start the season.");
                break;
            case "Advance to next season event":
                Report(
                    session.Execute(new AdvanceToNextSeasonEventCommand()),
                    "On to the next round.",
                    "Unable to advance.");
                break;
            case "Run practice":
            {
                PracticeFocus[] focuses = Enum.GetValues<PracticeFocus>();
                int? picked = screen.Choose(
                    "Practice focus",
                    focuses.Select(focus => focus.ToString()).ToArray(),
                    detail: "Practice gives a small rating bonus for this race.");
                if (picked is not int index)
                {
                    break;
                }

                CommandResult result = session.Execute(new RunPracticeCommand(focuses[index]));
                if (result.Succeeded)
                {
                    PracticeCompletedEvent practice =
                        result.Events.OfType<PracticeCompletedEvent>().Single();
                    screen.SetStatus(
                        $"Practice done: {practice.Focus}, +{practice.RatingBonus} rating for this race.",
                        StatusKind.Good);
                }
                else
                {
                    screen.SetStatus(result.Error ?? "Unable to run practice.", StatusKind.Warning);
                }

                break;
            }
            case "Complete current race":
                await RunSeasonRaceAsync();
                break;
            case "Run demo race":
            {
                if (ChooseRaceSpeed() is not int speed)
                {
                    break;
                }

                ClearScreen();
                await new RaceViewer().RunAsync(20, session.State.Seed, speed, theme);
                screen.SetStatus("Demo race finished. It does not count for the season.");
                break;
            }
            case "Car & parts":
                CarAndParts();
                break;
            case "Upgrade facility":
                TeamView(TeamTab.Facilities);
                break;
            case "Sign driver":
                SignDriver();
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
            var picked = screen.Browse(
                "Team view",
                TeamViewRenderer.Count(snapshot, current),
                selectedByTab.GetValueOrDefault(current),
                (index, width) => view.Body(session.GetSnapshot(), current, index, width),
                TeamViewRenderer.Hints(current),
                key => key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.Tab ||
                    (current == TeamTab.Drivers && char.ToUpperInvariant(key.KeyChar) == 'M'),
                index => TeamViewRenderer.Advice(session.GetSnapshot(), current, index));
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
                case TeamTab.Car when key.Key == ConsoleKey.Enter:
                    CarAndParts(selected);
                    break;
                case TeamTab.Facilities when key.Key == ConsoleKey.Enter:
                    UpgradeFacility(selected);
                    break;
            }
        }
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

    void DriverMarket()
    {
        GameSnapshot snapshot = session.GetSnapshot();
        bool canSign = session.State.PlayerTeam?.Drivers.Count < 2 &&
            snapshot.DriverMarket?.Count > 0 &&
            snapshot.MaximumContractRaces > 0;
        if (canSign)
        {
            SignDriver();
            return;
        }

        screen.SetStatus(
            snapshot.DriverMarket is { Count: > 0 }
                ? "Your seats are full: release a driver to sign one of these."
                : "There are no free agents right now.",
            StatusKind.Info);
        screen.ShowPage(
            "Driver market",
            new DashboardRenderer(theme, AnsiConsole.Console).Build(snapshot, DashboardSection.DriverMarket, includeHeader: false));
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

    void CarAndParts(int selected = 0)
    {
        var renderer = new CarPartsRenderer(theme);
        while (true)
        {
            IReadOnlyList<PartSnapshot> parts = session.GetSnapshot().Team!.Development!.Parts;
            var picked = screen.Browse(
                "Car & parts",
                parts.Count,
                selected,
                (index, width) => renderer.CarParts(session.GetSnapshot().Team!, index, width),
                "ARROWS move  ENTER upgrade tree  R replace part  ESC back",
                key => char.ToUpperInvariant(key.KeyChar) == 'R',
                index => CarPartsRenderer.PartAdvice(parts[index]));
            if (picked is not var (key, index))
            {
                return;
            }

            selected = index;
            PartSnapshot part = parts[index];
            if (key.Key == ConsoleKey.Enter)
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
                index => ordered[index].BlockReason ??
                    $"ENTER starts {ordered[index].Id} {ordered[index].Name} for {CarPartsRenderer.Money(ordered[index].Cost)}.");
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
                    : $" Once fitted, {string.Join(" and ", closes)} close for good.");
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

    void SignDriver()
    {
        GameSnapshot market = session.GetSnapshot();
        DriverMarketSnapshot[] drivers = market.DriverMarket?.ToArray() ??
            Array.Empty<DriverMarketSnapshot>();
        int? picked = screen.Choose(
            "Sign driver",
            drivers.Select(driver =>
                $"{driver.Name,-22} pace {driver.Pace,3}   potential " +
                $"{driver.Potential.Minimum}-{driver.Potential.Maximum}   " +
                $"{driver.SuggestedSalaryPerRace:C0}/race").ToArray());
        if (picked is not int index)
        {
            return;
        }

        DriverMarketSnapshot candidate = drivers[index];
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
            return;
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
            return;
        }

        Report(
            session.Execute(new SignDriverCommand(candidate.Id, salary.Value, races.Value)),
            $"Signed {candidate.Name}: {salary:C0} per race for {races} races.",
            "Unable to sign driver.");
    }

    async Task RunSeasonRaceAsync()
    {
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
            commentary);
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

static List<MenuItem> BuildMenu(GameSession session)
{
    var items = new List<MenuItem>
    {
        new("View", MenuKind.Info),
        new("Season calendar", MenuKind.Info)
    };

    GameState state = session.State;
    Season? season = state.Season;
    bool raceOpen = season is not null &&
        season.CurrentEventIndex < season.Calendar.Count &&
        !season.Calendar[season.CurrentEventIndex].RaceCompleted;
    switch (state.Phase)
    {
        case GamePhase.TeamCreation:
            items.Add(new("Advance to Management", MenuKind.Race));
            break;
        case GamePhase.Management:
        {
            if (season is null)
            {
                items.Add(new("Start season", MenuKind.Race));
            }
            else
            {
                items.Add(new(raceOpen ? "Continue race weekend" : "Continue between-races", MenuKind.Race));
            }

            items.Add(new("Car & parts"));
            items.Add(new("Upgrade facility"));
            GameSnapshot snapshot = session.GetSnapshot();
            if (state.PlayerTeam?.Drivers.Count < 2 &&
                snapshot.DriverMarket?.Count > 0 &&
                snapshot.MaximumContractRaces > 0)
            {
                items.Add(new("Sign driver"));
            }

            if (state.PlayerTeam?.Drivers.Count > 1)
            {
                items.Add(new("Release driver"));
            }

            items.Add(new("Apply recurring costs"));
            items.Add(new("Process sponsor payments"));
            break;
        }
        case GamePhase.RaceWeekend:
            if (raceOpen)
            {
                if (season!.Calendar[season.CurrentEventIndex].Practice is null)
                {
                    items.Add(new("Run practice", MenuKind.Race));
                }

                items.Add(new("Complete current race", MenuKind.Race));
            }

            items.Add(new("Car & parts"));

            items.Add(new("Run demo race", MenuKind.Race));
            items.Add(new("Return to Management", MenuKind.System));
            break;
        case GamePhase.BetweenRaces:
            items.Add(new("Advance to next season event", MenuKind.Race));
            items.Add(new("Car & parts"));
            items.Add(new("Apply recurring costs"));
            items.Add(new("Process sponsor payments"));
            items.Add(new("Return to Management", MenuKind.System));
            break;
    }

    items.Add(new("Help", MenuKind.Info));
    items.Add(new("Save team", MenuKind.System));
    items.Add(new("Exit", MenuKind.System));
    return items;
}
