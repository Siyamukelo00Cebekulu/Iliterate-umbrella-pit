using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class NewsTickerTests
{
    private static readonly MenuItem[] Items =
    {
        new("View", MenuKind.Info),
        new("Car & parts"),
        new("Help", MenuKind.Info),
        new("Exit", MenuKind.System)
    };

    [Fact]
    public void ARaceAddsItsResultToTheNews()
    {
        GameSession session = CreateSeason();

        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);

        NewsItem result = Assert.Single(session.State.News!, item => item.Kind == NewsKind.Result);
        Assert.Equal(1, result.Round);
        Assert.StartsWith("SILVERSTONE: ", result.Text);
        Assert.Contains(" pts", result.Text);
        foreach (Driver driver in session.State.PlayerTeam!.Drivers)
        {
            Assert.Contains(driver.Name, result.Text);
        }
    }

    [Fact]
    public void UpgradesFacilitiesAndFinishedProjectsMakeNews()
    {
        GameSession session = CreateSession();
        Assert.True(session.Execute(new UpgradeFacilityCommand("Factory")).Succeeded);
        Assert.True(session.Execute(new StartPartProjectCommand(CarPart.Brakes, "v2c")).Succeeded);

        Assert.Contains(session.State.News!, item =>
            item.Kind == NewsKind.Facility && item.Text == "Factory upgraded to level 2");
        Assert.Contains(session.State.News!, item =>
            item.Kind == NewsKind.Upgrade && item.Text.StartsWith("Brakes v2c DURABLE in development"));

        Assert.True(session.Execute(new StartSeasonCommand(8, 8)).Succeeded);
        for (int race = 0; race < 3; race++)
        {
            Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
            Assert.True(session.Execute(new AdvanceToNextSeasonEventCommand()).Succeeded);
        }

        Assert.Contains(session.State.News!, item =>
            item.Kind == NewsKind.Upgrade &&
            (item.Text.StartsWith("New brakes v2c DURABLE fitted") || item.Text.Contains("failed testing")));
        Assert.Contains(session.State.News!, item => item.Kind == NewsKind.Rival);
    }

    [Fact]
    public void TheNewsKeepsOnlyTheLatestItems()
    {
        IReadOnlyList<NewsItem>? news = null;
        for (int index = 0; index < 40; index++)
        {
            news = NewsLog.Add(news, new NewsItem(1, NewsKind.Team, $"item {index}"));
        }

        Assert.Equal(NewsLog.Capacity, news!.Count);
        Assert.Equal("item 39", news[^1].Text);
    }

    [Fact]
    public void TheHomeScreenScrollsTheNewsAlongItsBottomLine()
    {
        GameSession session = CreateSeason();
        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
        TimeSpan now = TimeSpan.Zero;

        string[] first = Render(session, () => now);
        now = TimeSpan.FromMilliseconds(150 * 5);
        string[] later = Render(session, () => now);

        Assert.Equal(23, first.Length);
        Assert.All(first, line => Assert.Equal(80, line.Length));
        string ticker = first[^2];
        Assert.StartsWith("║ NEWS ▸ R1 ", ticker);
        Assert.Contains("RESULT SILVERSTONE:", ticker);
        Assert.Contains("ENTER select", first[^3]);
        Assert.NotEqual(ticker, later[^2]);
        Assert.Equal(ticker[14..^2], later[^2][9..^7]);
    }

    [Fact]
    public void WithoutNewsTheHomeScreenHasNoTicker()
    {
        string[] frame = Render(CreateSession(), () => TimeSpan.Zero);

        Assert.DoesNotContain(frame, line => line.Contains("NEWS"));
        Assert.Contains("ENTER select", frame[^2]);
    }

    private static string[] Render(GameSession session, Func<TimeSpan> clock)
    {
        var console = new TestConsole().Width(80).Height(24);
        var screen = new ManagementScreen(
            console,
            new NoKeys(),
            new Theme(),
            session.GetSnapshot,
            animate: true,
            sleep: _ => { },
            clock: clock);
        screen.RenderStatic(Items);
        string text = console.Output.Replace("\r", string.Empty);
        int start = text.LastIndexOf('╔');
        return text[start..(text.IndexOf('╝', start) + 1)].Split('\n');
    }

    private static GameSession CreateSession()
    {
        var pools = new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
        GameSession session = GameSession.Create(2026, pools);
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        return session;
    }

    private static GameSession CreateSeason()
    {
        GameSession session = CreateSession();
        Assert.True(session.Execute(new StartSeasonCommand(8, 8)).Succeeded);
        return session;
    }

    private sealed class NoKeys : IKeyReader
    {
        public bool KeyAvailable => false;

        public ConsoleKeyInfo ReadKey() => throw new InvalidOperationException();
    }
}
