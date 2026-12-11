using System.Reflection;
using PaddockMaster.Cli;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commentary;
using PaddockMaster.Cli.RaceDisplay.Session;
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

    void SaveCareer()
    {
        saveSlots.Save(slotName, session.State);
        lastSaved = GameStore.Serialize(session.State);
    }

    var renderer = new DashboardRenderer(
        displayOptions.CreateTheme(),
        AnsiConsole.Console);
    DashboardSection selectedSection = DashboardSection.Overview;
    DashboardSection[] dashboardSections = Enum.GetValues<DashboardSection>();
    Dictionary<string, DashboardSection> sectionChoices = dashboardSections
        .ToDictionary(
            DashboardRenderer.GetSectionTitle,
            section => section);
    while (true)
    {
        if (!Console.IsOutputRedirected)
        {
            Console.Clear();
        }

        renderer.Render(session.GetSnapshot(), selectedSection);

        if (Console.IsInputRedirected)
        {
            break;
        }

        var choices = new List<string>
        {
            "View",
            "Season calendar",
            "Refresh dashboard",
            "Save team"
        };

        if (session.State.Phase == GamePhase.TeamCreation)
        {
            choices.Add("Advance to Management");
        }
        else if (session.State.Phase == GamePhase.Management)
        {
            choices.Add("Allocate R&D");
            choices.Add("Upgrade facility");
            GameSnapshot managementSnapshot = session.GetSnapshot();
            if (session.State.PlayerTeam?.Drivers.Count < 2 &&
                managementSnapshot.DriverMarket?.Count > 0 &&
                managementSnapshot.MaximumContractRaces > 0)
            {
                choices.Add("Sign driver");
            }

            if (session.State.PlayerTeam?.Drivers.Count > 1)
            {
                choices.Add("Release driver");
            }

            if (session.State.PlayerTeam?.DevelopmentProject is null)
            {
                choices.Add("Start component development");
            }
            else
            {
                choices.Add("Advance component development");
            }
            if (session.State.Season is null)
            {
                choices.Add("Start season");
            }
            else
            {
                if (session.State.Season.CurrentEventIndex < session.State.Season.Calendar.Count &&
                    !session.State.Season.Calendar[session.State.Season.CurrentEventIndex].RaceCompleted)
                {
                    choices.Add("Continue race weekend");
                }
                else
                {
                    choices.Add("Continue between-races");
                }
            }
            choices.Add("Apply recurring costs");
            choices.Add("Process sponsor payments");
        }
        else if (session.State.Phase == GamePhase.RaceWeekend)
        {
            if (session.State.Season is Season season &&
                season.CurrentEventIndex < season.Calendar.Count)
            {
                SeasonEvent currentEvent = season.Calendar[season.CurrentEventIndex];
                if (!currentEvent.RaceCompleted)
                {
                    if (currentEvent.Practice is null)
                    {
                        choices.Add("Run practice");
                    }

                    choices.Add("Complete current race");
                }
            }
            choices.Add("Run demo race");
            choices.Add("Return to Management");
        }
        else if (session.State.Phase == GamePhase.BetweenRaces)
        {
            choices.Add("Advance to next season event");
            choices.Add("Apply recurring costs");
            choices.Add("Process sponsor payments");
            choices.Add("Return to Management");
        }
        choices.Add("Exit");

        string choice = AnsiConsole.Prompt(
            new SelectionPrompt<string>()
                .Title(
                    $"[bold cyan]Navigation[/] " +
                    $"[grey]({DashboardRenderer.GetSectionTitle(selectedSection)}; " +
                    "use Up/Down + Enter)[/]")
                .PageSize(12)
                .AddChoices(choices));

        if (choice == "View")
        {
            var viewChoices = sectionChoices.Keys
                .Append("Back")
                .ToArray();
            string selectedView = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("[bold cyan]View section[/]")
                    .PageSize(12)
                    .AddChoices(viewChoices));
            if (sectionChoices.TryGetValue(selectedView, out DashboardSection section))
            {
                selectedSection = section;
            }

            continue;
        }

        if (choice == "Exit")
        {
            if (GameStore.Serialize(session.State) != lastSaved)
            {
                string answer = AnsiConsole.Prompt(
                    new SelectionPrompt<string>()
                        .Title("[bold]Save before quitting?[/]")
                        .AddChoices("Save and quit", "Quit without saving", "Cancel"));
                if (answer == "Cancel")
                {
                    continue;
                }

                if (answer == "Save and quit")
                {
                    SaveCareer();
                }
            }

            return;
        }

        if (choice == "Season calendar")
        {
            selectedSection = DashboardSection.Calendar;
            continue;
        }

        if (choice == "Refresh dashboard")
        {
            continue;
        }

        if (choice == "Apply recurring costs")
        {
            CommandResult result = session.Execute(
                new ApplyRecurringCostsCommand());
            if (result.Succeeded)
            {
                AnsiConsole.MarkupLine("[green]Recurring costs applied.[/] ");
            }
            else
            {
                AnsiConsole.MarkupLine(
                    $"[yellow]{Markup.Escape(result.Error ?? "Unable to apply costs.")}[/]");
            }
            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
            continue;
        }

        if (choice == "Process sponsor payments")
        {
            CommandResult result = session.Execute(
                new ProcessSponsorPaymentsCommand());
            if (result.Succeeded)
            {
                AnsiConsole.MarkupLine("[green]Sponsor payments processed.[/] ");
            }
            else
            {
                AnsiConsole.MarkupLine(
                    $"[yellow]{Markup.Escape(result.Error ?? "Unable to process sponsors.")}[/]");
            }
            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
            continue;
        }

        if (choice == "Continue between-races")
        {
            CommandResult advanced = session.Execute(
                new AdvancePhaseCommand(GamePhase.BetweenRaces));
            if (advanced.Succeeded)
            {
                AnsiConsole.MarkupLine("[green]Returned to Between Races.[/] ");
            }
            else
            {
                AnsiConsole.MarkupLine(
                    $"[yellow]{Markup.Escape(advanced.Error ?? "Unable to enter Between Races.")}[/]");
            }
            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
            continue;
        }

        if (choice == "Continue race weekend")
        {
            CommandResult advanced = session.Execute(
                new AdvancePhaseCommand(GamePhase.RaceWeekend));
            if (advanced.Succeeded)
            {
                AnsiConsole.MarkupLine("[green]Returned to Race Weekend.[/] ");
            }
            else
            {
                AnsiConsole.MarkupLine(
                    $"[yellow]{Markup.Escape(advanced.Error ?? "Unable to return to Race Weekend.")}[/]");
            }
            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
            continue;
        }

        if (choice == "Start season")
        {
            CommandResult started = session.Execute(
                new StartSeasonCommand(8, 8));
            if (started.Succeeded)
            {
                AnsiConsole.MarkupLine("[green]Season started.[/] Constructors target: P8. Driver objective: P8.");
            }
            else
            {
                AnsiConsole.MarkupLine(
                    $"[yellow]{Markup.Escape(started.Error ?? "Unable to start season.")}[/]");
            }

            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
            continue;
        }

        if (choice == "Complete current race")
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
                AnsiConsole.MarkupLine(
                    $"[yellow]{Markup.Escape(exception.Message)}[/]");
                _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
                continue;
            }

            int speedMultiplier = NavigationPrompt.PromptRaceSpeed(AnsiConsole.Console);
            Guid playerTeamId = session.State.PlayerTeam!.Id;
            Team playerTeam = session.State.PlayerTeam;
            string playerTeamName = playerTeam.Name;
            CommentaryService commentary = CommentaryService.Load(
                Path.Combine(AppContext.BaseDirectory, "content", "commentary.json"),
                session.State.Seed);
            var raceDisplaySession = new RaceSimulationSession(
                race,
                playerTeamId,
                playerTeamName,
                playerTeam.Drivers.Take(2).Select(driver => driver.Name).ToArray(),
                commentary);
            var raceHost = new PitWallScreenHost(
                AnsiConsole.Console,
                raceDisplaySession,
                playerTeamId,
                displayOptions.CreateTheme());
            await raceHost.RunUntilInterruptedAsync(speedMultiplier);

            if (raceDisplaySession.IsFinished)
            {
                CommandResult completed = session.Execute(
                    new CompleteCurrentSeasonRaceCommand(
                        ScheduledCommands: raceDisplaySession.CommandHistory));
                if (completed.Succeeded)
                {
                    SeasonRaceCompletedEvent raceCompleted = completed.Events
                        .OfType<SeasonRaceCompletedEvent>()
                        .Single();
                    if (!race.GetResults().SequenceEqual(raceCompleted.Results))
                    {
                        throw new InvalidOperationException(
                            "Displayed race results differ from the recorded championship results.");
                    }

                    SeasonRaceResultsRenderer.Render(
                        AnsiConsole.Console,
                        eventName,
                        raceCompleted.Results);
                    SaveCareer();
                    AnsiConsole.MarkupLine("[green]Autosaved.[/]");
                }
                else
                {
                    AnsiConsole.MarkupLine(
                        $"[yellow]{Markup.Escape(completed.Error ?? "Unable to record race results.")}[/]");
                }
            }
            else
            {
                AnsiConsole.MarkupLine(
                    "[yellow]Race display stopped before the finish; results were not recorded.[/]");
            }

            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
            continue;
        }

        if (choice == "Run practice")
        {
            PracticeFocus focus = AnsiConsole.Prompt(
                new SelectionPrompt<PracticeFocus>()
                    .Title("Choose a practice focus")
                    .AddChoices(Enum.GetValues<PracticeFocus>()));
            CommandResult result = session.Execute(new RunPracticeCommand(focus));
            if (result.Succeeded)
            {
                PracticeCompletedEvent completedPractice =
                    result.Events.OfType<PracticeCompletedEvent>().Single();
                AnsiConsole.MarkupLine(
                    $"[green]Practice complete:[/] {completedPractice.Focus} " +
                    $"([cyan]+{completedPractice.RatingBonus}[/] rating for the next race).");
            }
            else
            {
                AnsiConsole.MarkupLine(
                    $"[yellow]{Markup.Escape(result.Error ?? "Unable to run practice.")}[/]");
            }

            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
            continue;
        }

        if (choice == "Advance to next season event")
        {
            CommandResult advanced = session.Execute(
                new AdvanceToNextSeasonEventCommand());
            if (advanced.Succeeded)
            {
                AnsiConsole.MarkupLine("[green]Advanced to the next season event.[/] ");
            }
            else
            {
                AnsiConsole.MarkupLine(
                    $"[yellow]{Markup.Escape(advanced.Error ?? "Unable to advance.")}[/]");
            }

            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
            continue;
        }

        if (choice == "Allocate R&D")
        {
            int power = AnsiConsole.Prompt(
                new TextPrompt<int>("Power allocation percentage:")
                    .Validate(value => value is >= 0 and <= 100));
            int aero = AnsiConsole.Prompt(
                new TextPrompt<int>("Aero allocation percentage:")
                    .Validate(value => value is >= 0 and <= 100));
            int reliability = 100 - power - aero;

            if (reliability < 0)
            {
                AnsiConsole.MarkupLine("[yellow]Power and aero totals must not exceed 100.[/]");
            }
            else
            {
                CommandResult allocated = session.Execute(
                    new AllocateRdCommand(power, aero, reliability));
                if (allocated.Succeeded)
                {
                    AnsiConsole.MarkupLine(
                        $"[green]Allocated[/] {power}% power, {aero}% aero, {reliability}% reliability.");
                }
                else
                {
                    AnsiConsole.MarkupLine(
                        $"[yellow]{Markup.Escape(allocated.Error ?? "Unable to allocate R&D.")}[/]");
                }
            }

            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
            continue;
        }

        if (choice == "Upgrade facility")
        {
            string facilityName = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("Choose a facility to upgrade")
                    .AddChoices(session.State.PlayerTeam!.Facilities.Select(facility => facility.Name)));
            CommandResult result = session.Execute(
                new UpgradeFacilityCommand(facilityName));
            AnsiConsole.MarkupLine(result.Succeeded
                ? "[green]Facility upgraded.[/]"
                : $"[yellow]{Markup.Escape(result.Error ?? "Upgrade failed.")}[/]");
            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
            continue;
        }

        if (choice == "Start component development")
        {
            VehicleComponent component = AnsiConsole.Prompt(
                new SelectionPrompt<VehicleComponent>()
                    .Title("Choose a component")
                    .AddChoices(Enum.GetValues<VehicleComponent>()));
            CommandResult result = session.Execute(
                new StartDevelopmentCommand(component));
            AnsiConsole.MarkupLine(result.Succeeded
                ? "[green]Development project started.[/]"
                : $"[yellow]{Markup.Escape(result.Error ?? "Unable to start development.")}[/]");
            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
            continue;
        }

        if (choice == "Advance component development")
        {
            CommandResult result = session.Execute(new AdvanceDevelopmentCommand());
            AnsiConsole.MarkupLine(result.Succeeded
                ? "[green]Development advanced.[/]"
                : $"[yellow]{Markup.Escape(result.Error ?? "Unable to advance development.")}[/]");
            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
            continue;
        }

        if (choice == "Sign driver")
        {
            GameSnapshot marketSnapshot = session.GetSnapshot();
            IReadOnlyList<DriverMarketSnapshot> availableDrivers =
                marketSnapshot.DriverMarket ?? Array.Empty<DriverMarketSnapshot>();
            Dictionary<string, DriverMarketSnapshot> driverChoices = availableDrivers
                .ToDictionary(
                    driver =>
                        $"{driver.Name} | Pace {driver.Pace} | " +
                        $"Potential {driver.Potential.Minimum}-{driver.Potential.Maximum} | " +
                        $"{driver.SuggestedSalaryPerRace:C0}/race",
                    driver => driver);
            string driverName = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("Choose a driver to sign")
                    .PageSize(12)
                    .AddChoices(driverChoices.Keys));
            DriverMarketSnapshot candidate = driverChoices[driverName];
            AnsiConsole.MarkupLine(
                $"[bold]{Markup.Escape(candidate.Name)}[/] | " +
                $"Pace [green]{candidate.Pace}[/] | " +
                $"Potential [yellow]{candidate.Potential.Minimum}-{candidate.Potential.Maximum}[/] | " +
                $"Suggested salary [green]{candidate.SuggestedSalaryPerRace:C0}/race[/]");
            int salaryPerRace = AnsiConsole.Prompt(
                new TextPrompt<int>(
                        $"Salary per race (suggested {candidate.SuggestedSalaryPerRace:C0}):")
                    .DefaultValue(candidate.SuggestedSalaryPerRace)
                    .Validate(value => value > 0));
            int contractRaces = AnsiConsole.Prompt(
                new TextPrompt<int>(
                        $"Contract length in race events (1-{marketSnapshot.MaximumContractRaces}):")
                    .DefaultValue(marketSnapshot.MaximumContractRaces)
                    .Validate(value =>
                        value >= 1 && value <= marketSnapshot.MaximumContractRaces));
            CommandResult result = session.Execute(
                new SignDriverCommand(candidate.Id, salaryPerRace, contractRaces));
            AnsiConsole.MarkupLine(result.Succeeded
                ? $"[green]Signed {Markup.Escape(candidate.Name)}[/] for " +
                  $"{salaryPerRace:C0} per race, {contractRaces} race events."
                : $"[yellow]{Markup.Escape(result.Error ?? "Unable to sign driver.")}[/]");
            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
            continue;
        }

        if (choice == "Release driver")
        {
            IReadOnlyList<DriverContractSnapshot> contracts =
                session.GetSnapshot().Team?.DriverContracts ??
                Array.Empty<DriverContractSnapshot>();
            Dictionary<string, DriverContractSnapshot> contractChoices = contracts
                .ToDictionary(
                    contract => $"{contract.DriverName} (fee {contract.ReleaseFee:C0})",
                    contract => contract);
            string selectedContract = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("Choose a driver to release")
                    .AddChoices(contractChoices.Keys));
            DriverContractSnapshot contract = contractChoices[selectedContract];
            CommandResult result = session.Execute(
                new ReleaseDriverCommand(contract.DriverId));
            AnsiConsole.MarkupLine(result.Succeeded
                ? $"[green]Released {Markup.Escape(contract.DriverName)}[/] for " +
                  $"{contract.ReleaseFee:C0}."
                : $"[yellow]{Markup.Escape(result.Error ?? "Unable to release driver.")}[/]");
            if (result.Succeeded && session.State.PlayerTeam!.Drivers.Count < 2)
            {
                AnsiConsole.MarkupLine(
                    "[yellow]Sign a replacement driver before starting or continuing to a race weekend.[/]");
            }
            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
            continue;
        }

        if (choice == "Save team")
        {
            SaveCareer();
            AnsiConsole.MarkupLine(
                $"[green]Saved[/] to slot \"{Markup.Escape(slotName)}\".");
            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
            continue;
        }

        if (choice == "Run demo race")
        {
            int speedMultiplier = NavigationPrompt.PromptRaceSpeed(AnsiConsole.Console);
            var raceViewer = new RaceViewer();
            await raceViewer.RunAsync(
                20,
                session.State.Seed,
                speedMultiplier,
                displayOptions.CreateTheme());
            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Return to navigation?");
            continue;
        }

        if (choice == "Advance to Management")
        {
            CommandResult advanced = session.Execute(
                new AdvancePhaseCommand(GamePhase.Management));
            if (advanced.Succeeded)
            {
                AnsiConsole.MarkupLine("[green]Advanced to Management.[/]");
            }
            else
            {
                AnsiConsole.MarkupLine(
                    $"[yellow]{Markup.Escape(advanced.Error ?? "Unable to advance.")}[/]");
            }

            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
        }

        if (choice == "Return to Management")
        {
            CommandResult advanced = session.Execute(
                new AdvancePhaseCommand(GamePhase.Management));
            if (advanced.Succeeded)
            {
                AnsiConsole.MarkupLine("[green]Returned to Management.[/] ");
            }
            else
            {
                AnsiConsole.MarkupLine(
                    $"[yellow]{Markup.Escape(advanced.Error ?? "Unable to return to Management.")}[/]");
            }
            _ = NavigationPrompt.PromptYesNo(AnsiConsole.Console, "Continue?");
        }
    }
}
