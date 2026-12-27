using System.Text.Json;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class RivalTeamsTests
{
    [Fact]
    public void TheSnapshotListsEveryRivalsDriversAndStaff()
    {
        GameSession session = CreateSession();

        IReadOnlyList<RivalTeamSnapshot> rivals = session.GetSnapshot().Rivals!;

        Assert.Equal(session.State.AiTeams!.Count, rivals.Count);
        Assert.DoesNotContain(rivals, rival => rival.Name == "Northstar");
        Assert.All(rivals, rival =>
        {
            Team team = session.State.AiTeams!.Single(item => item.Name == rival.Name);
            Assert.Equal(team.Drivers.Select(driver => driver.Name), rival.Drivers.Select(driver => driver.Name));
            Assert.Equal(team.Staff.Select(member => member.Id), rival.Staff.Select(member => member.Id));
            Assert.Null(rival.Position);
        });
    }

    [Fact]
    public void StaffRatingsAreScoutedNotRevealed()
    {
        GameSession session = CreateSession();
        int hr = StaffRules.RatingOf(session.State.PlayerTeam!, StaffRules.HrRecruitment);
        Assert.True(StaffRules.ScoutSpread(hr) > 0);

        foreach (StaffCandidateSnapshot shown in session.GetSnapshot().Rivals!.SelectMany(rival => rival.Staff))
        {
            Staff real = session.State.AiTeams!.SelectMany(team => team.Staff).Single(member => member.Id == shown.Id);
            Assert.True(shown.Estimated);
            Assert.Equal(StaffRules.ScoutedRating(real, hr), shown.ShownRating);
        }
    }

    [Fact]
    public void AfterARaceRivalsComeInChampionshipOrderWithTheirDriversPoints()
    {
        GameSession session = CreateSession();
        Assert.True(session.Execute(new StartSeasonCommand(8, 8)).Succeeded);
        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);

        IReadOnlyList<RivalTeamSnapshot> rivals = session.GetSnapshot().Rivals!;

        Assert.Equal(rivals.OrderBy(rival => rival.Position).Select(rival => rival.Name), rivals.Select(rival => rival.Name));
        Assert.All(rivals, rival =>
        {
            Assert.NotNull(rival.Position);
            Assert.All(rival.Drivers, driver => Assert.NotNull(driver.Position));
            Assert.Equal(rival.Points, rival.Drivers.Sum(driver => driver.Points));
        });
    }

    [Fact]
    public void EveryPersonAtEveryRivalFitsTheSmallestScreen()
    {
        GameSession session = CreateSession();
        GameSnapshot snapshot = session.GetSnapshot();
        var themes = new[] { new Theme(), new Theme(ascii: true), new Theme(noColor: true) };
        for (int team = 0; team < RivalTeamsRenderer.Teams(snapshot).Count; team++)
        {
            for (int row = 0; row < RivalTeamsRenderer.Count(snapshot, team); row++)
            {
                foreach (Theme theme in themes)
                {
                    IReadOnlyList<string> body = new RivalTeamsRenderer(theme).Body(snapshot, team, row, 76);
                    Assert.InRange(body.Count, 1, 19);
                    Assert.All(body, line => Assert.True(Spectre.Console.Markup.Remove(line).Length <= 76, line));
                }
            }
        }
    }

    [Fact]
    public void TheScreenShowsTheTeamItsPeopleAndTheChosenCard()
    {
        GameSession session = CreateSession();
        RivalTeamSnapshot rival = session.GetSnapshot().Rivals![0];

        string driver = Render(session, 0, 0);
        string staff = Render(session, 0, rival.Drivers.Count);

        Assert.Contains(rival.Name.ToUpperInvariant(), driver);
        Assert.Contains("RIVAL DRIVER", driver);
        Assert.Contains("▀▀▀▀", driver);
        Assert.Contains($"PACE {rival.Drivers[0].Pace}", driver);
        Assert.Contains("HR & ", driver);
        StaffCandidateSnapshot first = RivalTeamsRenderer.StaffAt(session.GetSnapshot(), 0, rival.Drivers.Count)!;
        Assert.Equal(StaffRules.TechnicalDirector, first.Role);
        Assert.Contains(first.Name.Split(' ')[0], staff);
        Assert.Contains($"Rating ~{first.ShownRating}", staff);
        Assert.Contains("ENTER: make an offer", staff);
        Assert.Null(RivalTeamsRenderer.StaffAt(session.GetSnapshot(), 0, 0));
    }

    [Fact]
    public void AnyRivalsStaffCanBeSignedAndTheScreenFollows()
    {
        GameSession session = CreateSession();
        GameSnapshot snapshot = session.GetSnapshot();
        // Someone the staff market does not list: it shows only the best four a role.
        StaffCandidateSnapshot member = snapshot.Rivals!.SelectMany(rival => rival.Staff)
            .First(item => snapshot.StaffMarket!.All(listed => listed.Id != item.Id));

        Assert.True(session.Execute(new HireStaffCommand(member.Id, member.Seat, member.AskingSalary)).Succeeded);

        GameSnapshot after = session.GetSnapshot();
        Assert.Contains(after.Team!.Staff, item => item.Id == member.Id);
        Assert.DoesNotContain(after.Rivals!.SelectMany(rival => rival.Staff), item => item.Id == member.Id);
    }

    [Fact]
    public void TheMenuOffersRivalTeamsAndSteppingWrapsAround()
    {
        GameSession session = CreateSession();
        GameSnapshot snapshot = session.GetSnapshot();

        Assert.Contains(HomeMenu.Build(session), item => item.Label == RivalTeamsRenderer.MenuLabel && item.Group == "TEAM");
        Assert.Equal(snapshot.Rivals!.Count - 1, RivalTeamsRenderer.Step(snapshot, 0, -1));
        Assert.Equal(0, RivalTeamsRenderer.Step(snapshot, snapshot.Rivals.Count - 1, 1));
    }

    private static GameSession CreateSession()
    {
        NamePools pools = JsonSerializer.Deserialize<NamePools>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "content", "name-pools.json")))!;
        GameSession session = GameSession.Create(2026, pools);
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        return session;
    }

    private static string Render(GameSession session, int team, int selected)
    {
        var console = new TestConsole().Width(80).Height(24);
        var screen = new ManagementScreen(console, new EscapeKey(), new Theme(), session.GetSnapshot, animate: false, sleep: _ => { });
        var renderer = new RivalTeamsRenderer(new Theme());
        screen.Browse(
            RivalTeamsRenderer.MenuLabel,
            RivalTeamsRenderer.Count(session.GetSnapshot(), team),
            selected,
            (index, width) => renderer.Body(session.GetSnapshot(), team, index, width),
            RivalTeamsRenderer.Hints);
        string output = console.Output.Replace("\r", string.Empty);
        int start = output.LastIndexOf('╔');
        string frame = output[start..(output.IndexOf('╝', start) + 1)];
        Assert.All(frame.Split('\n'), line => Assert.Equal(80, line.Length));
        Assert.Contains("ESC back", frame);
        return frame;
    }

    private sealed class EscapeKey : IKeyReader
    {
        public bool KeyAvailable => true;

        public ConsoleKeyInfo ReadKey() => new('\0', ConsoleKey.Escape, false, false, false);
    }
}
