using System.Text.Json.Nodes;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

/// <summary>One Team HQ menu, screens that use the window, and markets that are easy to compare.</summary>
public sealed class TeamScreensTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"paddock-team-screens-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    // ---- One menu --------------------------------------------------------

    [Fact]
    public void TheMenuKeepsItsColumnsAndItemsInEveryPhase()
    {
        GameSession session = CreateSession();
        var menus = new List<string>();
        void Look()
        {
            List<MenuItem> items = HomeMenu.Build(session);
            HomeLayout layout = HomeLayout.From(items);
            Assert.Equal(new[] { "SEASON", "TEAM", "CAR", "OFFICE" }, layout.Columns.Select(column => column.Name));
            menus.Add(string.Join('|', layout.Columns.Skip(1).SelectMany(column => column.Items).Select(index => items[index].Label)));
        }

        Look();
        Run(session, new AdvancePhaseCommand(GamePhase.Management));
        Look();
        Run(session, new StartSeasonCommand(8, 8));
        Look();
        Run(session, new CompleteCurrentSeasonRaceCommand());
        Look();
        Run(session, new AdvanceToNextSeasonEventCommand());
        Look();

        Assert.Single(menus.Distinct());
        // One way to each screen: what the team view and the staff screen show is not listed again.
        Assert.DoesNotContain(HomeMenu.Build(session), item => item.Label is "Drivers" or "Standings" or "Finances" or "Calendar" or "Back to factory");
    }

    [Fact]
    public void WhatCannotBeUsedYetIsLockedAndSaysWhy()
    {
        GameSession session = CreateSession();
        Assert.Equal(HomeMenu.SetUpLabel, Primary(session));
        Assert.All(new[] { "Driver market", "Staff market", "Car & parts", "Facilities", "Circuit guide", "Car setup" }, label =>
            Assert.Equal("Set up your team first.", Item(session, label).Locked));

        Run(session, new AdvancePhaseCommand(GamePhase.Management));
        Assert.All(new[] { "Driver market", "Staff market", "Car & parts", "Facilities" }, label => Assert.Null(Item(session, label).Locked));
        Assert.Equal("Opens at the next race weekend.", Item(session, "Car setup").Locked);
        Assert.Equal("Opens after your first race.", Item(session, "Race summary").Locked);

        Run(session, new StartSeasonCommand(8, 8));
        Assert.All(new[] { "Driver market", "Facilities", "Circuit guide", "Car setup" }, label => Assert.Null(Item(session, label).Locked));
    }

    [Fact]
    public void WithoutTwoDriversTheMainActionIsToSignOne()
    {
        GameSession session = CreateSeason(races: 0);
        Run(session, new ReleaseDriverCommand(session.State.PlayerTeam!.Drivers[0].Id));

        Assert.Equal(HomeMenu.SignDriverLabel, Primary(session));
        Assert.Equal("You need two drivers to race: sign one first.", Item(session, "Practice").Locked);
    }

    [Fact]
    public void TheItemUnderTheCursorIsExplainedOnTheStatusLine()
    {
        GameSession session = CreateSeason(races: 0);
        List<MenuItem> items = HomeMenu.Build(session);
        string text = Text(Home(session, 80, 24, ConsoleKey.DownArrow, ConsoleKey.DownArrow));

        Assert.Contains("Opens after your first race.", text);
        Assert.Contains("Inbox: emails from your team", Text(Home(session, 80, 24, ConsoleKey.LeftArrow)));
        Assert.Contains("Race length: now half distance", Text(Home(session, 80, 24, ConsoleKey.LeftArrow, ConsoleKey.DownArrow)));
        Assert.All(items.Where(item => item.Detail is not null), item => Assert.InRange($"{item.Label}: {item.Detail}".Length, 1, 76));
    }

    [Fact]
    public void ASaveLeftAtTheFactoryInMidSeasonOpensItsWeekend()
    {
        GameSession session = CreateSeason(races: 1);
        Run(session, new AdvancePhaseCommand(GamePhase.Management));
        Assert.Equal(GamePhase.RaceWeekend, Reload(session).State.Phase);

        Run(session, new AdvancePhaseCommand(GamePhase.RaceWeekend));
        Run(session, new CompleteCurrentSeasonRaceCommand());
        Run(session, new AdvancePhaseCommand(GamePhase.Management));
        Assert.Equal(GamePhase.BetweenRaces, Reload(session).State.Phase);

        GameSession before = CreateSession();
        Run(before, new AdvancePhaseCommand(GamePhase.Management));
        Assert.Equal(GamePhase.Management, Reload(before).State.Phase);
    }

    // ---- Team HQ ---------------------------------------------------------

    [Theory]
    [InlineData(80, 24, false)]
    [InlineData(80, 40, true)]
    [InlineData(100, 33, true)]
    [InlineData(126, 44, true)]
    [InlineData(160, 61, true)]
    public void ATallerWindowShowsTheNextTrackAndTheCarAboveTheMenu(int width, int height, bool extras)
    {
        GameSession session = CreateSeason(races: 1);

        string[] frame = Home(session, width, height);

        Assert.Equal(height - 1, frame.Length);
        Assert.All(frame, line => Assert.Equal(width, line.Length));
        string text = Text(frame);
        Assert.Equal(extras, text.Contains("NEXT TRACK · MONZA"));
        Assert.Equal(extras, text.Contains("YOUR CAR"));
        Assert.All(HomeMenu.Build(session).Where(item => item.Label != "Practice"), item => Assert.Contains(item.Label, text));
        if (extras)
        {
            // At most a third of the window is left empty.
            Assert.InRange(frame.Count(line => line.Trim('║', ' ').Length == 0), 0, height / 3);
        }
    }

    [Fact]
    public void AfterARaceTheNextEventIsTheNextRound()
    {
        GameSession session = CreateSeason(races: 0);
        Run(session, new CompleteCurrentSeasonRaceCommand());

        string text = Text(Home(session, 80, 24));

        Assert.Contains("ROUND 2 OF 10 · MONZA", text);
        Assert.Contains("SILVERSTONE DONE", text);
        Assert.Equal(1, session.NextRaceIndex);
        // The forecast on this screen is the one the circuit guide gives.
        SessionForecast race = session.GetWeekendForecast().Single(item => item.Session == "Race");
        Assert.Equal(race, session.GetSnapshot().Season!.Calendar[1].RaceForecast);
        Run(session, new AdvanceToNextSeasonEventCommand());
        Assert.Equal(race, session.GetWeekendForecast().Single(item => item.Session == "Race"));
    }

    [Fact]
    public void NothingIsAtRiskAndNobodyHasAPlaceBeforeTheFirstRace()
    {
        GameSession session = CreateSeason(races: 0);

        string home = Text(Home(session, 80, 24));
        Assert.Contains("target top 6", home);
        Assert.DoesNotContain("at risk", home);
        Assert.Contains("places count from the first race", home);

        string sponsors = Text(Tab(session, TeamTab.Sponsors, 80, 24));
        Assert.Contains("target: top 6", sponsors);
        Assert.Contains("no races yet", sponsors);
        Assert.DoesNotContain("not met", sponsors);
        Assert.DoesNotContain("short", sponsors);

        string standings = Text(Tab(session, TeamTab.Standings, 80, 24));
        Assert.DoesNotMatch(@"║\s+1 ", standings);
        Assert.Contains("Places count from the first race.", standings);
        Assert.DoesNotMatch(@"PTS\s+0 · P\d", Text(Tab(session, TeamTab.Drivers, 80, 24)));

        Run(session, new CompleteCurrentSeasonRaceCommand());
        Assert.Matches(@"║\s+1 ", Text(Tab(session, TeamTab.Standings, 80, 24)));
        Assert.DoesNotContain("target: top 6", Text(Tab(session, TeamTab.Sponsors, 80, 24)));
    }

    [Theory]
    [InlineData(0, "CAN'T PAY FOR NEXT RACE", "can't pay for the next.")]
    [InlineData(1, "MONEY FOR 1 MORE RACE", "money for 1 more.")]
    [InlineData(3, "MONEY FOR 3 MORE RACES", "money for 3 more.")]
    [InlineData(4, null, null)]
    public void MoneyRunningOutIsTheMainMessage(int races, string? title, string? message)
    {
        GameSession session = CreateSeason(races: 1);
        GameSnapshot snapshot = session.GetSnapshot();
        FinanceSnapshot finances = snapshot.Team!.Finances!;
        const int Loss = 2_000_000;
        GameSnapshot broke = snapshot with
        {
            StaffOffer = null,
            Team = snapshot.Team with
            {
                Budget = Loss * races + 1_000,
                Finances = finances with { Season = finances.Season! with { Net = -Loss, RacesCovered = races } }
            }
        };

        string text = Text(Home(session, 80, 24, () => broke));

        if (title is null)
        {
            Assert.Contains("BUDGET", text);
            Assert.DoesNotContain("You lose", text);
            return;
        }

        Assert.Contains($"┏━ {title}", text);
        Assert.Contains($"You lose {CarPartsRenderer.Money(Loss)} a race", text);
        Assert.Contains(message!, text);
        Assert.Contains("Cut costs: V, FINANCES.", text);
    }

    [Fact]
    public void TheTeamNameIsShownTheWayItWasTyped()
    {
        GameSession session = CreateSession("apex racing gp");

        Assert.Contains("apex racing gp", Home(session, 80, 24)[1]);
    }

    [Fact]
    public void ANewRaceLengthSaysWhichRoundItStartsWith()
    {
        GameSession session = CreateSession();
        Run(session, new AdvancePhaseCommand(GamePhase.Management));
        Run(session, new SetRaceLengthCommand(RaceLength.Short));
        Assert.Equal("Races now run short, 20 laps. Autosaved.", HomeMenu.LengthChanged(session));
        Run(session, new SetRaceLengthCommand(RaceLength.Half));
        Run(session, new StartSeasonCommand(8, 8));
        Assert.Equal(1, session.RaceLengthFromRound);

        Run(session, new RunTrackSessionCommand(SessionKind.Practice, Simulate: true));
        Run(session, new SetRaceLengthCommand(RaceLength.Full));

        Assert.Equal(2, session.RaceLengthFromRound);
        Assert.Equal("From round 2: official distance. Silverstone keeps its 26 laps. Autosaved.", HomeMenu.LengthChanged(session));
        Assert.InRange(HomeMenu.LengthChanged(session).Length, 1, 76);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void TheWholeMenuFitsBesideTheTutorialCardInTheSmallestWindow(int stepsDone)
    {
        GameSession session = CreateSeason(races: 0);
        var tutorial = new FirstSessionTutorial(new TutorialProgress(Started: true, Done: Enumerable.Range(1, stepsDone).ToArray()));
        var console = new TestConsole().Width(80).Height(24);
        var screen = new ManagementScreen(console, new Keys(), new Theme(), session.GetSnapshot, animate: false, sleep: _ => { })
        {
            Tutorial = title => tutorial.TipFor(title)
        };
        List<MenuItem> items = HomeMenu.Build(session, tutorial);

        screen.Home(items, key => key.Key == ConsoleKey.Escape ? "done" : null);

        string[] frame = LastFrame(console.Output);
        AssertFits(frame, 80, 24);
        string text = Text(frame);
        // The main action is on the green bar in capitals; with every session locked there is none.
        int? primary = HomeLayout.From(items).Primary;
        Assert.All(items.Where((_, index) => index != primary), item => Assert.Contains(item.Label, text));
    }

    [Fact]
    public void ARivalDriversPotentialIsSpelledOutWhereThereIsRoom()
    {
        GameSession session = CreateSeason(races: 0);
        string Rivals(int width) => Text(Browse(session, "Rival teams", RivalTeamsRenderer.Count(session.GetSnapshot(), 0), 0, width, 32,
            (index, inner, _) => new RivalTeamsRenderer(new Theme()).Body(session.GetSnapshot(), 0, index, inner), RivalTeamsRenderer.Hints));

        Assert.Contains("POT ", Rivals(80));
        Assert.Matches(@"POTENTIAL \d+-\d+", Rivals(100));
    }

    // ---- Team view -------------------------------------------------------

    public static TheoryData<TeamTab, int, int> EveryTabAndSize()
    {
        var data = new TheoryData<TeamTab, int, int>();
        foreach (TeamTab tab in TeamViewRenderer.Tabs)
        {
            data.Add(tab, 100, 32);
            data.Add(tab, 126, 44);
            data.Add(tab, 160, 61);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryTabAndSize))]
    public void EveryTabFitsTallerAndWiderWindows(TeamTab tab, int width, int height)
    {
        string[] frame = Tab(CreateSeason(races: 2), tab, width, height);

        Assert.Equal(height - 1, frame.Length);
        Assert.All(frame, line => Assert.Equal(width, line.Length));
    }

    [Fact]
    public void ANumberKeyOpensItsTab()
    {
        Assert.Equal(8, TeamViewRenderer.Tabs.Count);
        Assert.Equal(TeamTab.Drivers, TeamViewRenderer.ForKey('1'));
        Assert.Equal(TeamTab.Finances, TeamViewRenderer.ForKey('4'));
        Assert.Equal(TeamTab.History, TeamViewRenderer.ForKey('8'));
        Assert.Null(TeamViewRenderer.ForKey('9'));
        Assert.Null(TeamViewRenderer.ForKey('0'));
        Assert.All(TeamViewRenderer.Tabs, tab => Assert.InRange(TeamViewRenderer.Hints(tab).Length, 1, 76));
    }

    [Fact]
    public void TallerDriversAndSponsorsPagesUseTheRoom()
    {
        GameSession session = CreateSeason(races: 2);

        string drivers = Text(Tab(session, TeamTab.Drivers, 100, 40));
        Assert.Contains("POTENTIAL", drivers);
        Assert.Contains("RELEASE FEE", drivers);
        Assert.Contains("SEASON RACE BY RACE", drivers);
        Assert.Contains("QUICKEST FREE DRIVERS", drivers);

        string sponsors = Text(Tab(session, TeamTab.Sponsors, 100, 40));
        Assert.Contains($"target P{session.State.Season!.ConstructorsTargetPosition}", sponsors);
        Assert.All(session.State.Season.ConstructorStandings, team => Assert.Contains(team.Name, sponsors));
    }

    [Fact]
    public void StandingsGiveNamesTheSpareWidth()
    {
        GameSession session = CreateSeason(races: 1);
        string text = Text(Tab(session, TeamTab.Standings, 126, 44));

        Assert.All(session.State.Season!.DriverStandings, driver => Assert.Contains($"{driver.Name} ", text));
        Assert.All(session.State.Season.ConstructorStandings, team => Assert.Contains($"{team.Name} ", text));
        Assert.DoesNotContain("…", text);
    }

    // ---- Markets ---------------------------------------------------------

    [Fact]
    public void TheDriverMarketIsSortedByPaceAndShowsEveryDriverItCan()
    {
        GameSession session = CreateSeason(races: 0);
        IReadOnlyList<DriverMarketSnapshot> drivers = DriverMarketRenderer.Drivers(session.GetSnapshot());
        Assert.Equal(drivers.Select(driver => driver.Pace).OrderDescending(), drivers.Select(driver => driver.Pace));
        Assert.Equal(session.GetSnapshot().DriverMarket!.Count, drivers.Count);
        Assert.InRange(drivers.Count, 16, 40);

        string[] tall = DriverMarket(session, 0, 100, 55);
        AssertFits(tall, 100, 55);
        Assert.All(drivers, driver => Assert.Contains($"{driver.Name} ", Text(tall)));
        Assert.DoesNotContain(" more ", Text(tall));
        Assert.Contains("VS YOURS", Text(tall));
        Assert.Contains("YOUR DRIVERS", Text(tall));

        // At 80x24 the list is cut, and says how much of it is out of sight.
        for (int selected = 0; selected < drivers.Count; selected++)
        {
            string[] frame = DriverMarket(session, selected, 80, 24);
            AssertFits(frame, 80, 24);
            string text = Text(frame);
            Assert.Contains($"║ {drivers[selected].Name}", text.Replace("║  ", "║ "));
            int above = More(text, '▲');
            int below = More(text, '▼');
            int shown = drivers.Count(driver => text.Contains($"║  {driver.Name} "));
            Assert.Equal(drivers.Count, above + shown + below);
        }
    }

    [Fact]
    public void TheStaffMarketOpensOnEveryRoleWithItsBestUpgrade()
    {
        GameSession session = CreateSeason(races: 0);
        GameSnapshot snapshot = session.GetSnapshot();
        var renderer = new StaffRenderer(new Theme());

        string[] frame = Browse(session, "Staff market", StaffRules.Roles.Count, 3, 80, 24,
            (index, width, height) => renderer.Overview(session.GetSnapshot(), index, width, height), StaffRenderer.OverviewHints);

        AssertFits(frame, 80, 24);
        string text = Text(frame);
        for (int role = 0; role < StaffRules.Roles.Count; role++)
        {
            string row = Assert.Single(frame, line => line.StartsWith($"║  {StaffRules.Roles[role].Short} ", StringComparison.Ordinal));
            int now = snapshot.Team!.Staff.Where(member => member.Role == StaffRules.Roles[role].Name).Min(member => member.Rating);
            StaffCandidateSnapshot? best = StaffRenderer.BestUpgrade(snapshot, role);
            Assert.Contains(now.ToString(), row);
            if (best is null)
            {
                Assert.Contains("none better", row);
                Assert.DoesNotContain(StaffRenderer.Candidates(snapshot, role), candidate => candidate.CanTalk && candidate.ShownRating > now);
            }
            else
            {
                Assert.Equal(StaffRenderer.Candidates(snapshot, role).Where(candidate => candidate.CanTalk).Max(candidate => candidate.ShownRating), best.ShownRating);
                Assert.Contains($"{best.ShownRating} +{best.ShownRating - now}", row);
            }
        }

        Assert.Contains("PAY NOW", text);
        // A taller window lists the chosen role's candidates under the roles.
        string tall = Text(Browse(session, "Staff market", StaffRules.Roles.Count, 3, 100, 40,
            (index, width, height) => renderer.Overview(session.GetSnapshot(), index, width, height), StaffRenderer.OverviewHints));
        Assert.All(StaffRenderer.Candidates(snapshot, 3), candidate => Assert.Contains(candidate.Name, tall));
    }

    [Fact]
    public void AnEmptySeatIsVacantOnTheOverviewAndNobodyIsReplaced()
    {
        GameSession session = CreateSeason(races: 0);
        int role = StaffRules.Roles.ToList().FindIndex(item => item.Name == StaffRules.RaceEngineer);
        StaffSnapshot leaving = session.GetSnapshot().Team!.Staff.First(member => member.Role == StaffRules.RaceEngineer);
        Run(session, new FireStaffCommand(leaving.Id));

        IReadOnlyList<string> lines = new StaffRenderer(new Theme()).Overview(session.GetSnapshot(), 0, 76);

        Assert.Contains("vacant", Markup.Remove(lines[3 + role]));
        StaffCandidateSnapshot best = StaffRenderer.BestUpgrade(session.GetSnapshot(), role)!;
        Assert.Equal(0, StaffRenderer.SigningCost(session.GetSnapshot().Team!, best, 0).Severance);
    }

    [Theory]
    [InlineData(80, 24, false)]
    [InlineData(100, 40, true)]
    [InlineData(160, 61, true)]
    public void TheStaffScreenListsTheBestUpgradesWhenThereIsRoom(int width, int height, bool room)
    {
        GameSession session = CreateSeason(races: 0);
        var renderer = new StaffRenderer(new Theme());

        string[] frame = Browse(session, "Staff", StaffRenderer.SeatCount, 0, width, height,
            (index, inner, rows) => renderer.Roster(session.GetSnapshot(), index, inner, rows), StaffRenderer.RosterHints);

        AssertFits(frame, width, height);
        Assert.Equal(room, Text(frame).Contains("BEST UPGRADES ON THE MARKET"));
        Assert.Equal(room, Text(frame).Contains(" races  "));
    }

    [Fact]
    public void ARaceEngineersEffectNamesTheCarOfTheEngineerTheyReplace()
    {
        GameSession session = CreateSeason(races: 0);
        int role = StaffRules.Roles.ToList().FindIndex(item => item.Name == StaffRules.RaceEngineer);
        StaffSnapshot weakest = session.GetSnapshot().Team!.Staff
            .Where(member => member.Role == StaffRules.RaceEngineer).MinBy(member => member.Rating)!;

        string text = string.Join('\n', new StaffRenderer(new Theme()).Market(session.GetSnapshot(), role, 0, 0, 76, 18).Select(Markup.Remove));

        Assert.Contains($"Replaces {weakest.Name}", text);
        Assert.Contains($"Car {weakest.Seat} driver", text);
    }

    [Fact]
    public void WithEverySlotTakenTheCarScreenSaysWhenOneIsFree()
    {
        GameSession session = CreateSeason(races: 0);
        var renderer = new CarPartsRenderer(new Theme());
        string Strip() => Markup.Remove(renderer.CarParts(session.GetSnapshot().Team!, 0, 76)[^1]);
        Assert.Contains("START PROJECT", Strip());

        Run(session, new StartPartProjectCommand(CarPart.Floor, "v2a"));
        Run(session, new StartPartProjectCommand(CarPart.Brakes, "v2a"));

        int races = session.State.PlayerTeam!.PartProjects!.Min(project => project.RacesRemaining);
        Assert.Contains($"SLOTS FULL, NEXT FREE IN {races} RACE", Strip());
        Assert.DoesNotContain("START PROJECT", Strip());
    }

    // ---- Names -----------------------------------------------------------

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(2026)]
    public void NoTwoStaffShareAName(int seed)
    {
        GameSession session = GameSession.Create(seed, Pools());
        Run(session, new CreateTeamCommand("Northstar"));
        Run(session, new AdvancePhaseCommand(GamePhase.Management));
        Run(session, new StartSeasonCommand(10, 20));
        AssertUnique(session);
        for (int race = 0; race < 4; race++)
        {
            Run(session, new CompleteCurrentSeasonRaceCommand());
            AssertUnique(session);
            Run(session, new AdvanceToNextSeasonEventCommand());
        }
    }

    [Fact]
    public void AnOlderSaveWithTwoOfANameKeepsYoursAndRenamesTheOther()
    {
        GameSession session = CreateSeason(races: 0);
        string mine = session.State.PlayerTeam!.Staff[3].Name;
        Guid other = session.State.StaffMarket![0].Id;

        GameSession loaded = Reload(session, json => json["StaffMarket"]!.AsArray()[0]!["Name"] = mine);

        Assert.Equal(mine, loaded.State.PlayerTeam!.Staff[3].Name);
        Assert.NotEqual(mine, loaded.State.StaffMarket!.Single(member => member.Id == other).Name);
        AssertUnique(loaded);
        // Loading again changes nothing more.
        Assert.Equal(Names(loaded), Names(Reload(loaded)));
    }

    // ---- Helpers ---------------------------------------------------------

    private static string[] Names(GameSession session) => session.State.AiTeams!
        .Prepend(session.State.PlayerTeam!)
        .SelectMany(team => team.Staff)
        .Concat(session.State.StaffMarket!)
        .Select(member => member.Name)
        .ToArray();

    private static void AssertUnique(GameSession session) =>
        Assert.Empty(Names(session).GroupBy(name => name).Where(group => group.Count() > 1).Select(group => group.Key));

    private GameSession Reload(GameSession session, Action<JsonObject>? change = null)
    {
        var store = new SaveSlotStore(_directory);
        store.Save("Northstar", session.State);
        if (change is not null)
        {
            string path = store.PathFor("Northstar");
            JsonObject json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            change(json);
            File.WriteAllText(path, json.ToJsonString());
        }

        return store.Load("Northstar", Pools());
    }

    private static int More(string text, char arrow) =>
        System.Text.RegularExpressions.Regex.Match(text, $@"{arrow} (\d+) more") is { Success: true } match ? int.Parse(match.Groups[1].Value) : 0;

    private static MenuItem Item(GameSession session, string label) => HomeMenu.Build(session).Single(item => item.Label == label);

    private static string? Primary(GameSession session)
    {
        List<MenuItem> items = HomeMenu.Build(session);
        return HomeLayout.From(items).Primary is int index ? items[index].Label : null;
    }

    private static string Text(string[] frame) => string.Join('\n', frame);

    private static void AssertFits(string[] frame, int width, int height)
    {
        Assert.Equal(height - 1, frame.Length);
        Assert.All(frame, line => Assert.Equal(width, line.Length));
    }

    private static string[] Home(GameSession session, int width, int height, params ConsoleKey[] keys) =>
        Home(session, width, height, session.GetSnapshot, keys);

    private static string[] Home(GameSession session, int width, int height, Func<GameSnapshot> snapshot, params ConsoleKey[] keys)
    {
        var console = new TestConsole().Width(width).Height(height);
        var screen = new ManagementScreen(console, new Keys(keys), new Theme(), snapshot, animate: false, sleep: _ => { });
        screen.Home(HomeMenu.Build(session), key => key.Key == ConsoleKey.Escape ? "done" : null);
        return LastFrame(console.Output);
    }

    private static string[] Tab(GameSession session, TeamTab tab, int width, int height)
    {
        var renderer = new TeamViewRenderer(new Theme());
        CarProfileSnapshot? car = tab == TeamTab.Car ? session.GetCarProfile() : null;
        return Browse(session, "Team view", TeamViewRenderer.Count(session.GetSnapshot(), tab, car), TeamViewRenderer.Initial(session.GetSnapshot(), tab), width, height,
            (index, inner, rows) => renderer.Body(session.GetSnapshot(), tab, index, inner, rows, car),
            TeamViewRenderer.Hints(tab),
            index => TeamViewRenderer.Advice(session.GetSnapshot(), tab, index, car));
    }

    private static string[] DriverMarket(GameSession session, int selected, int width, int height)
    {
        var renderer = new DriverMarketRenderer(new Theme());
        return Browse(session, "Driver market", DriverMarketRenderer.Drivers(session.GetSnapshot()).Count, selected, width, height,
            (index, inner, rows) => renderer.Body(session.GetSnapshot(), index, inner, rows), DriverMarketRenderer.Hints);
    }

    private static string[] Browse(
        GameSession session,
        string title,
        int count,
        int selected,
        int width,
        int height,
        Func<int, int, int, IReadOnlyList<string>> body,
        string hints,
        Func<int, string?>? advice = null)
    {
        var console = new TestConsole().Width(width).Height(height);
        var screen = new ManagementScreen(console, new Keys(), new Theme(), session.GetSnapshot, animate: false, sleep: _ => { });
        screen.Browse(title, count, selected, (index, inner) => body(index, inner, screen.BodyRows), hints, advice: advice);
        return LastFrame(console.Output);
    }

    private static string[] LastFrame(string output)
    {
        output = output.Replace("\r", string.Empty);
        int start = output.LastIndexOf('╔');
        return output[start..(output.IndexOf('╝', start) + 1)].Split('\n');
    }

    private static void Run(GameSession session, GameCommand command)
    {
        CommandResult result = session.Execute(command);
        Assert.True(result.Succeeded, result.Error);
    }

    private static GameSession CreateSession(string team = "Northstar")
    {
        GameSession session = GameSession.Create(2026, Pools());
        Run(session, new CreateTeamCommand(team));
        return session;
    }

    private static GameSession CreateSeason(int races)
    {
        GameSession session = CreateSession();
        Run(session, new AdvancePhaseCommand(GamePhase.Management));
        Run(session, new StartSeasonCommand(8, 8));
        for (int race = 0; race < races; race++)
        {
            Run(session, new CompleteCurrentSeasonRaceCommand());
            Run(session, new AdvanceToNextSeasonEventCommand());
        }

        return session;
    }

    private static NamePools Pools() => new(
        Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
        Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
        Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());

    /// <summary>Presses the keys given, then ESC.</summary>
    private sealed class Keys(params ConsoleKey[] keys) : IKeyReader
    {
        private readonly Queue<ConsoleKey> _keys = new(keys.Append(ConsoleKey.Escape));

        public bool KeyAvailable => _keys.Count > 0;

        public ConsoleKeyInfo ReadKey() => new('\0', _keys.Dequeue(), false, false, false);
    }
}
