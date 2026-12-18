using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class SeasonEndScreenTests
{
    [Fact]
    public void AfterTheLastRaceTeamHqLeadsWithTheReviewAndTheNextSeason()
    {
        GameSession session = CreateFinishedSeason(target: 10);

        string[] frame = RenderHome(session);
        List<MenuItem> items = HomeMenu.Build(session);

        Assert.Equal(23, frame.Length);
        Assert.All(frame, line => Assert.Equal(80, line.Length));
        string text = string.Join('\n', frame);
        Assert.Contains("SEASON 1 COMPLETE", text);
        Assert.Contains("Season review", text);
        Assert.Equal("Season review", items[HomeLayout.From(items).Primary!.Value].Label);
        Assert.Contains(items, item => item.Label == "Next season");
        Assert.DoesNotContain(items, item => item.Label == "Next round");
    }

    [Fact]
    public void TheReviewPageFitsEightyByTwentyFour()
    {
        GameSession session = CreateFinishedSeason(target: 10);
        GameSnapshot snapshot = session.GetSnapshot();
        SeasonReview review = snapshot.Season!.Review!;

        IReadOnlyList<string> lines = new SeasonReviewRenderer(new Theme()).Lines(snapshot, review);
        string[] frame = RenderPage(session, lines);

        Assert.All(lines.Select(Markup.Remove).Where(line => line.Trim().Length > 0), line => Assert.Equal(76, line.Length));
        Assert.Equal(23, frame.Length);
        Assert.All(frame, line => Assert.Equal(80, line.Length));
        string text = string.Join('\n', frame);
        Assert.Contains("THE BOARD'S VERDICT", text);
        Assert.Contains("BOARD PLEASED", text);
        Assert.Contains($"P{review.ConstructorsPosition} of 10", text);
        Assert.Contains($"P{review.NextConstructorsTarget}", text);
        Assert.Contains("CHAMPIONS", text);
        Assert.Contains("Choose Next season in Team HQ", text);
        Assert.Contains("season 2 starts", text);
    }

    [Fact]
    public void ASackedManagerIsToldTheCareerIsOver()
    {
        GameSession session = CreateFinishedSeason(target: 1);
        Assert.True(session.Execute(new StartNextSeasonCommand()).Succeeded);
        FillSeats(session);
        Assert.True(session.Execute(new StartSeasonCommand(1, 1)).Succeeded);
        PlaySeason(session);
        GameSnapshot snapshot = session.GetSnapshot();

        string page = string.Join('\n', new SeasonReviewRenderer(new Theme()).Lines(snapshot, snapshot.Season!.Review!)
            .Select(Markup.Remove));
        string home = string.Join('\n', RenderHome(session));

        Assert.Contains("SACKED", page);
        Assert.Contains("career with the team is over", page);
        Assert.DoesNotContain("Next season", page);
        Assert.Contains("CAREER OVER", home);
        Assert.DoesNotContain(HomeMenu.Build(session), item => item.Label == "Next season");
    }

    [Fact]
    public void BeforeTheSecondSeasonTeamHqShowsItsNumberAndLastSeason()
    {
        GameSession session = CreateFinishedSeason(target: 10);
        Assert.True(session.Execute(new StartNextSeasonCommand()).Succeeded);
        FillSeats(session);

        string text = string.Join('\n', RenderHome(session));
        List<MenuItem> items = HomeMenu.Build(session);

        Assert.Contains("SEASON 2 NOT STARTED", text);
        Assert.Contains("season 1: P", text);
        Assert.Equal("Start season", items[HomeLayout.From(items).Primary!.Value].Label);
    }

    [Fact]
    public void TheCalendarBrowsesBackIntoLastSeason()
    {
        GameSession session = CreateFinishedSeason(target: 10);
        Assert.True(session.Execute(new StartNextSeasonCommand()).Succeeded);
        FillSeats(session);
        Assert.True(session.Execute(new StartSeasonCommand()).Succeeded);

        IReadOnlyList<CalendarSnapshot> seasons = CalendarView.Seasons(session.GetSnapshot());

        Assert.Equal(2, seasons.Count);
        Assert.All(seasons[0].Rows, row => Assert.Equal(CalendarStatus.Done, row.Status));
        Assert.Equal(CalendarStatus.Next, seasons[1].Rows[0].Status);
        string older = string.Join('\n', new CalendarView(new Theme()).Body(seasons, 0, 76, 16));
        Assert.Contains("SEASON 1 OF 2", older);
    }

    [Fact]
    public void TheHistoryTabListsEverySeasonOfTheCareer()
    {
        GameSession session = CreateFinishedSeason(target: 10);
        SeasonReview first = session.State.Season!.Review!;
        Assert.True(session.Execute(new StartNextSeasonCommand()).Succeeded);
        FillSeats(session);
        Assert.True(session.Execute(new StartSeasonCommand()).Succeeded);
        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);

        IReadOnlyList<string> body = new CareerHistoryView(new Theme()).Body(session.GetSnapshot(), 76, 18);
        string[] lines = body.Select(Markup.Remove).ToArray();
        string text = string.Join('\n', lines);

        Assert.All(lines.Where(line => line.Trim().Length > 0), line => Assert.Equal(76, line.Length));
        Assert.Contains("1 season done", text);
        Assert.Contains($" 1      P{first.ConstructorsPosition}", text);
        Assert.Contains("pleased", text);
        Assert.Contains($" 2      ", text);
        Assert.Contains("racing", text);
        Assert.Contains("after round 1 of 10", text);
    }

    [Fact]
    public void DealsReadInSeasons()
    {
        var contract = new DriverContractSnapshot(Guid.NewGuid(), "A Driver", 90_000, 1, 0, 3);

        Assert.Equal("1 season", TeamViewRenderer.Deal(contract));
        Assert.Equal("3 seasons", TeamViewRenderer.Deal(contract with { SeasonsRemaining = 3 }));
        Assert.True(contract.EndsThisSeason);
    }

    // ---- Helpers --------------------------------------------------------------

    private static GameSession CreateFinishedSeason(int target)
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 40).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand(target, 20)).Succeeded);
        PlaySeason(session);
        return session;
    }

    private static void PlaySeason(GameSession session)
    {
        while (true)
        {
            Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
            if (session.State.Season!.Outcome != SeasonOutcome.InProgress)
            {
                return;
            }

            Assert.True(session.Execute(new AdvanceToNextSeasonEventCommand()).Succeeded);
        }
    }

    private static void FillSeats(GameSession session)
    {
        while (session.State.PlayerTeam!.Drivers.Count < 2)
        {
            Driver free = session.State.AvailableDrivers!.OrderByDescending(driver => driver.Pace).First();
            Assert.True(session.Execute(new SignDriverCommand(
                free.Id,
                DriverContractRules.SuggestedSalaryPerRace(free.Pace),
                1)).Succeeded);
        }
    }

    private static string[] RenderHome(GameSession session)
    {
        var console = new TestConsole().Width(80).Height(24);
        var screen = new ManagementScreen(console, new Keys(), new Theme(), session.GetSnapshot, animate: false);
        screen.RenderStatic(HomeMenu.Build(session));
        return Frame(console);
    }

    private static string[] RenderPage(GameSession session, IReadOnlyList<string> lines)
    {
        var console = new TestConsole().Width(80).Height(24);
        var screen = new ManagementScreen(
            console,
            new Keys(new ConsoleKeyInfo('\0', ConsoleKey.Escape, false, false, false)),
            new Theme(),
            session.GetSnapshot,
            animate: false,
            sleep: _ => { });
        screen.ShowPage("Season 1 review", new Markup(string.Join("\n", lines)));
        return Frame(console);
    }

    private static string[] Frame(TestConsole console)
    {
        string text = console.Output.Replace("\r", string.Empty);
        int start = text.LastIndexOf('╔');
        return text[start..(text.IndexOf('╝', start) + 1)].Split('\n');
    }

    private sealed class Keys : IKeyReader
    {
        private readonly Queue<ConsoleKeyInfo> _keys;

        public Keys(params ConsoleKeyInfo[] keys)
        {
            _keys = new Queue<ConsoleKeyInfo>(keys);
        }

        public bool KeyAvailable => _keys.Count > 0;

        public ConsoleKeyInfo ReadKey() => _keys.Count > 0
            ? _keys.Dequeue()
            : throw new InvalidOperationException("No more keys in this test.");
    }
}
