using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class TeamHqTests
{
    [Fact]
    public void EveryPhaseFitsEightyByTwentyFourWithTheMenuInView()
    {
        GameSession session = CreateSession();
        var frames = new List<string[]> { Render(session) };
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        frames.Add(Render(session));
        Assert.True(session.Execute(new StartSeasonCommand(8, 8)).Succeeded);
        frames.Add(Render(session));
        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
        frames.Add(Render(session));

        foreach (string[] frame in frames)
        {
            Assert.Equal(23, frame.Length);
            Assert.All(frame, line => Assert.Equal(80, line.Length));
            string text = string.Join('\n', frame);
            Assert.Contains("TEAM HQ", text);
            Assert.Contains("NEXT EVENT", text);
            Assert.Contains("Exit", text);
        }
    }

    [Fact]
    public void TheMainActionFollowsThePhase()
    {
        GameSession session = CreateSession();
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.Equal("Start season", Primary(session));

        Assert.True(session.Execute(new StartSeasonCommand(8, 8)).Succeeded);
        Assert.Equal("Practice", Primary(session));
        Assert.Contains(HomeMenu.Build(session), item => item.Label == "Sim qualifying");
        Assert.Contains(HomeMenu.Build(session), item => item.Label == "Start the race" && item.Group == "SEASON");

        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
        Assert.Equal("Next round", Primary(session));
        Assert.DoesNotContain(HomeMenu.Build(session), item =>
            item.Label is "Apply recurring costs" or "Process sponsor payments");
    }

    [Fact]
    public void RaceWeekendMenuFitsWithTheSessionItems()
    {
        GameSession session = CreateSession();
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand(8, 8)).Succeeded);
        string[] frame = Render(session);
        Assert.Equal(23, frame.Length);
        Assert.All(frame, line => Assert.Equal(80, line.Length));
        string text = string.Join('\n', frame);
        Assert.Contains("Sim qualifying", text);
        Assert.Contains("Start the race", text);
        Assert.Contains("Back to factory", text);
    }

    [Fact]
    public void RaceStripShowsResultsAndTheNextRound()
    {
        GameSession session = CreateSession();
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand(8, 8)).Succeeded);
        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
        Assert.True(session.Execute(new AdvanceToNextSeasonEventCommand()).Succeeded);

        string text = string.Join('\n', Render(session));

        Assert.Matches(@"RACES SIL (P\d+|DNF)\s+\[MNZ\]", text);
        Assert.Contains("ROUND 2 OF 10 · MONZA · ITALY", text);
        Assert.Contains("CHAMPIONSHIP  drivers", text);
        Assert.Contains("Net/race", text);
    }

    [Fact]
    public void AWornPartShowsOnTheStatusLineWhenNothingElseDoes()
    {
        GameSession session = CreateSession();
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        GameSnapshot snapshot = session.GetSnapshot();
        TeamSnapshot team = snapshot.Team!;
        GameSnapshot worn = snapshot with
        {
            Team = team with
            {
                Development = team.Development! with
                {
                    Parts = team.Development.Parts
                        .Select(part => part.Part == CarPart.Gearbox ? part with { Condition = 12, Risk = "HIGH" } : part)
                        .ToArray()
                }
            }
        };

        string[] frame = Render(session, () => worn);

        Assert.Contains("Chief mechanic: gearbox at 12% life.", frame[^3]);
    }

    [Fact]
    public void LeftAndRightKeepTheRowAndUpFromTheTopReturnsToTheMainAction()
    {
        MenuItem[] items =
        {
            new("Go", MenuKind.Race),
            new("A1", Group: "A"), new("A2", Group: "A"), new("A3", Group: "A"),
            new("B1", Group: "B")
        };
        HomeLayout layout = HomeLayout.From(items);

        Assert.Equal(0, layout.Primary);
        Assert.Equal(1, layout.Down(0));
        Assert.Equal(3, layout.Down(layout.Down(1)));
        Assert.Equal(4, layout.Side(3, 1));
        Assert.Equal(1, layout.Side(4, -1));
        Assert.Equal(0, layout.Up(4));
    }

    private static string? Primary(GameSession session)
    {
        List<MenuItem> items = HomeMenu.Build(session);
        return HomeLayout.From(items).Primary is int index ? items[index].Label : null;
    }

    private static string[] Render(GameSession session, Func<GameSnapshot>? snapshot = null)
    {
        var console = new TestConsole().Width(80).Height(24);
        var screen = new ManagementScreen(console, new NoKeys(), new Theme(), snapshot ?? session.GetSnapshot, animate: false);
        screen.RenderStatic(HomeMenu.Build(session));
        string text = console.Output.Replace("\r", string.Empty);
        int start = text.LastIndexOf('╔');
        return text[start..(text.IndexOf('╝', start) + 1)].Split('\n');
    }

    private static GameSession CreateSession()
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        return session;
    }

    private sealed class NoKeys : IKeyReader
    {
        public bool KeyAvailable => false;

        public ConsoleKeyInfo ReadKey() => throw new InvalidOperationException("No keys in this test.");
    }
}
