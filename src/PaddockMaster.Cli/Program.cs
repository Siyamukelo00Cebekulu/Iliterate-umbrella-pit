using System.Reflection;
using PaddockMaster.Cli;
using PaddockMaster.Cli.Help;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commentary;
using PaddockMaster.Cli.RaceDisplay.Pixels;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;

// Windows terminals start in an old code page without the arrows, frames and
// map dots; they would show as question marks. Set before anything is drawn.
if (!Console.IsOutputRedirected)
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
}

// The screens are drawn for one window size, so the game opens its own window.
if (GameWindow.TryOpen(args))
{
    Console.WriteLine($"Paddock Master is open in its own window. To play in this one, start it with {GameWindow.HereOption}.");
    return 0;
}

MoneyFormat.Use(System.Globalization.CultureInfo.CurrentCulture);

PitWallDisplayOptions displayOptions = PitWallDisplayOptions.Parse(args);
AnsiConsole.Console = displayOptions.CreateConsole();

// The race can be drawn in real pixels where the terminal shows images.
PixelScreen? pixels = null;
if (!displayOptions.NoColor && !displayOptions.Ascii && !Console.IsOutputRedirected && !Console.IsInputRedirected &&
    AnsiConsole.Profile.Capabilities.Ansi)
{
    pixels = new PixelScreen();
    PixelConsole.Ask(pixels);
    AnsiConsole.Console = new PixelConsole(AnsiConsole.Console, Console.Out, pixels);
}

if (!SaveFolderOption.TryParse(args, out string saveFolder, out string? saveFolderError))
{
    Console.Error.WriteLine(saveFolderError);
    return 1;
}

var saveSlots = new SaveSlotStore(saveFolder);

// The career being played, so a crash can keep its unsaved progress.
GameSession? careerInPlay = null;
string? careerSlot = null;

// The main loop catches its own errors below; this catches the rest, such as
// a content file that fails to load at start-up.
AppDomain.CurrentDomain.UnhandledException += (_, crash) => Environment.Exit(ReportCrash(
    crash.ExceptionObject as Exception ?? new InvalidOperationException($"{crash.ExceptionObject}")));

string contentPath = Path.Combine(AppContext.BaseDirectory, "content", "name-pools.json");
NamePools pools = ContentLoader.LoadNamePools(contentPath);
HelpContent helpContent = HelpContent.Load(HelpContent.DefaultPath);
if (!Console.IsOutputRedirected && !Console.IsInputRedirected)
{
    if (!GameWindow.Fits(Console.WindowWidth, Console.WindowHeight))
    {
        GameWindow.AskForSize(Console.Out);
    }

    WindowFitScreen.Run(AnsiConsole.Console, new ConsoleKeyReader());
}

var titleScreen = new TitleScreen(
    AnsiConsole.Console,
    new ConsoleKeyReader(),
    GetVersion(),
    animate: !Console.IsOutputRedirected);

try
{
    while (true)
    {
        if (!Console.IsOutputRedirected)
        {
            Console.Clear();
        }

        TitleSelection selection = titleScreen.Run(saveSlots.List(), saveSlots.Exists, DeleteCareer);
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

        careerInPlay = session;
        careerSlot = slotName;
        await RunCareerAsync(session, slotName, newCareer: selection is NewGameSelection);
        careerInPlay = null;
        careerSlot = null;
    }
}
catch (Exception exception)
{
    return ReportCrash(exception);
}

// Deletes a saved career and its tutorial progress, from the load screen.
void DeleteCareer(SaveSlotInfo slot)
{
    saveSlots.Delete(slot.Name);
    TutorialProgressStore.ForSlot(saveSlots.Directory, slot.Name).Delete();
}

// Keeps the career's unsaved progress, writes a log, explains, and returns the exit code.
int ReportCrash(Exception exception)
{
    CareerRecovery recovery = careerInPlay is null || careerSlot is null
        ? new CareerRecovery(RecoveryKind.NoCareer)
        : CrashReport.SaveRecovery(saveSlots, careerSlot, careerInPlay.State);
    string? logPath = CrashReport.WriteLog(
        CrashReport.LogDirectoryFor(saveSlots.Directory),
        exception,
        GetVersion(),
        DateTime.Now,
        recovery);
    try
    {
        if (!Console.IsOutputRedirected)
        {
            Console.Clear();
            AnsiConsole.Cursor.Show();
        }

        AnsiConsole.Write(CrashReport.Build(exception, recovery, logPath));
        if (!Console.IsInputRedirected)
        {
            Console.ReadKey(intercept: true);
        }
    }
    catch (Exception)
    {
        // The screen itself may be what broke; the log and the recovery save are already written.
        Console.Error.WriteLine($"Paddock Master has to close: {exception.Message}");
    }

    return 1;
}

static string GetVersion()
{
    string version = typeof(TitleScreen).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
        .InformationalVersion ?? "0.0.0";
    int metadata = version.IndexOf('+');
    return metadata < 0 ? version : version[..metadata];
}

async Task RunCareerAsync(GameSession session, string slotName, bool newCareer)
{
    string lastSaved = GameStore.Serialize(session.State);

    // Tutorial progress belongs to this career: a new game starts it afresh,
    // and a career from before the tutorial existed simply has none.
    TutorialProgressStore tutorialStore = TutorialProgressStore.ForSlot(saveSlots.Directory, slotName);
    var tutorial = new FirstSessionTutorial(tutorialStore.Open(newCareer), tutorialStore.Save);

    // The rehearsal weekend: a copy of the career the tutorial's sessions
    // run on, made when the first of them starts and dropped at the end.
    GameSession? rehearsal = null;
    Theme theme = displayOptions.CreateTheme(pixels);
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

    screen.Tutorial = title => tutorial.TipFor(title, HqNow());
    if (tutorial.OffersWelcome && !Console.IsInputRedirected)
    {
        Welcome();
    }

    // What Team HQ offers now, so the tutorial card asks for a key that works.
    FirstSessionTutorial.HqContext HqNow()
    {
        return new(session.State.Phase != GamePhase.TeamCreation);
    }

    // Board 15: keys, colours and the seven steps; then board 16.
    void Welcome()
    {
        var renderer = new WelcomeRenderer(theme);
        int selected = 0;
        while (true)
        {
            var picked = screen.Browse(
                "Welcome",
                0,
                0,
                (_, width) => renderer.Welcome(session.State.PlayerTeam!.Name, tutorial, selected, width),
                WelcomeRenderer.WelcomeHints,
                key => key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.Tab ||
                    char.ToUpperInvariant(key.KeyChar) == 'S');
            if (picked is not var (key, _))
            {
                return;
            }

            if (key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.Tab)
            {
                selected = 1 - selected;
                continue;
            }

            if (selected == 1 || char.ToUpperInvariant(key.KeyChar) == 'S')
            {
                tutorial.Skip();
                screen.SetStatus("Tutorial skipped. Office ▸ Tutorial plays it any time.");
                return;
            }

            tutorial.Start();
            ReadingAScreen();
            return;
        }
    }

    void ReadingAScreen()
    {
        string budget = session.GetSnapshot().Team?.Budget.ToString("C0") ?? string.Empty;
        screen.Browse(
            "How to read a screen",
            0,
            0,
            (_, width) => new WelcomeRenderer(theme).Reading(budget, width),
            WelcomeRenderer.ReadingHints);
    }

    // Team HQ keys: I inbox, C car & parts, S staff, V team view, G circuit guide;
    // ESC offers to skip the tutorial while it runs.
    string? HomeHotkey(ConsoleKeyInfo key, IReadOnlyList<MenuItem> items)
    {
        if (key.Key == ConsoleKey.Escape)
        {
            return tutorial.Active ? "Skip tutorial" : null;
        }

        string? label = char.ToUpperInvariant(key.KeyChar) switch
        {
            'I' => InboxRenderer.MenuLabel,
            'C' => "Car & parts",
            'S' => "Staff",
            'V' => HomeMenu.TeamViewLabel,
            'G' => "Circuit guide",
            'R' => RivalTeamsRenderer.MenuLabel,
            _ => null
        };
        return label is not null && items.Any(item => item.Label == label && item.Locked is null) ? label : null;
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
            detail: "You can change it during the race: press ENTER, then pick Race.");
        return picked is int index ? 1 << index : null;
    }

    while (true)
    {
        List<MenuItem> items = HomeMenu.Build(session, tutorial);
        if (Console.IsInputRedirected)
        {
            screen.RenderStatic(items);
            return;
        }

        string choice = screen.Home(items, key => HomeHotkey(key, items));
        switch (choice)
        {
            case "Skip tutorial":
                if (screen.Choose(
                        "Skip the tutorial?",
                        new[] { "Keep going", "Skip the tutorial" },
                        detail: "Office ▸ Tutorial plays it again from step 1 any time.") == 1)
                {
                    tutorial.Skip();
                    screen.SetStatus("Tutorial skipped. Office ▸ Tutorial plays it any time.");
                }

                break;
            case FirstSessionTutorial.TryPractice:
            case FirstSessionTutorial.TryQualifying:
            case FirstSessionTutorial.TryRace:
            {
                if (rehearsal is null)
                {
                    try
                    {
                        rehearsal = session.CreateRehearsal();
                    }
                    catch (InvalidOperationException exception)
                    {
                        screen.SetStatus($"The tutorial weekend can't run: {exception.Message}", StatusKind.Warning);
                        break;
                    }
                }

                if (choice == FirstSessionTutorial.TryRace)
                {
                    await RunSeasonRaceAsync(rehearsal);
                    if (!tutorial.Active)
                    {
                        rehearsal = null;
                    }
                }
                else
                {
                    await RunTrackSessionAsync(
                        choice == FirstSessionTutorial.TryPractice ? SessionKind.Practice : SessionKind.Qualifying,
                        live: true,
                        rehearsal);
                }

                break;
            }
            case "Tutorial":
                tutorial.Restart();
                rehearsal = null;
                ReadingAScreen();
                screen.SetStatus("Tutorial from step 1: follow the card at the foot of the screen.", StatusKind.Good);
                break;
            case InboxRenderer.MenuLabel:
                Inbox();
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
            case RivalTeamsRenderer.MenuLabel:
                RivalTeams();
                break;
            case "Facilities":
            case "Upgrade facility":
                TeamView(TeamTab.Facilities);
                break;
            case HomeMenu.TeamViewLabel:
                TeamView();
                break;
            case CarSetupScreen.MenuLabel:
                GameState beforeSetup = session.State;
                CarSetupScreen.Run(AnsiConsole.Console, new ConsoleKeyReader(), theme, session);
                if (!ReferenceEquals(session.State, beforeSetup))
                {
                    SaveCareer();
                    screen.SetStatus("Car setups set. Autosaved.", StatusKind.Good);
                }

                break;
            case HomeMenu.RaceLengthLabel:
                RaceLength[] lengths = Enum.GetValues<RaceLength>();
                int? pickedLength = screen.Choose(
                    "Race length",
                    new[]
                    {
                        "Short      20 laps at every circuit",
                        "Half       22 to 36 laps, half the official distance",
                        "Official   44 to 71 laps, about two stops"
                    },
                    initial: (int)session.State.RaceLength,
                    detail: (session.State.Season is null
                            ? "Counts from round 1."
                            : session.RaceLengthFromRound is int from
                                ? $"Counts from round {from}: a weekend that has begun keeps its laps."
                                : "Counts from next season: every weekend left has begun.") +
                        " A lap takes 30 seconds at 1x.");
                if (pickedLength is int lengthIndex && lengths[lengthIndex] != session.State.RaceLength)
                {
                    CommandResult changed = session.Execute(new SetRaceLengthCommand(lengths[lengthIndex]));
                    SaveCareer();
                    screen.SetStatus(
                        changed.Error ?? HomeMenu.LengthChanged(session),
                        changed.Succeeded ? StatusKind.Good : StatusKind.Bad);
                }

                break;
            case "Race summary":
                RaceSummary(
                    session,
                    session.State.Season!.Calendar.ToList().FindLastIndex(seasonEvent => seasonEvent.Report is not null));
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
            case HomeMenu.SetUpLabel:
                Report(
                    session.Execute(new AdvancePhaseCommand(GamePhase.Management)),
                    "The team is set up: the markets and the car are open. Start season when ready.",
                    "Unable to set up the team.");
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
            {
                CommandResult started = session.Execute(new StartSeasonCommand());
                SeasonSnapshot? begun = session.GetSnapshot().Season;
                Report(
                    started,
                    begun is null
                        ? "Season started."
                        : $"Season {begun.Number} started. Targets: P{begun.ConstructorsTargetPosition} in the constructors " +
                          $"and a driver in the top {begun.Objective.MaximumFinalPosition}.",
                    "Unable to start the season.");
                break;
            }
            case "Season review":
            {
                GameSnapshot reviewed = session.GetSnapshot();
                if (reviewed.Season?.Review is SeasonReview review)
                {
                    screen.ShowPage(
                        $"Season {review.Season} review",
                        new Markup(string.Join("\n", new SeasonReviewRenderer(theme).Lines(reviewed, review))));
                }

                break;
            }
            case "Next season":
                SetUpNextSeason();
                break;
            case "Next round":
            case "Advance to next season event":
                Report(
                    session.Execute(new AdvanceToNextSeasonEventCommand()),
                    session.State.Season is Season { CurrentEventIndex: var round } moved
                        ? $"Round {round + 1}, {SeasonCalendar.Find(moved.Calendar[round].Name).Name}: practice is next."
                        : "On to the next round.",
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
                // A guided race away from the career: the plan first, then the
                // race. It starts paused at 1x
                // and the tutorial teaches the speed command itself.
                ClearScreen();
                screen.SetStatus(await new RaceViewer().RunAsync(RaceViewer.TutorialLaps, session.State.Seed, 1, theme)
                    ? "Tutorial race over. It does not count for your career."
                    : "The tutorial race is there whenever you want it.");
                break;
            }
            case "Car & parts":
                CarAndParts();
                break;
            case "Circuit guide":
            {
                Season guideSeason = session.State.Season!;
                int guideRound = session.NextRaceIndex ?? guideSeason.CurrentEventIndex;
                SeasonEvent guideEvent = guideSeason.Calendar[guideRound];
                Circuit guideCircuit = SeasonCalendar.Find(guideEvent.Name);
                tutorial.Visit(TutorialStop.Practice);
                IReadOnlyList<string> lines = new CircuitPreviewRenderer(theme).Lines(
                    guideCircuit,
                    guideRound + 1,
                    guideSeason.Calendar.Count,
                    guideEvent.LapCount,
                    session.GetWeekendForecast(),
                    guideEvent.Weekend,
                    session.State.PlayerTeam!.Name);
                screen.ShowPage($"Circuit guide · {guideCircuit.Name}", new Markup(string.Join("\n", lines)));
                break;
            }
            case HomeMenu.SignDriverLabel:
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
        tutorial.Visit(TutorialStop.TeamView);
        while (true)
        {
            GameSnapshot snapshot = session.GetSnapshot();
            TeamTab current = tab;
            CarProfileSnapshot? car = current == TeamTab.Car && snapshot.Team is not null
                ? session.GetCarProfile()
                : null;
            IReadOnlyList<CircuitOutlookSnapshot>? outlook = current == TeamTab.Calendar && snapshot.Team is not null
                ? session.GetSeasonOutlook()
                : null;
            FinanceOutlookSnapshot? money = current == TeamTab.Finances && snapshot.Team is not null
                ? session.GetFinanceOutlook()
                : null;
            CareerOutlookSnapshot? career = current == TeamTab.History && snapshot.Team is not null
                ? session.GetCareerOutlook()
                : null;
            SponsorOutlookSnapshot? sponsor = current == TeamTab.Sponsors && snapshot.Team is not null
                ? session.GetSponsorOutlook()
                : null;
            StandingsOutlookSnapshot? standings = current == TeamTab.Standings && snapshot.Team is not null
                ? session.GetStandingsOutlook()
                : null;
            var picked = screen.Browse(
                "Team view",
                TeamViewRenderer.Count(snapshot, current, car),
                selectedByTab.TryGetValue(current, out int remembered)
                    ? remembered
                    : TeamViewRenderer.Initial(snapshot, current),
                (index, width) => view.Body(session.GetSnapshot(), current, index, width, screen.BodyRows, car, outlook, money, career, sponsor, standings),
                TeamViewRenderer.Hints(current),
                key => key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.Tab ||
                    TeamViewRenderer.ForKey(key.KeyChar) is not null ||
                    (current == TeamTab.Drivers && char.ToUpperInvariant(key.KeyChar) == 'M') ||
                    (current == TeamTab.Car && char.ToUpperInvariant(key.KeyChar) == 'P'),
                index => TeamViewRenderer.Advice(session.GetSnapshot(), current, index, car, outlook, sponsor, standings));
            if (picked is not var (key, selected))
            {
                tutorial.Complete(TutorialStop.TeamView);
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

            if (TeamViewRenderer.ForKey(key.KeyChar) is TeamTab wanted)
            {
                tab = wanted;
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
                case TeamTab.Calendar when key.Key == ConsoleKey.Enter:
                    CalendarRace(selected);
                    break;
                case TeamTab.Facilities when key.Key == ConsoleKey.Enter:
                    UpgradeFacility(selected);
                    break;
            }
        }
    }

    // Staff: the roster by department, a card for the chosen seat.
    void StaffScreen(int selected = 0)
    {
        var renderer = new StaffRenderer(theme);
        tutorial.Visit(TutorialStop.Staff);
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
                (index, width) => renderer.Roster(session.GetSnapshot(), index, width, screen.BodyRows),
                StaffRenderer.RosterHints,
                key => char.ToUpperInvariant(key.KeyChar) is 'M' or 'F' or 'V',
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
                case 'V':
                    TeamView(TeamTab.Drivers);
                    break;
                case 'M':
                    RoleMarket(role, seat);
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

    // The inbox: an email counts as read once it is on screen; ENTER answers
    // the one under the cursor when it waits for a decision.
    void Inbox()
    {
        var renderer = new InboxRenderer(theme);
        int selected = InboxRenderer.Initial(session.GetSnapshot());
        while (true)
        {
            var picked = screen.Browse(
                InboxRenderer.MenuLabel,
                InboxRenderer.Mails(session.GetSnapshot()).Count,
                selected,
                (index, width) => renderer.Body(session.GetSnapshot(), index, width, screen.BodyRows),
                InboxRenderer.Hints,
                advice: index => InboxRenderer.Advice(session.GetSnapshot(), index),
                shown: MarkRead);
            if (picked is not var (_, row))
            {
                return;
            }

            selected = row;
            GameSnapshot snapshot = session.GetSnapshot();
            MailSnapshot? mail = InboxRenderer.Mails(snapshot).ElementAtOrDefault(row);
            if (mail is not { NeedsReply: true })
            {
                screen.SetStatus("Nothing to answer in this email.");
            }
            else if (mail.Kind == MailKind.Driver)
            {
                DriverOptions(snapshot.Team!.Drivers.ToList().FindIndex(driver => driver.Id == mail.PersonId));
            }
            else if (snapshot.StaffOffer is StaffOfferSnapshot offer)
            {
                List<(string Label, Action Run)> options = OfferAnswers(offer, "Hire a replacement from the Staff market.");
                options.Add(("Answer later", () => { }));
                StaffSnapshot? member = snapshot.Team!.Staff.FirstOrDefault(item => item.Id == offer.StaffId);
                int? answer = screen.Choose(
                    $"Answer {offer.StaffName}",
                    options.Select(option => option.Label).ToArray(),
                    detail: $"{StaffRules.Role(offer.Role).Name}, rating {member?.Rating}, on {CarPartsRenderer.Money(offer.CurrentSalary)} a race now.");
                if (answer is int chosen)
                {
                    options[chosen].Run();
                }
            }
        }
    }

    // Reading alone never makes Exit ask about saving: a career with nothing
    // else to save is saved again with the email read.
    void MarkRead(int index)
    {
        if (InboxRenderer.Mails(session.GetSnapshot()).ElementAtOrDefault(index) is not { Read: false } mail)
        {
            return;
        }

        bool saved = GameStore.Serialize(session.State) == lastSaved;
        session.Execute(new ReadMailCommand(mail.Id));
        if (saved)
        {
            SaveCareer();
        }
    }

    // The two answers to a rival's offer, for the staff screen and the inbox.
    List<(string Label, Action Run)> OfferAnswers(StaffOfferSnapshot offer, string replace) => new()
    {
        ($"Match {offer.RivalTeam}: pay {CarPartsRenderer.Money(offer.OfferedSalary)} a race", () => Report(
            session.Execute(new AnswerStaffOfferCommand(true)),
            $"{offer.StaffName} stays on {CarPartsRenderer.Money(offer.OfferedSalary)} a race.",
            "Unable to match the offer.")),
        ($"Let {offer.StaffName} go: {offer.RivalTeam} pay {CarPartsRenderer.Money(offer.ReleaseFee)}", () => Report(
            session.Execute(new AnswerStaffOfferCommand(false)),
            $"{offer.StaffName} leaves for {offer.RivalTeam}. {replace}",
            "Unable to answer the offer."))
    };

    void StaffOptions(GameSnapshot snapshot, StaffSnapshot? member, string role, int seat)
    {
        if (member is null)
        {
            RoleMarket(role, seat);
            return;
        }

        var options = new List<(string Label, Action Run)>();
        if (snapshot.StaffOffer is StaffOfferSnapshot offer && offer.StaffId == member.Id)
        {
            options.AddRange(OfferAnswers(offer, "Hire a replacement from the market (M)."));
        }

        options.Add(("Find a replacement in the market", () => RoleMarket(role, seat)));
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

    // The staff market's front page: every role with its best upgrade. ENTER
    // opens the role's candidates; signing someone comes back here.
    void StaffMarket()
    {
        var renderer = new StaffRenderer(theme);
        int role = 0;
        while (screen.Browse(
            "Staff market",
            StaffRules.Roles.Count,
            role,
            (index, width) => renderer.Overview(session.GetSnapshot(), index, width, screen.BodyRows),
            StaffRenderer.OverviewHints) is (_, int picked))
        {
            role = picked;
            RoleMarket(StaffRules.Roles[role].Name);
        }
    }

    // The candidates for one role: LEFT/RIGHT for another role, UP/DOWN for a
    // candidate. Closes once someone signs.
    void RoleMarket(string role, int seat = 0)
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
                (index, width) => renderer.Market(session.GetSnapshot(), current, index, currentSeat, width, screen.BodyRows),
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

    // The rival teams: one at a time, with a card for the chosen person. Any
    // of their staff can be made an offer from here.
    void RivalTeams()
    {
        var renderer = new RivalTeamsRenderer(theme);
        int team = 0;
        int selected = 0;
        while (true)
        {
            int current = team;
            var picked = screen.Browse(
                RivalTeamsRenderer.MenuLabel,
                RivalTeamsRenderer.Count(session.GetSnapshot(), current),
                selected,
                (index, width) => renderer.Body(session.GetSnapshot(), current, index, width),
                RivalTeamsRenderer.Hints,
                key => key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.Tab);
            if (picked is not var (key, row))
            {
                return;
            }

            // The row is kept, so LEFT/RIGHT compares one seat across teams.
            selected = row;
            GameSnapshot snapshot = session.GetSnapshot();
            if (key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.Tab)
            {
                bool back = key.Key == ConsoleKey.LeftArrow ||
                    (key.Key == ConsoleKey.Tab && key.Modifiers.HasFlag(ConsoleModifiers.Shift));
                team = RivalTeamsRenderer.Step(snapshot, current, back ? -1 : 1);
            }
            else if (RivalTeamsRenderer.StaffAt(snapshot, current, row) is StaffCandidateSnapshot member)
            {
                SignStaff(snapshot, member, 0);
            }
            else
            {
                screen.SetStatus("Rivals' drivers are under contract. Free drivers are on the driver market.", StatusKind.Info);
            }
        }
    }

    // Someone you could sign, on the staff market or at any rival.
    StaffCandidateSnapshot? Candidate(Guid id)
    {
        GameSnapshot snapshot = session.GetSnapshot();
        return (snapshot.StaffMarket ?? Array.Empty<StaffCandidateSnapshot>())
            .Concat(RivalTeamsRenderer.Teams(snapshot).SelectMany(rival => rival.Staff))
            .FirstOrDefault(item => item.Id == id);
    }

    // Contract talks with staff: sign at their ask, or offer less and risk a
    // counter or a walk-out.
    bool SignStaff(GameSnapshot snapshot, StaffCandidateSnapshot candidate, int seat)
    {
        if (candidate.ClosedMessage is string closed)
        {
            screen.SetStatus(closed, StatusKind.Warning);
            return false;
        }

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
        string? reply = null;
        while (Candidate(candidate.Id) is StaffCandidateSnapshot current)
        {
            string costs = string.Join(", ", new[]
            {
                fee > 0 ? $"release fee {CarPartsRenderer.Money(fee)} to {current.TeamName}" : null,
                severance > 0 ? $"severance {CarPartsRenderer.Money(severance)} to {outgoing!.Name}" : null,
                $"{CarPartsRenderer.Money(current.AskingSalary)} a race for {StaffRules.ContractRaces} races"
            }.Where(item => item is not null));
            int? answer = screen.Choose(
                $"Sign {current.Name}?",
                new[] { $"Sign for {CarPartsRenderer.Money(current.AskingSalary)} a race", "Offer less", "Not now" },
                detail: (reply is null ? string.Empty : reply + " ") +
                    $"Costs: {costs}." + (outgoing is null ? string.Empty : $" {outgoing.Name} goes to the market."));
            int? salary = null;
            if (answer == 1)
            {
                salary = screen.AskNumber(
                    $"Offer {current.Name} a deal",
                    "Salary per race:",
                    1,
                    1_000_000_000,
                    current.AskingSalary,
                    TalksText.OfferDetail(current.AskingSalary, current.OffersLeft));
                if (salary is null)
                {
                    continue;
                }
            }
            else if (answer != 0)
            {
                return false;
            }

            CommandResult result = session.Execute(new HireStaffCommand(current.Id, seat, salary));
            if (result.Events.OfType<ContractOfferRefusedEvent>().FirstOrDefault() is ContractOfferRefusedEvent refused)
            {
                if (refused.WalkedOut)
                {
                    screen.SetStatus(TalksText.WalkedOut(current.Name), StatusKind.Warning);
                    return false;
                }

                reply = TalksText.Countered(refused);
                continue;
            }

            Report(result, $"{current.Name} joins the team.", "Unable to sign them.");
            return result.Succeeded;
        }

        return false;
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

        bool canExtend = contract.ExtensionSalary > 0 && !session.GetSnapshot().CareerOver;
        bool canRelease = team.Drivers.Count >= 2;
        if (!canExtend && !canRelease)
        {
            screen.SetStatus("Sign a second driver before releasing one.", StatusKind.Warning);
            return;
        }

        var options = new List<string>();
        string extend = $"Extend {driver.Name} by a season at {CarPartsRenderer.Money(contract.ExtensionSalary)} a race";
        string release = $"Release {driver.Name} for {contract.ReleaseFee:C0}";
        if (canExtend)
        {
            options.Add(extend);
        }

        if (canRelease)
        {
            options.Add(release);
        }

        options.Add("Keep");
        int? answer = screen.Choose(
            $"{driver.Name}",
            options,
            detail: $"Deal: {TeamViewRenderer.Deal(contract)}, {contract.RacesLeft} races left at {contract.SalaryPerRace:C0} a race. " +
                $"Deals run at most {CareerRules.MaxContractSeasons} seasons, counting this one. " +
                "After a release, sign a replacement from the market (M) before the next race.");
        if (answer is not int chosen)
        {
            return;
        }

        if (options[chosen] == extend)
        {
            Report(
                session.Execute(new ExtendDriverContractCommand(contract.DriverId, 1)),
                $"{driver.Name} extends by a season at {CarPartsRenderer.Money(contract.ExtensionSalary)} a race.",
                "Unable to extend the contract.");
        }
        else if (options[chosen] == release)
        {
            ReleaseDriver(contract);
        }
    }

    // After the last race: roll the career over into the next season.
    void SetUpNextSeason()
    {
        GameSnapshot snapshot = session.GetSnapshot();
        if (snapshot.Season?.Review is not SeasonReview review || review.CareerOver)
        {
            return;
        }

        string[] ending = snapshot.Team?.DriverContracts?
            .Where(contract => contract.EndsThisSeason)
            .Select(contract => contract.DriverName)
            .ToArray() ?? Array.Empty<string>();
        int? answer = screen.Choose(
            $"Set up season {review.Season + 1}?",
            new[] { $"Set up season {review.Season + 1}", "Not yet" },
            detail: "Deals that end this season run out" +
                (ending.Length > 0 ? $" ({string.Join(", ", ending)})" : string.Empty) +
                ". The car keeps half of its upgrades and starts on new v1 parts; unfinished projects are refunded. " +
                $"{CarPartsRenderer.Money(review.NextSeasonFunding)} of season funding arrives and the board's target becomes P{review.NextConstructorsTarget}.");
        if (answer != 0)
        {
            return;
        }

        CommandResult result = session.Execute(new StartNextSeasonCommand());
        if (result.Succeeded)
        {
            SaveCareer();
        }

        int drivers = session.State.PlayerTeam?.Drivers.Count ?? 0;
        Report(
            result,
            drivers < 2
                ? $"Season {review.Season + 1} is set up and saved. Sign {(drivers == 1 ? "a driver" : "two drivers")} in Driver market, then start the season."
                : $"Season {review.Season + 1} is set up and saved. Start the season when you are ready.",
            "Unable to set up the next season.");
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
                (index, width) => renderer.Body(session.GetSnapshot(), index, width, screen.BodyRows),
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

            if (snapshot.MaximumContractSeasons <= 0)
            {
                screen.SetStatus("The season is over: set up the next season before signing drivers.", StatusKind.Warning);
                continue;
            }

            // With a seat still empty, the market stays open for the second driver.
            if (SignDriver(snapshot, drivers[index]) && DriverMarketRenderer.SeatsFull(session.GetSnapshot()))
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
        if (facility.NextUpgradeCost == 0)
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
            CommandResult started = session.Execute(new StartPartProjectCommand(pick.Part, pick.SpecId));
            Report(started, $"{spec} in development: ready in {node.BuildRaces} races.", "Unable to start the project.");
            if (started.Succeeded)
            {
                tutorial.Complete(TutorialStop.Development);
            }
        }
    }

    void CarAndParts(int selected = 0)
    {
        var renderer = new CarPartsRenderer(theme);
        string carName = CarProfile.CarName(session.GetSnapshot().Team!.Name, session.State.SeasonNumber);
        tutorial.Visit(TutorialStop.Parts);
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
                CommandResult replaced = session.Execute(new ReplacePartCommand(part.Part));
                Report(replaced, $"New {name} fitted.", "Unable to replace the part.");
                if (replaced.Succeeded)
                {
                    tutorial.Complete(TutorialStop.Parts);
                }
            }
        }
    }

    void PartTree(CarPart part, CarPartsRenderer renderer)
    {
        CarPart[] allParts = CarDevelopment.AllParts.ToArray();
        tutorial.VisitDevelopment(session.GetSnapshot().Team!.Development!.Projects.Count > 0);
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
                CommandResult started = session.Execute(new StartPartProjectCommand(part, spec.Id));
                Report(
                    started,
                    $"{tree.Name} {spec.Id} {spec.Name} in development: ready in {spec.BuildRaces} races.",
                    "Unable to start the project.");
                if (started.Succeeded)
                {
                    tutorial.Complete(TutorialStop.Development);
                }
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

    // Contract talks with a free agent: pick the length, then offer a salary
    // until they sign, walk out, or the player backs off with ESC.
    bool SignDriver(GameSnapshot market, DriverMarketSnapshot candidate)
    {
        if (candidate.ClosedMessage is string closed)
        {
            screen.SetStatus(closed, StatusKind.Warning);
            return false;
        }

        string title = $"Offer {candidate.Name} a deal";
        string about = $"{candidate.Name}: pace {candidate.Pace}, potential " +
            $"{candidate.Potential.Minimum}-{candidate.Potential.Maximum}.";
        int? seasons = screen.AskNumber(
            title,
            "Contract length, in seasons (1 runs to the end of this one):",
            1,
            market.MaximumContractSeasons,
            Math.Min(2, market.MaximumContractSeasons),
            about);
        if (seasons is null)
        {
            return false;
        }

        string answer = about;
        while (session.GetSnapshot().DriverMarket?.FirstOrDefault(driver => driver.Id == candidate.Id) is DriverMarketSnapshot current)
        {
            int asking = DriverMarketRenderer.Asking(current);
            int? salary = screen.AskNumber(
                title,
                "Salary per race:",
                1,
                1_000_000_000,
                asking,
                $"{answer} {TalksText.OfferDetail(asking, current.OffersLeft)}");
            if (salary is null)
            {
                return false;
            }

            CommandResult result = session.Execute(new SignDriverCommand(candidate.Id, salary.Value, seasons.Value));
            if (result.Events.OfType<ContractOfferRefusedEvent>().FirstOrDefault() is ContractOfferRefusedEvent refused)
            {
                if (refused.WalkedOut)
                {
                    screen.SetStatus(TalksText.WalkedOut(candidate.Name), StatusKind.Warning);
                    return false;
                }

                answer = TalksText.Countered(refused);
                continue;
            }

            Report(
                result,
                $"Signed {candidate.Name}: {salary:C0} per race for {CareerRules.Seasons(seasons.Value)}.",
                "Unable to sign driver.");
            return result.Succeeded;
        }

        return false;
    }

    // A practice or qualifying session. With a rehearsal it runs on the
    // tutorial's copy of the career: tips on screen, nothing saved.
    async Task RunTrackSessionAsync(SessionKind kind, bool live, GameSession? rehearsal = null)
    {
        GameSession target = rehearsal ?? session;
        string name = kind == SessionKind.Practice ? "practice" : "qualifying";
        TrackSession track;
        try
        {
            track = target.CreateTrackSession(kind, simulate: !live);
        }
        catch (InvalidOperationException exception)
        {
            screen.SetStatus(exception.Message, StatusKind.Warning);
            return;
        }

        Season season = target.State.Season!;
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
                target.State.PlayerTeam!.Name,
                circuit,
                theme,
                helpContent,
                tutorial: rehearsal is null
                    ? null
                    : new PaddockMaster.Cli.RaceDisplay.Tutorial.RaceTutorial(kind == SessionKind.Practice
                        ? FirstSessionTutorial.PracticeSteps()
                        : FirstSessionTutorial.QualifyingSteps()));
            if (pixels is not null)
            {
                PixelConsole.Ask(pixels);
            }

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

        CommandResult result = target.Execute(new RunTrackSessionCommand(
            kind,
            Simulate: !live,
            Commands: live ? track.CommandHistory : null));
        if (!result.Succeeded)
        {
            screen.SetStatus(result.Error ?? $"Unable to record {name}.", StatusKind.Warning);
            return;
        }

        WeekendState weekend = target.CurrentWeekend()!;
        if (kind == SessionKind.Qualifying &&
            !track.Grid().Select(slot => slot.DriverName).SequenceEqual(weekend.Grid!.Select(slot => slot.DriverName)))
        {
            throw new InvalidOperationException("The qualifying shown differs from the recorded grid.");
        }

        TrackSessionCompletedEvent done = result.Events.OfType<TrackSessionCompletedEvent>().Single();
        string places = string.Join(" and ", done.PlayerPositions.Select(position => $"P{position}"));
        string title = $"{(kind == SessionKind.Practice ? "Practice" : "Qualifying")} · {circuit}";
        if (rehearsal is not null)
        {
            tutorial.Complete(kind == SessionKind.Practice ? TutorialStop.Practice : TutorialStop.Qualifying);
            screen.SetStatus(kind == SessionKind.Practice
                ? $"Tutorial practice done: {places} on the timesheet. Next: {FirstSessionTutorial.TryQualifying}."
                : $"Tutorial qualifying done: you start {places}. Next: {FirstSessionTutorial.TryRace}.", StatusKind.Good);
            screen.ShowPage(
                "Tutorial " + title,
                SessionResultsRenderer.Build(track.GetSnapshot(), target.State.PlayerTeam!.Name, theme));
            return;
        }

        SaveCareer();
        screen.SetStatus(kind == SessionKind.Practice
            ? $"Practice done: {places} on the timesheet, setup {string.Join("% / ", weekend.Cars.Select(car => car.Setup))}%. Autosaved."
            : $"Qualifying done: you start {places}. Autosaved.", StatusKind.Good);
        screen.ShowPage(title, SessionResultsRenderer.Build(track.GetSnapshot(), session.State.PlayerTeam!.Name, theme));
    }

    // A race of the season in progress: what happened, the cars, the rivals and every order given.
    void RaceSummary(GameSession target, int eventIndex)
    {
        GameSnapshot snapshot = target.GetSnapshot();
        SeasonEventSnapshot raced = snapshot.Season!.Calendar[eventIndex];
        string team = snapshot.Team!.Name;
        if (raced.Report is RaceReport report)
        {
            RaceSummaryScreen.Run(
                AnsiConsole.Console,
                new ConsoleKeyReader(),
                theme,
                new RaceSummaryRenderer(theme, report, team, raced.Name),
                saveSetup: target != session
                    ? null // The tutorial's copy of the career is thrown away.
                    : car =>
                    {
                        CommandResult saved = session.Execute(new SaveCarSetupCommand(car.Car.DriverName, eventIndex));
                        if (saved.Succeeded)
                        {
                            SaveCareer();
                        }

                        return saved.Succeeded ? $"saved for {raced.Name}" : saved.Error!;
                    });
        }
        else if (raced.Results is not null)
        {
            // Run before summaries were kept: the result is all there is.
            screen.ShowPage($"Results · {raced.Name}", SeasonRaceResultsRenderer.Build(raced.Results, team, theme));
        }
    }

    void CalendarRace(int selected)
    {
        GameSnapshot snapshot = session.GetSnapshot();
        IReadOnlyList<CalendarSnapshot> seasons = CalendarView.Seasons(snapshot);
        (int seasonIndex, int round) = CalendarView.Locate(seasons, selected);
        if (seasons.Count == 0 || seasons[seasonIndex].Rows[round].Status != CalendarStatus.Done)
        {
            screen.SetStatus("That race has not been run yet.", StatusKind.Info);
        }
        else if (snapshot.Season is null || seasonIndex != seasons.Count - 1)
        {
            screen.SetStatus("Race summaries are kept for the season in progress only.", StatusKind.Info);
        }
        else
        {
            RaceSummary(session, round);
        }
    }

    // The race. With a rehearsal it is the tutorial's race: the pit-wall
    // lessons on screen, results shown but never recorded in the career.
    async Task RunSeasonRaceAsync(GameSession? rehearsal = null)
    {
        GameSession target = rehearsal ?? session;
        SeasonEvent upcoming = target.State.Season!.Calendar[target.State.Season.CurrentEventIndex];
        if (upcoming.Weekend?.Grid is null && target.GetTrackSessionValidationError(SessionKind.Qualifying) is null)
        {
            // No qualifying run: the team sets a grid first.
            target.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true));
        }

        // The tutorial has lessons on the strategy screen too; its plans are never saved.
        if (target.GetStrategyBoard() is not null)
        {
            GameState beforePlans = target.State;
            bool go = RaceStrategyScreen.Run(AnsiConsole.Console, new ConsoleKeyReader(), theme, target,
                tutorial: rehearsal is null ? null : new PaddockMaster.Cli.RaceDisplay.Tutorial.StrategyTutorial());
            if (rehearsal is null && !ReferenceEquals(target.State, beforePlans))
            {
                SaveCareer();
            }

            if (!go)
            {
                screen.SetStatus("The grid is waiting: start the race when you are ready.", StatusKind.Info);
                return;
            }
        }

        Season season = target.State.Season!;
        string eventName = season.Calendar[season.CurrentEventIndex].Name;
        RaceSimulation race;
        try
        {
            race = target.CreateCurrentSeasonRaceSimulation();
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

        Team playerTeam = target.State.PlayerTeam!;
        CommentaryService commentary = CommentaryService.Load(
            Path.Combine(AppContext.BaseDirectory, "content", "commentary.json"),
            target.State.Seed);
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
            help: helpContent,
            tutorial: rehearsal is null
                ? null
                : new PaddockMaster.Cli.RaceDisplay.Tutorial.RaceTutorial());
        ClearScreen();
        await raceHost.RunUntilInterruptedAsync(speedMultiplier);

        // Leaving early is a DNF for both cars, never a free re-roll.
        bool retired = !raceDisplaySession.IsFinished;
        if (retired)
        {
            raceDisplaySession.RetirePlayerCarsAndFinish();
        }

        CommandResult completed = target.Execute(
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

        if (rehearsal is not null)
        {
            tutorial.Complete(TutorialStop.Race);
            screen.SetStatus(
                "Tutorial complete. The season's own weekend is open: Practice, Qualifying, then the race.",
                StatusKind.Good);
            RaceSummary(target, target.State.Season!.CurrentEventIndex);
            return;
        }

        SaveCareer();
        if (retired)
        {
            screen.SetStatus($"You left {eventName}: both cars retired (DNF). Autosaved.", StatusKind.Warning);
            RaceSummary(target, target.State.Season!.CurrentEventIndex);
            return;
        }

        int points = raceCompleted.Results
            .Where(result => result.TeamName == playerTeam.Name)
            .Sum(result => SeasonEngine.GetPoints(result.Position));
        screen.SetStatus($"Chequered flag. {points} points for the team. Autosaved.", StatusKind.Good);
        RaceSummary(target, target.State.Season!.CurrentEventIndex);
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
