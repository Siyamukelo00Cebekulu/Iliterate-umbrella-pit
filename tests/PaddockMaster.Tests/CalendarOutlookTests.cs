using System.Text.RegularExpressions;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

/// <summary>The Calendar tab in a large window (design board 42) and what Core tells it about each round.</summary>
public sealed class CalendarOutlookTests
{
    // ---- Rules -----------------------------------------------------------

    [Fact]
    public void EveryRoundHasItsFitAndTheEndsOfTheListStandOut()
    {
        GameSession session = CreateSeason();
        IReadOnlyList<CircuitOutlookSnapshot> outlook = session.GetSeasonOutlook();

        Assert.Equal(session.GetSnapshot().Calendar!.Rows.Select(row => row.Circuit), outlook.Select(item => item.Name));
        Assert.Equal(Enumerable.Range(1, outlook.Count), outlook.Select(item => item.FitRank).Order());
        CircuitOutlookSnapshot[] ranked = outlook.OrderBy(item => item.FitRank).ToArray();
        Assert.Equal(ranked.Select(item => item.Fit).OrderDescending(), ranked.Select(item => item.Fit));
        Assert.All(ranked.Take(3), item => Assert.Equal(CircuitSuit.Good, item.Suit));
        Assert.All(ranked.TakeLast(3), item => Assert.Equal(CircuitSuit.Weak, item.Suit));
        Assert.Equal(outlook.Count - 6, ranked.Count(item => item.Suit == CircuitSuit.Fair));
        // The car view and the calendar never disagree.
        Assert.All(session.GetCarProfile().Circuits, fit => Assert.Equal(fit.Fit, outlook[fit.Round - 1].Fit));
    }

    [Fact]
    public void TheAreasThatCountMostAtACircuitComeFirst()
    {
        IReadOnlyList<CircuitOutlookSnapshot> outlook = CreateSeason().GetSeasonOutlook();

        Assert.Equal(CarArea.FastCorners, outlook.Single(item => item.Name == "Suzuka").Areas[0].Area);
        Assert.Equal(CarArea.Straights, outlook.Single(item => item.Name == "Monza").Areas[0].Area);
        Assert.All(outlook, item => Assert.Equal(6, item.Areas.Select(area => area.Area).Distinct().Count()));
        Assert.All(outlook, item => Assert.Equal(90, new[]
        {
            item.Demands.Straights, item.Demands.FastCorners, item.Demands.SlowCorners, item.Demands.Braking
        }.Max()));
    }

    [Fact]
    public void ThePartNamedIsReallyOnTheCarForThatRace()
    {
        GameSession session = CreateSeason();
        IReadOnlyList<CircuitOutlookSnapshot> before = session.GetSeasonOutlook();
        // Nothing is built in no time, and the first race is next.
        Assert.Equal(0, before[0].RacesBefore);
        Assert.Null(before[0].PartInTime);
        CircuitOutlookSnapshot target = before.First(item => item.PartInTime is not null);
        PartInTimeSnapshot part = target.PartInTime!;
        Assert.False(part.Building);
        Assert.True(part.BuildRaces <= target.RacesBefore);

        CarPart kind = CarDevelopment.AllParts.Single(item => CarDevelopment.PartName(item) == part.PartName);
        int balance = session.State.PlayerTeam!.Budget;
        Run(session, new StartPartProjectCommand(kind, part.Spec));
        Assert.Equal(part.Cost, balance - session.State.PlayerTeam!.Budget);

        PartInTimeSnapshot started = session.GetSeasonOutlook()[target.Round - 1].PartInTime!;
        Assert.Equal((part.PartName, part.Spec, true), (started.PartName, started.Spec, started.Building));
        while (session.State.Season!.CurrentEventIndex < target.Round - 1)
        {
            Race(session);
        }

        // The build is over when the race comes, whether or not the part worked.
        Assert.DoesNotContain(CarDevelopment.ProjectsOf(session.State.PlayerTeam!), project => project.Part == kind);
    }

    [Fact]
    public void NoPartIsOfferedThatTheTeamCannotPayFor()
    {
        GameSession session = CreateSeason();
        Team poor = session.State.PlayerTeam! with { Budget = 10_000, Finances = null };
        GameSnapshot snapshot = session.GetSnapshot();

        IReadOnlyList<CircuitOutlookSnapshot> outlook = SeasonOutlook.Build(
            poor, session.GetCarProfile(), snapshot.Calendar!, session.State.Season, Array.Empty<CalendarSnapshot>());

        Assert.All(outlook, item => Assert.Null(item.PartInTime));
    }

    [Fact]
    public void TheRecordAddsUpEverySeason()
    {
        GameSession session = CreateSeason();
        Assert.All(session.GetSeasonOutlook(), item => Assert.Equal(new CircuitRecordSnapshot(0, null, null, 0, null), item.Record));
        Race(session);
        GameSnapshot snapshot = session.GetSnapshot();
        CalendarRow row = snapshot.Calendar!.Rows[0];
        CircuitOutlookSnapshot now = session.GetSeasonOutlook()[0];
        Assert.Null(now.RacesBefore);
        Assert.Null(now.PartInTime);
        Assert.Equal((1, row.BestPlayerPosition, row.PlayerPoints ?? 0, row.Winner), (now.Record.Races, now.Record.BestFinish, now.Record.Points, now.Record.LastWinner));
        int grid = session.State.Season!.Calendar[0].Report!.Cars.Where(car => car.TeamName == "Northstar").Min(car => car.Grid);
        Assert.Equal(grid, now.Record.BestGrid);

        // The same circuit won and scored at in an older season.
        CalendarSnapshot older = snapshot.Calendar with
        {
            Rows = snapshot.Calendar.Rows
                .Select(item => item with { Status = CalendarStatus.Done, PlayerPoints = 25, Winner = "Old Winner", BestPlayerPosition = 1 })
                .Reverse()
                .ToArray()
        };
        IReadOnlyList<CircuitOutlookSnapshot> career = SeasonOutlook.Build(
            session.State.PlayerTeam!, session.GetCarProfile(), snapshot.Calendar, session.State.Season, new[] { older });
        Assert.Equal((2, 1, 25 + (row.PlayerPoints ?? 0), row.Winner), (career[0].Record.Races, career[0].Record.BestFinish, career[0].Record.Points, career[0].Record.LastWinner));
        Assert.Equal((1, "Old Winner", null), (career[5].Record.Races, career[5].Record.LastWinner, career[5].Record.BestGrid));
    }

    [Fact]
    public void LookingChangesNothing()
    {
        GameSession session = CreateSeason();
        GameState before = session.State;
        session.GetSeasonOutlook();
        Assert.Same(before, session.State);
    }

    // ---- The map ---------------------------------------------------------

    [Fact]
    public void EveryNameOnTheBigMapIsNearestToItsOwnCorner()
    {
        var leftOut = new List<string>();
        foreach (Circuit circuit in SeasonCalendar.Circuits)
        {
            IReadOnlyList<string> lines = TrackMaps.RenderSectors(new Theme(), TrackMaps.For(circuit.Code), 93, 28, new[] { 0.35, 0.68 });
            Assert.Equal(28, lines.Count);
            Assert.All(lines, line => Assert.Equal(93, Visible(line)));
            string text = string.Join('\n', lines.Select(Plain));
            Assert.Contains("START", text);

            // The map fills the space between its outermost dots, so a point of the lap can be found on the page.
            string[] page = lines.Select(Plain).ToArray();
            (int Column, int Row)[] track = Enumerable.Range(0, 28)
                .SelectMany(row => Enumerable.Range(0, 93).Select(column => (column, row)))
                .Where(cell => page[cell.row][cell.column] is >= '\u2801' and <= '\u28FF' or '▮')
                .ToArray();
            (double left, double right) = (track.Min(cell => cell.Column), track.Max(cell => cell.Column));
            (double top, double bottom) = (track.Min(cell => cell.Row), track.Max(cell => cell.Row));
            TrackShape shape = TrackMaps.For(circuit.Code);
            foreach (TrackCorner corner in shape.Corners.Append(new TrackCorner("START", 0)))
            {
                // The whole name: "TURN 1" is not "TURN 19".
                var name = new Regex($@"(?<![A-Z0-9]){Regex.Escape(corner.Name)}(?![A-Z0-9])");
                int row = Array.FindIndex(page, name.IsMatch);
                if (row < 0)
                {
                    leftOut.Add(corner.Name);
                    continue;
                }

                int start = name.Match(page[row]).Index;
                double nearest = Enumerable.Range(0, 600).Select(step => step / 600d).MinBy(at =>
                {
                    (double x, double y) = shape.PointAt(at);
                    double column = left + x * (right - left);
                    double across = Math.Max(0, Math.Max(start - column, column - (start + corner.Name.Length - 1)));
                    double down = (row - (top + y * (bottom - top))) * 2;
                    return across * across + down * down;
                });
                double apart = Math.Abs(nearest - corner.At);
                Assert.True(Math.Min(apart, 1 - apart) < 0.08, $"{circuit.Name}: {corner.Name} is at {corner.At} but its name is beside {nearest:0.00}");
            }
        }

        // Corners deep in the infield of Interlagos and Barcelona have no spot that is clearly theirs.
        Assert.Equal(new[] { "PINHEIRINHO", "BICO DE PATO", "SEAT" }, leftOut);
    }

    [Fact]
    public void WithoutUnicodeEachSectorHasItsOwnCharacter()
    {
        string text = string.Join('\n', TrackMaps.RenderSectors(
            new Theme(noColor: true, ascii: true), TrackMaps.For("SUZ"), 93, 28, new[] { 0.36, 0.70 }));

        Assert.All(text, character => Assert.InRange(character, '\n', '~'));
        Assert.All(new[] { "##", "++", "..", "|" }, expected => Assert.Contains(expected, text));
    }

    // ---- The screen ------------------------------------------------------

    [Fact]
    public void AWindowTheSizeOfTheBoardShowsAllOfIt()
    {
        GameSession session = CreateSeason();
        string text = string.Join('\n', Frame(session, 3, 160, 51));

        Assert.All(
            new[]
            {
                "SEASON 0 points", "COUNTRY", "HOW THE SEASON SUITS YOUR CAR", "R4 SUZUKA Japan", "S1 Esses", "S3 130R-Chicane",
                "WHAT IT ASKS FOR", "Grip in fast corners first.", "YOUR CAR HERE", "YOUR RESULTS HERE", "Not raced yet",
                "Fills in after round 4.", "30% chance", "Three races to improve it."
            },
            expected => Assert.Contains(expected, text));

        Race(session);
        string done = string.Join('\n', Frame(session, 0, 160, 51));
        Assert.Contains("ENTER for the race summary.", done);
        Assert.Contains("Silverstone has been run this season.", done);
    }

    public static TheoryData<int, int> Sizes => new()
    {
        { 80, 24 }, { 80, 50 }, { 107, 32 }, { 108, 28 }, { 108, 32 }, { 126, 44 }, { 130, 36 }, { 159, 51 }, { 160, 30 }, { 160, 40 }, { 160, 50 }, { 160, 51 }, { 160, 61 }
    };

    [Theory]
    [MemberData(nameof(Sizes))]
    public void EveryRoundFitsEveryWindow(int width, int height)
    {
        GameSession session = CreateSeason();
        Race(session);
        for (int round = 0; round < 10; round++)
        {
            string[] frame = Frame(session, round, width, height);
            Assert.Equal(height - 1, frame.Length);
            Assert.All(frame, line => Assert.Equal(width, line.Length));
            // The status line always ends with a whole sentence.
            Assert.EndsWith(".", frame[^3].Trim('║', ' '));
        }
    }

    [Fact]
    public void AnOlderSeasonKeepsItsOwnResults()
    {
        GameSession session = CreateSeason();
        Race(session);
        GameSnapshot snapshot = session.GetSnapshot();
        CalendarSnapshot older = snapshot.Calendar! with
        {
            Rows = snapshot.Calendar.Rows
                .Select(row => row with { Status = CalendarStatus.Done, PlayerFinishes = new[] { "P2", "P3" }, PlayerPoints = 33, Winner = "Old Winner", BestPlayerPosition = 2 })
                .ToArray(),
            PlayerPointsTotal = 330
        };
        var seasons = new[] { older, snapshot.Calendar };

        IReadOnlyList<string> lines = new CalendarView(new Theme()).Body(seasons, 4, 156, 43, session.GetSeasonOutlook());
        string text = string.Join('\n', lines.Select(Plain));

        Assert.All(lines, line => Assert.Equal(156, Visible(line)));
        Assert.Contains("SEASON 1 OF 2 330 points  ▼ newer", text);
        Assert.Contains("P2 P3 · 33 pts", text);
        Assert.Contains("Old Winner", text);
        Assert.DoesNotContain("ENTER for the race summary", text);
    }

    private static string[] Frame(GameSession session, int selected, int width, int height)
    {
        GameSnapshot snapshot = session.GetSnapshot();
        IReadOnlyList<CircuitOutlookSnapshot> outlook = session.GetSeasonOutlook();
        var console = new TestConsole().Width(width).Height(height);
        var screen = new ManagementScreen(console, new Escape(), new Theme(), () => snapshot, animate: false, sleep: _ => { });
        var view = new TeamViewRenderer(new Theme());
        screen.Browse(
            "Team view",
            TeamViewRenderer.Count(snapshot, TeamTab.Calendar),
            selected,
            (index, inner) => view.Body(snapshot, TeamTab.Calendar, index, inner, screen.BodyRows, null, outlook),
            TeamViewRenderer.Hints(TeamTab.Calendar),
            advice: index => TeamViewRenderer.Advice(snapshot, TeamTab.Calendar, index, null, outlook));
        string output = console.Output.Replace("\r", string.Empty);
        int start = output.LastIndexOf('╔');
        return output[start..(output.IndexOf('╝', start) + 1)].Split('\n');
    }

    private static string Plain(string line) => string.IsNullOrWhiteSpace(line) ? line : Markup.Remove(line);

    private static int Visible(string line) => Plain(line).Length;

    private static void Race(GameSession session)
    {
        Run(session, new CompleteCurrentSeasonRaceCommand());
        Run(session, new AdvanceToNextSeasonEventCommand());
    }

    private static void Run(GameSession session, GameCommand command)
    {
        CommandResult result = session.Execute(command);
        Assert.True(result.Succeeded, result.Error);
    }

    private static GameSession CreateSeason()
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Run(session, new CreateTeamCommand("Northstar"));
        Run(session, new AdvancePhaseCommand(GamePhase.Management));
        Run(session, new StartSeasonCommand(8, 8));
        return session;
    }

    private sealed class Escape : IKeyReader
    {
        private bool _read;

        public bool KeyAvailable => !_read;

        public ConsoleKeyInfo ReadKey()
        {
            _read = true;
            return new ConsoleKeyInfo('\0', ConsoleKey.Escape, false, false, false);
        }
    }
}
