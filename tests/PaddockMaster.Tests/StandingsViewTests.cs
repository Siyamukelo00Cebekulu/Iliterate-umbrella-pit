using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

/// <summary>The Standings tab in a large window (design boards 53 to 55) and the tables Core gives it.</summary>
public sealed class StandingsViewTests
{
    private const string Us = "Northstar";

    // ---- The tables ------------------------------------------------------

    [Fact]
    public void BeforeTheFirstRaceDriversAreRankedByPace()
    {
        GameSession session = CreateSeason();
        StandingsOutlookSnapshot outlook = session.GetStandingsOutlook();
        int best = session.State.PlayerTeam!.Drivers.Max(driver => driver.Pace);

        Assert.Null(outlook.Table);
        Assert.Null(outlook.LastSeason);
        Assert.Equal(20, outlook.Drivers.Count);
        Assert.Equal(outlook.Drivers.OrderByDescending(row => row.Pace).Select(row => row.Pace), outlook.Drivers.Select(row => row.Pace));
        Assert.All(outlook.Drivers, row => Assert.Equal(row.Pace - best, row.OnYourBest));
        Assert.Equal(2, outlook.Drivers.Count(row => row.Own));
        Assert.Equal(outlook.Teams.OrderByDescending(row => row.Pace).Select(row => row.Pace), outlook.Teams.Select(row => row.Pace));
        Assert.Equal(Enumerable.Range(1, 20), outlook.Finishes.Select(finish => finish.Position));
        Assert.Equal((25, FinanceRules.PrizeMoney(1)), (outlook.Finishes[0].Points, outlook.Finishes[0].PrizeMoney));
        Assert.Equal((0, FinanceRules.PrizeMoney(11)), (outlook.Finishes[10].Points, outlook.Finishes[10].PrizeMoney));
    }

    [Fact]
    public void EveryFinishAddsUpToTheTable()
    {
        GameSession session = CreateSeason();
        for (int race = 0; race < 3; race++)
        {
            Race(session);
        }

        Season season = session.State.Season!;
        ChampionshipTableSnapshot table = session.GetStandingsOutlook().Table!;

        Assert.Equal((3, 10), (table.RacesRun, table.Rounds.Count));
        Assert.Equal(season.DriverStandings.Select(standing => (standing.Name, standing.Points)), table.Drivers.Select(row => (row.Name, row.Points)));
        Assert.All(table.Drivers, row =>
        {
            Assert.Equal(10, row.Finishes.Count);
            Assert.All(row.Finishes.Skip(3), Assert.Null);
            Assert.Equal(row.Points, row.Finishes.Sum(finish => finish?.Points ?? 0));
            Assert.Equal(table.Drivers[0].Points - row.Points, row.Gap);
        });
        foreach (RaceResult result in season.Calendar[1].Results!)
        {
            FinishSnapshot finish = table.Drivers.Single(row => row.Name == result.DriverName).Finishes[1]!;
            Assert.Equal((result.Position, result.Status == "Retired"), (finish.Position, finish.Retired));
        }

        Assert.All(table.Constructors, row =>
        {
            Assert.Equal(4, row.PointsByRound.Count);
            Assert.Equal((0, row.Points), (row.PointsByRound[0], row.PointsByRound[^1]));
            Assert.Equal((int)Math.Round(row.Points * 10 / 3d, MidpointRounding.AwayFromZero), row.Projected);
        });
    }

    [Fact]
    public void ADriverWhoDidNotRaceHasNoFinishThatRound()
    {
        GameSession session = CreateSeason();
        string[] order = Field(session);
        Season season = Raced(session, order, order.Skip(1).ToArray());

        IReadOnlyList<FinishSnapshot?> finishes = Outlook(session, season).Table!.Drivers.Single(row => row.Name == order[0]).Finishes;

        Assert.Equal(1, finishes[0]!.Position);
        Assert.Null(finishes[1]);
    }

    [Fact]
    public void LastSeasonsTableShowsUntilTheFirstRaceOfTheNext()
    {
        GameSession session = CreateSeason();
        FinishSeason(session);
        Season old = session.State.Season!;
        Assert.Null(session.GetStandingsOutlook().LastSeason);
        Run(session, new StartNextSeasonCommand());

        ChampionshipTableSnapshot last = session.GetStandingsOutlook().LastSeason!;
        Assert.Equal((1, 10), (last.Season, last.RacesRun));
        Assert.Equal(old.ConstructorStandings.Select(standing => (standing.Name, standing.Points)), last.Constructors.Select(row => (row.Name, row.Points)));

        SignMissingDrivers(session);
        Run(session, new StartSeasonCommand());
        Assert.NotNull(session.GetStandingsOutlook().LastSeason);
        Assert.Contains("the final table of season 1", Text(Frame(session, 160, 51)));
        Assert.Contains("LAST SEASON You finished P", Text(Frame(session, 160, 51)));
        Run(session, new CompleteCurrentSeasonRaceCommand());
        Assert.Null(session.GetStandingsOutlook().LastSeason);
        Assert.NotNull(session.GetStandingsOutlook().Table);
    }

    // ---- Your fight ------------------------------------------------------

    [Theory]
    [InlineData(1, 4)]
    [InlineData(5, 11)]
    [InlineData(9, 10)]
    [InlineData(12, 14)]
    public void TheFinishThatPassesTheRivalIsTheLowestOneThatDoes(int first, int second)
    {
        GameSession session = CreateSeason();
        Season season = Raced(session, Placed(session, first + 1, 18), Placed(session, second, 19));
        FightSnapshot fight = Outlook(session, season).Fight!;

        FightDriverSnapshot ahead = fight.Ahead!;
        Assert.Equal(fight.You.Place - 1, ahead.Place);
        Assert.Equal(ahead.Value - fight.You.Value, ahead.Gap);
        int After(int position) => fight.You.Value + SeasonEngine.GetPoints(position);
        int theirs = ahead.Value + fight.Overtake!.Last.Points;
        if (fight.Overtake.Needed is int needed)
        {
            Assert.True(After(needed) > theirs);
            Assert.True(needed == 10 || After(needed + 1) <= theirs);
        }
        else
        {
            Assert.True(After(1) <= theirs);
        }
    }

    [Fact]
    public void AWinIsNotEnoughWhenTheRivalIsTooFarAhead()
    {
        GameSession session = CreateSeason();
        string[] order = Placed(session, 2, 20);
        Season season = Raced(session, order, order, order);

        OvertakeSnapshot overtake = Outlook(session, season).Fight!.Overtake!;
        Assert.Equal((order[0], 1, (int?)null), (overtake.Rival, overtake.Last.Position, overtake.Needed));
        Assert.Contains("ven a win is not enough", Wide(session, season));
    }

    [Fact]
    public void ATargetIsMeasuredToTheTeamOnTheOtherSideOfTheLine()
    {
        GameSession session = CreateSeason();
        ChampionshipTableSnapshot Table(Season season) => Outlook(session, season).Table!;

        Season good = Raced(session, Placed(session, 1, 2));
        TargetFightSnapshot met = Outlook(session, good).Fight!.Team;
        Assert.True(met.Met);
        Assert.Equal((Table(good).Constructors[6].Name, 43 - Table(good).Constructors[6].Points), (met.Rival, met.Margin));

        Season bad = Raced(session, Placed(session, 19, 20));
        TargetFightSnapshot missed = Outlook(session, bad).Fight!.Team;
        Assert.False(missed.Met);
        Assert.Equal((Table(bad).Constructors[5].Name, Table(bad).Constructors[5].Points), (missed.Rival, missed.Margin));
    }

    [Fact]
    public void WhatIsStillOpenIsAWinInEveryRoundLeft()
    {
        GameSession session = CreateSeason();
        Race(session);
        FightSnapshot fight = session.GetStandingsOutlook().Fight!;
        Assert.Equal((9 * 25, 9 * 43), (fight.DriverPointsLeft, fight.TeamPointsLeft));

        FinishSeason(session);
        fight = session.GetStandingsOutlook().Fight!;
        Assert.Equal((0, 0), (fight.DriverPointsLeft, fight.TeamPointsLeft));
        Assert.Null(fight.Overtake);
    }

    // ---- The screen ------------------------------------------------------

    [Fact]
    public void BeforeTheFirstRaceTheWindowComparesDriversOnPace()
    {
        GameSession session = CreateSeason();
        string text = Text(Frame(session, 160, 51));

        Assert.All(
            new[]
            {
                "WHO YOU ARE RACING all the drivers, quickest first", "ON YOUR BEST", "THE ORDER ON PAPER both drivers averaged", "target P6",
                "Driver pace only. The game does not show you how good a rival's car is.", "WHAT EACH FINISH IS WORTH", "POINTS", "MONEY",
                "A win: 25 points", "Tenth: 1 point", "YOUR FIGHT before the first race", "YOU", "TEAM P6", "DRIVER P8", "MISS TWICE",
                "LEVEL ON POINTS More wins goes first.", "FROM SEASON 2", "On driver pace you start the year P"
            },
            expected => Assert.Contains(expected, text));
        Assert.DoesNotContain("[/]", text);
    }

    [Fact]
    public void DuringTheSeasonTheWindowShowsEveryFinishAndTheFight()
    {
        GameSession session = CreateSeason();
        for (int race = 0; race < 6; race++)
        {
            Race(session);
        }

        string text = Text(Frame(session, 160, 51));

        Assert.All(
            new[]
            {
                "DRIVERS every finish, 6 of 10 rounds run", "SIL MNZ SPA SUZ AUS INT BCN", "CONSTRUCTORS the race for the title",
                "win", "podium", "8 scored points", "DNF did not finish", "POINTS BY ROUND constructors, with the season so far carried on",
                "Solid is what happened.", "now", "Barcelona next, 4 rounds to go", "NEXT RACE", "TEAM P6", "DRIVER P8", "TEAM MATES",
                "100 points a driver, 172 a team."
            },
            expected => Assert.Contains(expected, text));
        Assert.DoesNotContain("-0 ", text);
    }

    [Theory]
    [InlineData(20, 21)]
    [InlineData(21, 22)]
    [InlineData(5, 23)]
    public void YourDriversStayInATableLongerThanTheWindow(int first, int second)
    {
        GameSession session = CreateSeason();
        StandingsOutlookSnapshot outlook = Outlook(session, Raced(session, Field(session)));
        DriverTableRow some = outlook.Table!.Drivers[0];
        DriverTableRow[] long23 = Enumerable.Range(1, 23)
            .Select(place => some with { Place = place, Name = $"Number {place}", Own = place == first || place == second })
            .ToArray();

        string text = Text(new StandingsView(new Theme())
            .Body(session.GetSnapshot(), outlook with { Table = outlook.Table with { Drivers = long23 } }, 156, 43)
            .Select(Plain));

        Assert.Contains($"{first,3} Number {first} ", text);
        Assert.Contains($"{second,3} Number {second} ", text);
        Assert.Equal(20, long23.Count(row => text.Contains($" Number {row.Place} ")));
    }

    [Fact]
    public void AFinishedSeasonLooksBack()
    {
        GameSession session = CreateSeason();
        FinishSeason(session);
        string text = Text(Frame(session, 160, 51));

        Assert.All(
            new[] { "10 of 10 rounds run", "The whole season, race by race.", "the season is over", "ends it P", "You finished P", "every round has been run" },
            expected => Assert.Contains(expected, text));
        Assert.DoesNotContain("Dotted is", text);
    }

    [Fact]
    public void ThePlacesOnTheScreenSayWhatWasScored()
    {
        GameSession session = CreateSeason();
        string[] order = Placed(session, 1, 14);
        Season season = Raced(session, order.Select((name, index) => index == 19 ? name + "*" : name).ToArray());
        string[] lines = Wide(session, season).Split('\n');
        string Line(string name) => lines.First(line => line.Contains($" {name} "));

        Assert.Matches(@" 1 .*· .* 25 +- ", Line(order[0]));
        Assert.Matches(@" 14 .*· .* 0 +-25 ", Line(order[13]));
        Assert.Contains("DNF", Line(order[19]));
    }

    [Fact]
    public void DriversWithTheSameSurnameKeepTheirInitials()
    {
        GameSession session = CreateSeason();
        string[] order = Placed(session, 5, 20);
        string text = Wide(session, Raced(session, order), fight => fight with
        {
            Ahead = fight.Ahead! with { Name = "Zara Costa" },
            You = fight.You with { Name = "Daniel Costa" },
            TeamMates = new[] { fight.You with { Name = "Daniel Costa" } },
            Overtake = fight.Overtake! with { Rival = "Zara Costa" }
        });

        Assert.Contains("If Z. Costa", text);
        Assert.Contains("D. Costa ahead.", text);
    }

    [Fact]
    public void ALevelRivalIsCalledLevel()
    {
        GameSession session = CreateSeason();
        string text = Wide(session, Raced(session, Placed(session, 15, 16)));

        Assert.Contains(", level", text);
        Assert.Contains("scores 0 again, P10 puts", text);
        Assert.DoesNotContain("-0", text);
    }

    [Fact]
    public void ASmallWindowKeepsTheTwoLists()
    {
        GameSession session = CreateSeason();
        Race(session);
        string text = Text(Frame(session, 80, 24));

        Assert.Contains("# DRIVER", text);
        Assert.Contains("# CONSTRUCTOR", text);
        Assert.DoesNotContain("YOUR FIGHT", text);
    }

    [Fact]
    public void TheFullTablesStartAt130By32AndTheFightAt44Rows()
    {
        GameSession session = CreateSeason();
        Race(session);

        Assert.Contains("every finish", Text(Frame(session, 130, 32)));
        Assert.DoesNotContain("every finish", Text(Frame(session, 129, 32)));
        Assert.DoesNotContain("every finish", Text(Frame(session, 130, 31)));
        Assert.Contains("YOUR FIGHT", Text(Frame(session, 130, 44)));
        Assert.DoesNotContain("YOUR FIGHT", Text(Frame(session, 130, 43)));
    }

    public static TheoryData<int, int> Sizes => new()
    {
        { 80, 24 }, { 107, 32 }, { 126, 44 }, { 130, 32 }, { 130, 36 }, { 130, 44 }, { 130, 51 }, { 131, 51 }, { 133, 51 }, { 144, 46 }, { 159, 51 }, { 160, 30 }, { 160, 40 },
        { 160, 50 }, { 160, 51 }, { 200, 60 }
    };

    [Theory]
    [MemberData(nameof(Sizes))]
    public void EveryStageOfTheSeasonFitsEveryWindow(int width, int height)
    {
        GameSession session = CreateSeason();
        void Check()
        {
            string[] frame = Frame(session, width, height);
            Assert.Equal(height - 1, frame.Length);
            Assert.All(frame, line => Assert.Equal(width, line.Length));
            Assert.EndsWith(".", frame[^3].Trim('║', ' '));
            string text = string.Concat(frame);
            Assert.Equal(text.Count(character => character == '┌'), text.Count(character => character == '└'));
        }

        Check();
        Race(session);
        Check();
        FinishSeason(session);
        Check();
        Run(session, new StartNextSeasonCommand());
        Check();
    }

    [Fact]
    public void WithoutUnicodeTheTabUsesPlainCharacters()
    {
        GameSession session = CreateSeason();
        void Check(params string[] marks)
        {
            IReadOnlyList<string> lines = new StandingsView(new Theme(noColor: true, ascii: true))
                .Body(session.GetSnapshot(), session.GetStandingsOutlook(), 156, 43);
            string text = string.Join('\n', lines.Select(Plain));
            Assert.All(text, character => Assert.InRange(character, '\n', '~'));
            Assert.All(marks, mark => Assert.Contains(mark, text));
        }

        Check("^ target P6", "MONEY");
        Race(session);
        Check("^ target P6", "###", "now");
    }

    // ---- Helpers ---------------------------------------------------------

    /// <summary>Every driver, team by team, yours last.</summary>
    private static string[] Field(GameSession session) =>
        session.State.AiTeams!.Append(session.State.PlayerTeam!).SelectMany(team => team.Drivers.Take(2)).Select(driver => driver.Name).ToArray();

    /// <summary>A finishing order with your two drivers in the given places.</summary>
    private static string[] Placed(GameSession session, int first, int second)
    {
        string[] own = session.State.PlayerTeam!.Drivers.Take(2).Select(driver => driver.Name).ToArray();
        List<string> order = Field(session).Except(own).ToList();
        order.Insert(first - 1, own[0]);
        order.Insert(second - 1, own[1]);
        return order.ToArray();
    }

    /// <summary>The season after races with these finishing orders; a name with a star retired.</summary>
    private static Season Raced(GameSession session, params string[][] orders)
    {
        Season season = session.State.Season!;
        Dictionary<string, string> teams = session.State.AiTeams!.Append(session.State.PlayerTeam!)
            .SelectMany(team => team.Drivers.Take(2).Select(driver => (driver.Name, Team: team.Name)))
            .ToDictionary(item => item.Name, item => item.Team);
        RaceResult[][] races = orders
            .Select(order => order.Select((name, index) => new RaceResult(
                index + 1, teams[name.TrimEnd('*')], 26, 5_000 + index, name.EndsWith('*') ? "Retired" : "Finished", name.TrimEnd('*'))).ToArray())
            .ToArray();
        RaceResult[] all = races.SelectMany(race => race).ToArray();
        ChampionshipStanding[] Table(IEnumerable<string> names, Func<RaceResult, string> key, Func<string, string> team) => names
            .Select(name => new ChampionshipStanding(
                name,
                team(name),
                all.Where(result => key(result) == name).Sum(result => SeasonEngine.GetPoints(result.Position)),
                all.Count(result => key(result) == name && result.Position == 1)))
            .OrderByDescending(standing => standing.Points)
            .ThenByDescending(standing => standing.Wins)
            .ToArray();
        return season with
        {
            Calendar = season.Calendar
                .Select((item, round) => round < races.Length ? item with { RaceCompleted = true, Results = races[round] } : item)
                .ToArray(),
            CurrentEventIndex = races.Length,
            DriverStandings = Table(teams.Keys, result => result.DriverName!, name => teams[name]),
            ConstructorStandings = Table(teams.Values.Distinct(), result => result.TeamName, name => name)
        };
    }

    private static StandingsOutlookSnapshot Outlook(GameSession session, Season season) => StandingsOutlook.Build(
        session.State.PlayerTeam!,
        session.State.AiTeams!,
        season,
        null,
        SeasonCalendar.Build(season, Us),
        season.ConstructorsTargetPosition,
        season.Objective.MaximumFinalPosition);

    /// <summary>The tab of a 160x51 window for a season made up by the test.</summary>
    private static string Wide(GameSession session, Season season, Func<FightSnapshot, FightSnapshot>? change = null)
    {
        StandingsOutlookSnapshot outlook = Outlook(session, season);
        outlook = change is null ? outlook : outlook with { Fight = change(outlook.Fight!) };
        return Text(new StandingsView(new Theme()).Body(session.GetSnapshot(), outlook, 156, 43).Select(Plain));
    }

    private static string Text(IEnumerable<string> lines) => string.Join('\n', lines);

    private static string Plain(string line) => string.IsNullOrWhiteSpace(line) ? line : Markup.Remove(line);

    private static string[] Frame(GameSession session, int width, int height)
    {
        GameSnapshot snapshot = session.GetSnapshot();
        StandingsOutlookSnapshot standings = session.GetStandingsOutlook();
        var console = new TestConsole().Width(width).Height(height);
        var screen = new ManagementScreen(console, new Escape(), new Theme(), () => snapshot, animate: false, sleep: _ => { });
        var view = new TeamViewRenderer(new Theme());
        screen.Browse(
            "Team view",
            0,
            0,
            (index, inner) => view.Body(snapshot, TeamTab.Standings, index, inner, screen.BodyRows, standings: standings),
            TeamViewRenderer.Hints(TeamTab.Standings),
            advice: index => TeamViewRenderer.Advice(snapshot, TeamTab.Standings, index, standings: standings));
        string output = console.Output.Replace("\r", string.Empty);
        int start = output.LastIndexOf('╔');
        return output[start..(output.IndexOf('╝', start) + 1)].Split('\n');
    }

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

    private static void SignMissingDrivers(GameSession session)
    {
        while (session.State.PlayerTeam!.Drivers.Count < 2)
        {
            DriverMarketSnapshot driver = session.GetSnapshot().DriverMarket![^1];
            Run(session, new SignDriverCommand(driver.Id, driver.AskingSalaryPerRace, 1));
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
        Run(session, new CreateTeamCommand(Us));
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
