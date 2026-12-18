using PaddockMaster.Cli;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class TeamViewTests
{
    [Theory]
    [InlineData(TeamTab.Drivers)]
    [InlineData(TeamTab.Car)]
    [InlineData(TeamTab.Facilities)]
    [InlineData(TeamTab.Finances)]
    [InlineData(TeamTab.Sponsors)]
    [InlineData(TeamTab.Standings)]
    [InlineData(TeamTab.Staff)]
    [InlineData(TeamTab.Calendar)]
    [InlineData(TeamTab.History)]
    public void EveryTabFitsEightyByTwentyFour(TeamTab tab)
    {
        GameSession session = CreateSeasonSession(races: 3);

        string[] frame = Render(session, tab, 0);

        Assert.Equal(23, frame.Length);
        Assert.All(frame, line => Assert.Equal(80, line.Length));
        string text = string.Join('\n', frame);
        Assert.Contains("TEAM VIEW", text);
        Assert.Contains($" {tab.ToString().ToUpperInvariant()} ", text);
    }

    [Fact]
    public void DriversTabShowsFormPointsContractsAndTheMarket()
    {
        GameSession session = CreateSeasonSession(races: 3);
        GameSnapshot snapshot = session.GetSnapshot();

        string[] frame = Render(session, TeamTab.Drivers, 0);
        string text = string.Join('\n', frame);
        Assert.Equal(23, frame.Length);
        Assert.All(frame, line => Assert.Equal(80, line.Length));

        foreach (DriverSnapshot driver in snapshot.Team!.Drivers)
        {
            Assert.Contains($"{driver.Name.ToUpperInvariant()}", text);
        }

        Assert.Contains("FORM", text);
        Assert.Matches(@"(P\d+|DNF)", text);
        Assert.Contains("PTS", text);
        Assert.Contains("DEAL", text);
        Assert.Contains("▀▀▀▀", text);
        Assert.Contains("HEAD TO HEAD", text);
        Assert.Contains("MARKET", text);
    }

    [Fact]
    public void CarTabShowsTheProfileBestTracksAndSuggestedUpgrades()
    {
        GameSession session = CreateSeasonSession(races: 3);
        CarProfileSnapshot car = session.GetCarProfile();

        string[] frame = Render(session, TeamTab.Car, 0);
        string text = string.Join('\n', frame);

        Assert.Equal(23, frame.Length);
        Assert.All(frame, line => Assert.Equal(80, line.Length));
        Assert.Contains($"CAR PROFILE · {car.CarName}", text);
        Assert.Contains("vs avg rank", text);
        foreach (string area in new[] { "Straights", "Fast corners", "Slow corners", "Braking", "Tyre care", "Reliability" })
        {
            Assert.Contains(area, text);
        }

        Assert.Contains("STRONG", text);
        Assert.Contains("WEAK", text);
        Assert.Contains("NEEDS", text);
        Assert.Contains("BEST TRACKS FOR THIS CAR", text);
        Assert.Contains(car.Circuits[0].Code, text);
        Assert.Contains("SUGGESTED UPGRADES", text);
        Assert.NotEmpty(car.Suggestions);
        UpgradeSuggestionSnapshot first = car.Suggestions[0];
        Assert.Contains($"{first.PartName} {first.SpecId}", text);
        Assert.Contains("ENTER develop", text);
        Assert.Contains("P parts", text);
    }

    [Fact]
    public void FinancesTabAveragesPerRaceAndListsRecentMoney()
    {
        GameSession session = CreateSeasonSession(races: 2);
        Assert.True(session.Execute(new ApplyRecurringCostsCommand("Race 2")).Succeeded);

        string text = string.Join('\n', Render(session, TeamTab.Finances, 0));

        Assert.Contains("BALANCE", text);
        Assert.Contains("RACES RUN 2", text);
        Assert.Contains("PER RACE", text);
        Assert.DoesNotContain("Starting budget", text);
        Assert.Contains("Staff", text);
        Assert.Contains("RECENT", text);
        Assert.Contains("Race operations - Race 2", text);
    }

    [Fact]
    public void FinanceSnapshotListsNewestFirstAndTotalsEveryCategory()
    {
        GameSession session = CreateSeasonSession(races: 0);
        Assert.True(session.Execute(new ApplyRecurringCostsCommand("First")).Succeeded);
        Assert.True(session.Execute(new ApplyRecurringCostsCommand("Second")).Succeeded);

        FinanceSnapshot finances = session.GetSnapshot().Team!.Finances!;

        Assert.Equal("Race operations - Second", finances.Transactions[0].Description);
        FinanceCategorySnapshot staff = finances.Categories!.Single(category => category.Category == "Staff");
        Assert.Equal(2 * StaffRules.Wages(session.State.PlayerTeam!), staff.Expense);
        Assert.Equal(
            finances.Balance,
            finances.Categories!.Sum(category => category.Income - category.Expense));
    }

    [Fact]
    public void FacilitiesTabShowsEveryLevelAndWhatTheNextOneCosts()
    {
        GameSession session = CreateSeasonSession(races: 0);

        string text = string.Join('\n', Render(session, TeamTab.Facilities, 0));

        Assert.Contains("Factory", text);
        Assert.Contains("Wind Tunnel", text);
        Assert.Contains("3rd dev slot", text);
        Assert.Contains("builds 1 race faster", text);
        // Money uses the machine's currency, so build the expected text the same way.
        Assert.Contains($"next {CarPartsRenderer.Money(GameSession.FacilityUpgradeCost(1))}", text);
        Assert.Contains("L5", text);
    }

    [Fact]
    public void StandingsTabHighlightsBothTablesAndGivesTheGapAhead()
    {
        GameSession session = CreateSeasonSession(races: 3);

        string text = string.Join('\n', Render(session, TeamTab.Standings, 0));

        Assert.Contains("DRIVER", text);
        Assert.Contains("CONSTRUCTOR", text);
        Assert.Contains("Northstar", text);
        string? advice = TeamViewRenderer.Advice(session.GetSnapshot(), TeamTab.Standings, 0);
        Assert.NotNull(advice);
    }

    [Theory]
    [InlineData(24)]
    [InlineData(30)]
    [InlineData(40)]
    public void StandingsListAsManyDriversAsTheScreenHasRowsFor(int height)
    {
        GameSession session = CreateSeasonSession(races: 3);
        int drivers = session.GetSnapshot().Season!.DriverStandings.Count;
        // The frame takes 6 rows, the tab strip and rule 2, the heading 1.
        int expected = Math.Min(drivers, height - 1 - 5 - 3);

        string[] frame = Render(session, TeamTab.Standings, 0, 120, height);

        Assert.Equal(height - 1, frame.Length);
        int rows = frame.Count(line => System.Text.RegularExpressions.Regex.IsMatch(line, @"^║\s+\d+ \S"));
        Assert.Equal(expected, rows);
    }

    [Fact]
    public void SponsorsTabShowsPaymentsAndSeasonTargets()
    {
        GameSession session = CreateSeasonSession(races: 1);

        string text = string.Join('\n', Render(session, TeamTab.Sponsors, 0));

        Assert.Contains("SPONSORS", text);
        Assert.Contains("Finish in the top 6", text);
        Assert.Contains("SEASON TARGETS", text);
        Assert.Contains("Constructors", text);
        Assert.Contains("Best driver", text);
    }

    [Fact]
    public void TabsWrapAroundInBothDirections()
    {
        Assert.Equal(TeamTab.History, TeamViewRenderer.Step(TeamTab.Drivers, -1));
        Assert.Equal(TeamTab.Drivers, TeamViewRenderer.Step(TeamTab.History, 1));
        Assert.Equal(TeamTab.History, TeamViewRenderer.Step(TeamTab.Calendar, 1));
        Assert.Equal(TeamTab.Car, TeamViewRenderer.Step(TeamTab.Drivers, 1));
    }

    [Fact]
    public void CalendarTabShowsTheCircuitUnderTheCursorBesideTheRounds()
    {
        GameSession session = CreateSeasonSession(races: 3);
        GameSnapshot snapshot = session.GetSnapshot();
        IReadOnlyList<CalendarRow> rows = snapshot.Calendar!.Rows;

        // It opens on the next race.
        int next = TeamViewRenderer.Initial(snapshot, TeamTab.Calendar);
        Assert.Equal(3, next);
        Assert.Equal(rows.Count, TeamViewRenderer.Count(snapshot, TeamTab.Calendar));

        string opened = string.Join('\n', Render(session, TeamTab.Calendar, next));
        Assert.Contains($"R4 {rows[3].Circuit.ToUpperInvariant()}", opened);
        Assert.Contains("Next race", opened);
        Assert.Matches("[\u2801-\u28FF]", opened);

        // A finished round shows its winner and how the team did.
        string first = string.Join('\n', Render(session, TeamTab.Calendar, 0));
        Assert.Contains($"R1 {rows[0].Circuit.ToUpperInvariant()}", first);
        Assert.Contains("Winner", first);
        Assert.Contains($"{rows[0].PlayerPoints} pts", first);
    }

    [Fact]
    public void CalendarScrollsUpAndDownThroughEverySeasonPlayed()
    {
        GameSession session = CreateSeasonSession(races: 3);
        CalendarSnapshot current = session.GetSnapshot().Calendar!;
        CalendarSnapshot older = current with
        {
            Rows = current.Rows.Select(row => row with { Status = CalendarStatus.Done }).ToArray()
        };
        CalendarSnapshot[] seasons = { older, current };

        Assert.Equal(current.Rows.Count * 2, CalendarView.Count(seasons));
        Assert.Equal((1, 3), CalendarView.Locate(seasons, CalendarView.Initial(seasons)));
        // Up from the first round of a season lands on the last round of the one before.
        Assert.Equal((0, current.Rows.Count - 1), CalendarView.Locate(seasons, current.Rows.Count - 1));
        Assert.Equal((1, 0), CalendarView.Locate(seasons, current.Rows.Count));

        var view = new CalendarView(new Theme());
        string oldest = string.Join('\n', view.Body(seasons, 0, 76, 16));
        Assert.Contains("SEASON 1 OF 2", oldest);
        Assert.Contains("▼ newer", oldest);
        string latest = string.Join('\n', view.Body(seasons, current.Rows.Count, 76, 16));
        Assert.Contains("SEASON 2 OF 2", latest);
        Assert.Contains("▲ older", latest);
    }

    [Fact]
    public void SeasonSnapshotCarriesEachRacesResults()
    {
        GameSession session = CreateSeasonSession(races: 1);

        SeasonEventSnapshot first = session.GetSnapshot().Season!.Calendar[0];

        Assert.NotNull(first.Results);
        Assert.Contains(first.Results!, result => result.TeamName == "Northstar");
    }

    private static string[] Render(GameSession session, TeamTab tab, int selected, int width = 80, int height = 24)
    {
        var console = new TestConsole().Width(width).Height(height);
        ManagementScreen screen = new(
            console,
            new KeyQueue(new[] { new ConsoleKeyInfo('\0', ConsoleKey.Escape, false, false, false) }),
            new Theme(),
            session.GetSnapshot,
            animate: false,
            sleep: _ => { });
        var renderer = new TeamViewRenderer(new Theme());
        CarProfileSnapshot? car = tab == TeamTab.Car ? session.GetCarProfile() : null;
        screen.Browse(
            "Team view",
            TeamViewRenderer.Count(session.GetSnapshot(), tab, car),
            selected,
            (index, inner) => renderer.Body(session.GetSnapshot(), tab, index, inner, screen.BodyRows, car),
            TeamViewRenderer.Hints(tab),
            advice: index => TeamViewRenderer.Advice(session.GetSnapshot(), tab, index, car));
        string output = console.Output.Replace("\r", string.Empty);
        int start = output.LastIndexOf('╔');
        int end = output.IndexOf('╝', start);
        return output[start..(end + 1)].Split('\n');
    }

    private static GameSession CreateSeasonSession(int races)
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand(8, 8)).Succeeded);
        for (int race = 0; race < races; race++)
        {
            Assert.True(session.Execute(new ApplyRecurringCostsCommand($"Round {race + 1}")).Succeeded);
            Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
            Assert.True(session.Execute(new AdvanceToNextSeasonEventCommand()).Succeeded);
        }

        return session;
    }

    private sealed class KeyQueue : IKeyReader
    {
        private readonly Queue<ConsoleKeyInfo> _keys;

        public KeyQueue(IEnumerable<ConsoleKeyInfo> keys)
        {
            _keys = new Queue<ConsoleKeyInfo>(keys);
        }

        public bool KeyAvailable => _keys.Count > 0;

        public ConsoleKeyInfo ReadKey() => _keys.Dequeue();
    }
}
