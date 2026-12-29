using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

/// <summary>The History tab in a large window (design boards 40 and 41): the firsts, the next trophy and the cabinet.</summary>
public sealed class CareerCabinetTests
{
    private const string Us = "Northstar";

    // ---- Rules -----------------------------------------------------------

    [Fact]
    public void ANewCareerHasWonNothingAndMayWinEverywhere()
    {
        GameSession session = CreateSeason();
        CareerOutlookSnapshot career = session.GetCareerOutlook();

        Assert.Equal(Enum.GetValues<CareerFirst>(), career.Firsts.Select(first => first.Kind));
        Assert.All(career.Firsts, first => Assert.Null(first.Season));
        Assert.Empty(career.ConstructorsTitles);
        Assert.Empty(career.DriversTitles);
        Assert.Equal(SeasonCalendar.Circuits.Select(circuit => circuit.Name), career.Circuits.Select(circuit => circuit.Circuit));
        Assert.All(career.Circuits, circuit => Assert.Empty(circuit.Seasons));
        Assert.Equal(6, career.Target);
        Assert.False(career.LastChance);
        // The same order and figures as the calendar, the best for the car first.
        Assert.Equal(
            session.GetSeasonOutlook().OrderBy(circuit => circuit.FitRank).Select(circuit => (circuit.Name, circuit.Fit, circuit.Suit)),
            career.Next.Select(next => (next.Circuit, next.Fit, next.Suit)));
    }

    [Fact]
    public void EachFirstIsTheEarliestOneOfTheCareer()
    {
        CareerOutlookSnapshot career = Career(CreateSeason(), Decorated());

        Assert.Equal(
            new[]
            {
                new CareerFirstSnapshot(CareerFirst.Points, 1, "Monza", 9, 2),
                new CareerFirstSnapshot(CareerFirst.Podium, 2, "Spa", 3, 15),
                new CareerFirstSnapshot(CareerFirst.Win, 3, "Monza", 1, 25, "Kenji Sato"),
                new CareerFirstSnapshot(CareerFirst.BoardTarget, 1, null, 6, 48),
                new CareerFirstSnapshot(CareerFirst.ConstructorsTitle, 4, null, 1, 268),
                new CareerFirstSnapshot(CareerFirst.DriversTitle)
            },
            career.Firsts);
    }

    [Fact]
    public void ACircuitsTrophyRemembersEverySeasonItWasWon()
    {
        CareerOutlookSnapshot career = Career(CreateSeason(), Decorated());

        Assert.Equal(new[] { 4 }, career.ConstructorsTitles);
        Assert.Empty(career.DriversTitles);
        Assert.Equal(new[] { 3, 4 }, Trophy(career, "Monza"));
        Assert.Equal(new[] { 4 }, Trophy(career, "Bahrain"));
        Assert.Empty(Trophy(career, "Suzuka"));
        Assert.DoesNotContain(career.Next, next => next.Circuit is "Monza" or "Bahrain");
        Assert.Equal(7, career.Next.Count);
    }

    [Fact]
    public void OnlyCircuitsStillAheadCanBeTheNextTrophy()
    {
        GameSession session = CreateSeason();
        Race(session);
        Race(session);
        Assert.Equal(
            SeasonCalendar.Circuits.Skip(2).Select(circuit => circuit.Name).Order(),
            session.GetCareerOutlook().Next.Select(next => next.Circuit).Order());

        // With the season over, the list looks to the next one.
        FinishSeason(session);
        CareerOutlookSnapshot over = session.GetCareerOutlook();
        Assert.Equal(
            over.Circuits.Where(circuit => circuit.Seasons.Count == 0).Select(circuit => circuit.Circuit).Order(),
            over.Next.Select(next => next.Circuit).Order());
    }

    [Fact]
    public void TheCareerAgreesWithTheRacesThatWereRun()
    {
        GameSession session = CreateSeason();
        FinishSeason(session);
        CareerOutlookSnapshot career = session.GetCareerOutlook();
        SeasonReview review = session.State.Season!.Review!;
        CalendarRow[] rows = session.GetSnapshot().Calendar!.Rows.ToArray();

        Assert.Equal(rows.FirstOrDefault(row => row.PlayerPoints > 0)?.Circuit, career.Firsts[0].Circuit);
        Assert.Equal(review.TargetMet ? 1 : null, career.Firsts[3].Season);
        Assert.Equal(rows.Count(row => row.WinnerTeam == Us), career.Circuits.Count(circuit => circuit.Seasons.Count > 0));
        CareerFirstSnapshot[] before = career.Firsts.ToArray();

        // The winter archives the season, and nothing won is lost.
        if (!review.CareerOver)
        {
            Run(session, new StartNextSeasonCommand());
            CareerOutlookSnapshot winter = session.GetCareerOutlook();
            Assert.Equal(before, winter.Firsts);
            Assert.Equal(!review.TargetMet, winter.LastChance);
            Assert.Equal(review.NextConstructorsTarget, winter.Target);
        }
    }

    // ---- The screen ------------------------------------------------------

    [Fact]
    public void TheFirstSeasonShowsWhatThereIsToWin()
    {
        GameSession session = CreateSeason();
        string text = string.Join('\n', Frame(session.GetSnapshot(), session.GetCareerOutlook(), 160, 51));

        Assert.All(
            new[]
            {
                "CAREER first season", "round 0 of 10", "FIRSTS each one happens once", "□ First points", "a top-10 finish",
                "P6 or better this season", "first after round 10", "WHERE THE NEXT TROPHY MAY COME car fit", "R8  Montreal", "THIS SEASON",
                "Finish P6 or better in the constructors table.", "seasons in a row and you are out.",
                "TROPHY CABINET empty for now: 2 titles and 10 circuits to win", "CONSTRUCTORS CHAMPIONS", "DRIVERS CHAMPION",
                "Each win fills a place in the cabinet."
            },
            expected => Assert.Contains(expected, text));
        // Two titles, ten circuits and the note under the circuits.
        Assert.Equal(12 + 1, text.Split("not won yet").Length - 1);
    }

    [Fact]
    public void ALaterSeasonShowsWhatWasWonAndWhen()
    {
        GameSession session = CreateSeason();
        Race(session);
        IReadOnlyList<PastSeasonSnapshot> past = Decorated();
        string text = string.Join('\n', Frame(Later(session, past), Career(session, past), 160, 51));

        Assert.All(
            new[]
            {
                "4 seasons done · 1 title", "268", "you", "round 1 of 10", "■ First points        S1 Monza, P9", "■ First win           S3 Monza, Sato",
                "■ Constructors title  S4, 268 points", "□ Drivers title", "Circuits you have not won yet, best fit first.",
                "1 title · 3 of 10 circuits won", "season 4", "S3, S4"
            },
            expected => Assert.Contains(expected, text));
        // One title, seven circuits and the note.
        Assert.Equal(1 + 7 + 1, text.Split("not won yet").Length - 1);
    }

    [Fact]
    public void AMissedTargetIsTheLastChance()
    {
        GameSession session = CreateSeason();
        PastSeasonSnapshot[] past = { Finished(1, 8, 6, 20, BoardVerdict.Warning, "Apex") };
        string text = string.Join(' ', Frame(Later(session, past), Career(session, past), 160, 51));

        Assert.Contains("it again and you are out.", text);
        Assert.DoesNotContain("two seasons in a row", text);
    }

    [Fact]
    public void ALongCareerKeepsTheLatestSeasonsAndCountsTheTrophies()
    {
        GameSession session = CreateSeason();
        PastSeasonSnapshot[] past = Enumerable.Range(1, 14)
            .Select(season => Finished(season, 1, 1, 300, BoardVerdict.Pleased, Us, 1, SeasonCalendar.Circuits.Select(circuit => circuit.Name).ToArray()))
            .ToArray();
        string[] frame = Frame(Later(session, past), Career(session, past), 160, 51);
        string text = string.Join('\n', frame);

        Assert.Contains("14 times", text);
        Assert.Contains("You have won at every circuit.", text);
        Assert.Contains("28 titles · 10 of 10 circuits won", text);
        Assert.DoesNotContain("not won yet", text);
        Assert.Contains(frame, line => line.Contains("│ 14 "));
        Assert.DoesNotContain(frame, line => line.Contains("│ 1  "));
    }

    public static TheoryData<int, int> Sizes => new()
    {
        { 80, 24 }, { 80, 50 }, { 106, 32 }, { 107, 32 }, { 108, 28 }, { 108, 32 }, { 126, 44 }, { 130, 36 }, { 130, 44 }, { 159, 51 }, { 160, 30 },
        { 160, 36 }, { 160, 38 }, { 160, 40 }, { 160, 50 }, { 160, 51 }, { 160, 61 }, { 200, 60 }
    };

    [Theory]
    [MemberData(nameof(Sizes))]
    public void EveryCareerFitsEveryWindow(int width, int height)
    {
        GameSession session = CreateSeason();
        void Check(GameSnapshot snapshot, CareerOutlookSnapshot career)
        {
            string[] frame = Frame(snapshot, career, width, height);
            Assert.Equal(height - 1, frame.Length);
            Assert.All(frame, line => Assert.Equal(width, line.Length));
            Assert.EndsWith(".", frame[^3].Trim('║', ' '));
            string text = string.Concat(frame);
            Assert.Equal(text.Count(character => character == '┌'), text.Count(character => character == '└'));
            // The board's target is never pushed out of the box.
            if (text.Contains("FIRSTS"))
            {
                Assert.Contains("THIS SEASON", text);
                Assert.Contains("Bahrain", text);
            }
        }

        Check(session.GetSnapshot(), session.GetCareerOutlook());
        IReadOnlyList<PastSeasonSnapshot> past = Decorated();
        Check(Later(session, past), Career(session, past));
        FinishSeason(session);
        Check(session.GetSnapshot(), session.GetCareerOutlook());
    }

    [Fact]
    public void EveryTrophyIsAnOutlineUntilItIsWon()
    {
        CareerOutlookSnapshot none = CreateSeason().GetCareerOutlook();
        int Dots(CareerOutlookSnapshot career) => TrophyCabinet.Draw(career, 94, 41, new Theme())
            .SelectMany(Plain)
            .Where(character => character is > '\u2800' and <= '\u28FF')
            .Sum(character => System.Numerics.BitOperations.PopCount((uint)(character - 0x2800)));

        int empty = Dots(none);
        Assert.True(Dots(none with { ConstructorsTitles = new[] { 1 } }) > empty + 200);
        Assert.True(Dots(none with { DriversTitles = new[] { 1 } }) > empty + 200);
        foreach (CircuitTrophySnapshot won in none.Circuits)
        {
            CareerOutlookSnapshot one = none with
            {
                Circuits = none.Circuits.Select(circuit => circuit == won ? circuit with { Seasons = new[] { 1 } } : circuit).ToArray()
            };
            Assert.True(Dots(one) > empty + 100, won.Circuit);
        }
    }

    [Fact]
    public void WithoutUnicodeTheCabinetUsesPlainCharacters()
    {
        GameSession session = CreateSeason();
        IReadOnlyList<PastSeasonSnapshot> past = Decorated();
        IReadOnlyList<string> lines = new CareerHistoryView(new Theme(noColor: true, ascii: true))
            .Body(Later(session, past), 156, 43, Career(session, past));
        string text = string.Join('\n', lines.Select(Plain));

        Assert.All(text, character => Assert.InRange(character, '\n', '~'));
        Assert.Contains("x First win", text);
        Assert.Contains("====", text);
    }

    // ---- Helpers ---------------------------------------------------------

    /// <summary>Four seasons: points, then a podium, then a win at Monza, then the title with three wins.</summary>
    private static IReadOnlyList<PastSeasonSnapshot> Decorated() => new[]
    {
        With(Finished(1, 6, 6, 48, BoardVerdict.Pleased, "Apex"), "Monza", 9, 2),
        With(Finished(2, 6, 5, 41, BoardVerdict.Warning, "Apex"), "Spa", 3, 15),
        Finished(3, 3, 5, 112, BoardVerdict.Pleased, "Helix", 4, "Monza"),
        Finished(4, 1, 3, 268, BoardVerdict.Pleased, Us, 2, "Monza", "Bahrain", "Montreal")
    };

    private static PastSeasonSnapshot With(PastSeasonSnapshot season, string circuit, int position, int points) => season with
    {
        Calendar = season.Calendar with
        {
            Rows = season.Calendar.Rows
                .Select(row => row.Circuit == circuit ? row with { BestPlayerPosition = position, PlayerPoints = points } : row)
                .ToArray()
        }
    };

    private static PastSeasonSnapshot Finished(
        int number, int position, int target, int points, BoardVerdict verdict, string champion, int driver = 9, params string[] wins)
    {
        CalendarRow[] rows = SeasonCalendar.Build(null, Us).Rows
            .Select(row => wins.Contains(row.Circuit)
                ? row with { Status = CalendarStatus.Done, PlayerFinishes = new[] { "P1", "P5" }, Winner = "Kenji Sato", WinnerTeam = Us, PlayerPoints = 25, BestPlayerPosition = 1 }
                : row with { Status = CalendarStatus.Done, PlayerFinishes = new[] { "P14", "DNF" }, Winner = "Max Other", WinnerTeam = "Apex", PlayerPoints = 0, BestPlayerPosition = 14 })
            .ToArray();
        var review = new SeasonReview(
            number, position, target, points, wins.Length, driver, "Kenji Sato", target + 2, champion, "Max Other", "Apex", 0, 5_000_000, verdict,
            Math.Max(1, position - 1), 3_000_000);
        return new PastSeasonSnapshot(number, review, new CalendarSnapshot(rows, false, points));
    }

    private static CareerOutlookSnapshot Career(GameSession session, IReadOnlyList<PastSeasonSnapshot> past) => CareerOutlook.Build(
        Us,
        past,
        new PastSeasonSnapshot(past.Count + 1, null, session.GetSnapshot().Calendar!),
        // The season ahead, whatever this one has run.
        session.GetSeasonOutlook().Select(circuit => circuit with { RacesBefore = circuit.RacesBefore ?? 0 }).ToArray(),
        past[^1].Review!.NextConstructorsTarget);

    private static GameSnapshot Later(GameSession session, IReadOnlyList<PastSeasonSnapshot> past)
    {
        GameSnapshot snapshot = session.GetSnapshot();
        return snapshot with
        {
            History = past,
            SeasonNumber = past.Count + 1,
            Season = snapshot.Season! with { Number = past.Count + 1, ConstructorsTargetPosition = past[^1].Review!.NextConstructorsTarget }
        };
    }

    private static IReadOnlyList<int> Trophy(CareerOutlookSnapshot career, string circuit) =>
        career.Circuits.Single(item => item.Circuit == circuit).Seasons;

    private static string[] Frame(GameSnapshot snapshot, CareerOutlookSnapshot career, int width, int height)
    {
        var console = new TestConsole().Width(width).Height(height);
        var screen = new ManagementScreen(console, new Escape(), new Theme(), () => snapshot, animate: false, sleep: _ => { });
        var view = new TeamViewRenderer(new Theme());
        screen.Browse(
            "Team view",
            0,
            0,
            (index, inner) => view.Body(snapshot, TeamTab.History, index, inner, screen.BodyRows, career: career),
            TeamViewRenderer.Hints(TeamTab.History),
            advice: index => TeamViewRenderer.Advice(snapshot, TeamTab.History, index));
        string output = console.Output.Replace("\r", string.Empty);
        int start = output.LastIndexOf('╔');
        return output[start..(output.IndexOf('╝', start) + 1)].Split('\n');
    }

    private static string Plain(string line) => string.IsNullOrWhiteSpace(line) ? line : Markup.Remove(line);

    private static void Race(GameSession session)
    {
        Run(session, new CompleteCurrentSeasonRaceCommand());
        Run(session, new AdvanceToNextSeasonEventCommand());
    }

    private static void FinishSeason(GameSession session)
    {
        while (session.State.Season!.Outcome == SeasonOutcome.InProgress)
        {
            Run(session, new CompleteCurrentSeasonRaceCommand());
            if (session.State.Season!.Outcome == SeasonOutcome.InProgress)
            {
                Run(session, new AdvanceToNextSeasonEventCommand());
            }
        }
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
        Run(session, new StartSeasonCommand());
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
