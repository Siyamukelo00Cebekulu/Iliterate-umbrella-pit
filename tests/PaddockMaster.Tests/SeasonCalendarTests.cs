using PaddockMaster.Cli;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class SeasonCalendarTests
{
    [Fact]
    public void PreviewListsTheStandardCalendarBeforeTheSeasonStarts()
    {
        GameSession session = GameSession.Create(2026, CreateNamePools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);

        CalendarSnapshot calendar = session.GetSnapshot().Calendar!;

        Assert.True(calendar.IsPreview);
        Assert.Equal(10, calendar.Rows.Count);
        Assert.Equal("Silverstone", calendar.Rows[0].Circuit);
        Assert.Equal("UK", calendar.Rows[0].Country);
        Assert.Equal(CalendarStatus.Next, calendar.Rows[0].Status);
        Assert.All(calendar.Rows.Skip(1), row => Assert.Equal(CalendarStatus.Upcoming, row.Status));
        // Half the official distance until the player changes it.
        Assert.Equal(new[] { 26, 27, 22, 27, 28, 36, 33, 35, 29, 29 }, calendar.Rows.Select(row => row.LapCount));
    }

    [Fact]
    public void PreviewMatchesTheSeasonThatIsCreated()
    {
        GameSession session = CreateSeasonSession();

        Assert.Equal(
            SeasonCalendar.Circuits.Select(circuit => circuit.Name),
            session.State.Season!.Calendar.Select(seasonEvent => seasonEvent.Name));
    }

    [Fact]
    public void CompletedRoundsShowResultWinnerAndPoints()
    {
        GameSession session = CreateSeasonSession();
        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
        Assert.True(session.Execute(new AdvanceToNextSeasonEventCommand()).Succeeded);
        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);

        CalendarSnapshot calendar = session.GetSnapshot().Calendar!;
        Season season = session.State.Season!;

        Assert.False(calendar.IsPreview);
        Assert.Equal(CalendarStatus.Done, calendar.Rows[0].Status);
        Assert.Equal(CalendarStatus.Done, calendar.Rows[1].Status);
        Assert.Equal(CalendarStatus.Next, calendar.Rows[2].Status);
        Assert.Equal(CalendarStatus.Upcoming, calendar.Rows[3].Status);

        for (int index = 0; index < 2; index++)
        {
            CalendarRow row = calendar.Rows[index];
            RaceResult[] results = season.Calendar[index].Results!.ToArray();
            RaceResult[] own = results
                .Where(result => result.TeamName == "Northstar")
                .OrderBy(result => result.Position)
                .ToArray();
            RaceResult winner = results.Single(result => result.Position == 1);

            Assert.Equal(own.Length, row.PlayerFinishes.Count);
            Assert.Equal(winner.DriverName ?? winner.TeamName, row.Winner);
            Assert.Equal(
                own.Sum(result => SeasonEngine.GetPoints(result.Position)),
                row.PlayerPoints);
        }

        Assert.Equal(
            calendar.Rows.Sum(row => row.PlayerPoints ?? 0),
            calendar.PlayerPointsTotal);
        int constructorPoints = season.ConstructorStandings
            .Single(standing => standing.TeamName == "Northstar")
            .Points;
        Assert.Equal(constructorPoints, calendar.PlayerPointsTotal);
    }

    [Fact]
    public void UnknownCircuitStillGetsACode()
    {
        Circuit circuit = SeasonCalendar.Find("Zandvoort");

        Assert.Equal("ZAN", circuit.Code);
        Assert.Equal("-", circuit.Country);
    }

    [Fact]
    public void StripFitsEightyColumnsAndMarksTheNextRound()
    {
        var console = new TestConsole().Width(200);
        var renderer = new CalendarRenderer(new Theme(noColor: true), console);

        renderer.RenderStrip(CreateMidSeasonCalendar());

        string[] lines = Lines(console.Output);
        Assert.Equal(2, lines.Length);
        Assert.All(lines, line => Assert.True(line.Length <= 80, line));
        Assert.StartsWith("CALENDAR SIL", lines[0]);
        Assert.Contains("BHR", lines[0]);
        Assert.StartsWith("43 PTS", lines[1]);
        Assert.Contains("P1", lines[1]);
        Assert.Contains("DNF", lines[1]);
        Assert.Contains("NEXT", lines[1]);
    }

    [Fact]
    public void TableFitsEightyColumnsWithLongWinnerNames()
    {
        var console = new TestConsole().Width(200);
        var renderer = new CalendarRenderer(new Theme(noColor: true), console);

        renderer.RenderTable(CreateMidSeasonCalendar());

        string[] lines = Lines(console.Output);
        Assert.All(lines, line => Assert.True(line.Length <= 80, $"{line.Length}: {line}"));
        string output = console.Output;
        Assert.Contains("Silverstone", output);
        Assert.Contains("Australia", output);
        Assert.Contains("P1 P12", output);
        Assert.Contains("+25", output);
        Assert.Contains("UPCOMING", output);
        Assert.Contains("Your points: 43", output);
    }

    [Fact]
    public void TablePreviewExplainsTheSeasonHasNotStarted()
    {
        var console = new TestConsole().Width(200);
        var renderer = new CalendarRenderer(new Theme(noColor: true), console);

        renderer.RenderTable(SeasonCalendar.Build(null, null));

        Assert.Contains("Preview", console.Output);
        Assert.Contains("Interlagos", console.Output);
    }

    [Fact]
    public void DashboardShowsTheStripAndTheCalendarSection()
    {
        var console = new TestConsole().Width(120).Height(40);
        GameSession session = CreateSeasonSession();
        new DashboardRenderer(new Theme(noColor: true), console).Render(session.GetSnapshot(), DashboardSection.Overview);
        Assert.Contains("CALENDAR SIL", console.Output);

        var calendarConsole = new TestConsole().Width(120).Height(40);
        new DashboardRenderer(new Theme(noColor: true), calendarConsole)
            .Render(session.GetSnapshot(), DashboardSection.Calendar);
        Assert.Contains("Season Calendar", calendarConsole.Output);
        Assert.Contains("Montreal", calendarConsole.Output);
        Assert.DoesNotContain("CALENDAR SIL", calendarConsole.Output);
    }

    [Fact]
    public void CarScreenListsTwelveAttributesAndWhatTheNextTrackNeeds()
    {
        GameSession session = CreateSeasonSession();
        var console = new TestConsole().Width(100).Height(60);

        new DashboardRenderer(new Theme(noColor: true, ascii: true), console)
            .Render(session.GetSnapshot(), DashboardSection.Car);

        foreach (CarAttribute attribute in CarAttributes.All)
        {
            Assert.Contains(CarAttributes.DisplayName(attribute), console.Output);
        }

        Assert.Contains("Silverstone: > matters most", console.Output);
        CarAttribute key = SeasonCalendar.Find("Silverstone").Character.KeyAttributes()[0];
        Assert.Contains("> " + CarAttributes.DisplayName(key), console.Output);
    }

    [Fact]
    public void HomeSummaryNamesTheNextTrackAndItsDemands()
    {
        GameSession session = CreateSeasonSession();
        var console = new TestConsole().Width(100);

        console.Write(new DashboardRenderer(new Theme(noColor: true), console)
            .BuildSummary(session.GetSnapshot()));

        Assert.Contains("next track Silverstone", console.Output);
        Assert.Contains("car needs", console.Output);
    }

    private static CalendarSnapshot CreateMidSeasonCalendar()
    {
        CalendarRow[] preview = SeasonCalendar.Build(null, null).Rows.ToArray();
        CalendarRow Done(int index, string[] finishes, int? best, int points, string winner) =>
            preview[index] with
            {
                Status = CalendarStatus.Done,
                PlayerFinishes = finishes,
                Winner = winner,
                WinnerTeam = "Some Team",
                PlayerPoints = points,
                BestPlayerPosition = best
            };

        var rows = new List<CalendarRow>
        {
            Done(0, new[] { "P1", "P12" }, 1, 25, "Driver One"),
            Done(1, new[] { "DNF", "DNF" }, null, 0, "Alexandria Montgomery-Smithson"),
            Done(2, new[] { "P3", "P5" }, 3, 18, "Luca Rossi")
        };
        rows.Add(preview[3] with { Status = CalendarStatus.Next });
        rows.AddRange(preview.Skip(4));
        return new CalendarSnapshot(rows, false, 43);
    }

    private static string[] Lines(string output)
    {
        return output
            .Replace("\r", string.Empty)
            .Split('\n')
            .Select(line => line.TrimEnd())
            .Where(line => line.Length > 0)
            .ToArray();
    }

    private static GameSession CreateSeasonSession()
    {
        GameSession session = GameSession.Create(2026, CreateNamePools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(
            new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand(12, 20)).Succeeded);
        return session;
    }

    private static NamePools CreateNamePools()
    {
        return new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
    }
}
