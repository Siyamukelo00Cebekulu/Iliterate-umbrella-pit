using System.Text.Json;
using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class TrackSessionTests
{
    [Fact]
    public void SimulatedQualifyingKnocksOutFiveTwiceAndSetsTheRaceGrid()
    {
        GameSession session = CreateRaceWeekendSession();
        TrackSession qualifying = session.CreateTrackSession(SessionKind.Qualifying, simulate: true);
        qualifying.RunToEnd();

        IReadOnlyList<GridSlot> grid = qualifying.Grid();
        Assert.Equal(20, grid.Count);
        Assert.Equal(Enumerable.Range(1, 20), grid.Select(slot => slot.Position));
        Assert.Equal(10, grid.Count(slot => slot.KnockedOutIn == SessionPart.Finished));
        Assert.Equal(5, grid.Count(slot => slot.KnockedOutIn == SessionPart.Q2));
        Assert.Equal(5, grid.Count(slot => slot.KnockedOutIn == SessionPart.Q1));
        Assert.All(grid.Take(10), slot => Assert.NotNull(slot.BestLap));
        Assert.All(grid.Where(slot => slot.BestLap is not null), slot => Assert.InRange(slot.BestLap!.Value, 60, 140));
        Assert.Equal(2, qualifying.Events.OfType<SessionKnockedOutEvent>().Select(item => item.Part).Distinct().Count());

        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true)).Succeeded);
        WeekendState weekend = session.CurrentWeekend()!;
        Assert.Equal(
            grid.Select(slot => (slot.TeamName, slot.DriverName)),
            weekend.Grid!.Select(slot => (slot.TeamName, slot.DriverName)));

        RaceSimulation race = session.CreateCurrentSeasonRaceSimulation();
        RaceSimulationSnapshot start = race.GetSnapshot();
        GridSlot pole = weekend.Grid![0];
        Assert.Equal(pole.DriverName, start.Cars!.OrderBy(car => car.Position).First().DriverName);
        Assert.False(session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true)).Succeeded);
        Assert.False(session.Execute(new RunTrackSessionCommand(SessionKind.Practice, Simulate: true)).Succeeded);
    }

    [Fact]
    public void LiveSessionReplaysToTheSameResult()
    {
        GameSession session = CreateRaceWeekendSession();
        string driver = session.State.PlayerTeam!.Drivers[0].Name;
        TrackSession live = session.CreateTrackSession(SessionKind.Qualifying);
        live.Step();
        live.Step();
        Assert.Null(live.Submit(new SessionRunCommand(driver, TyreCompound.Soft)));
        Assert.NotNull(live.Submit(new SessionRunCommand("Nobody")));
        for (int tick = 0; tick < 8; tick++)
        {
            live.Step();
        }

        Assert.Null(live.Submit(new SessionAutoCommand(driver)));
        live.RunToEnd();
        string expected = JsonSerializer.Serialize(live.Grid());

        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Commands: live.CommandHistory)).Succeeded);
        Assert.Equal(expected, JsonSerializer.Serialize(session.CurrentWeekend()!.Grid));
    }

    [Fact]
    public void PracticeLapsBuildSetupThatAddsRacePace()
    {
        GameSession session = CreateRaceWeekendSession();
        Team team = session.State.PlayerTeam!;
        SeasonEvent raceEvent = session.State.Season!.Calendar[0];
        IReadOnlyList<RaceEntry> before = SeasonEngine.BuildGrid(team, session.State.League!, new SeededRandom(raceEvent.Seed));

        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Practice, Simulate: true)).Succeeded);
        WeekendState weekend = session.CurrentWeekend()!;
        Assert.True(weekend.PracticeDone);
        Assert.All(weekend.Cars, car => Assert.InRange(car.Setup, 40, WeekendRules.MaximumSetup));
        Assert.NotEmpty(weekend.Readings!);
        Assert.Contains(weekend.Readings!, reading => reading.LapsOfLife is not null);
        Assert.Contains(weekend.Cars[0].Tyres, set => !set.Fresh);

        IReadOnlyList<RaceEntry> after = SeasonEngine.BuildGrid(
            team, session.State.League!, new SeededRandom(raceEvent.Seed), weekend: weekend);
        Assert.Equal(before[0].DriverPace + WeekendRules.SetupBonus(weekend.Cars[0].Setup), after[0].DriverPace);
        Assert.False(session.Execute(new RunTrackSessionCommand(SessionKind.Practice, Simulate: true)).Succeeded);
        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true)).Succeeded);
    }

    [Fact]
    public void TyreSetsRunOutAndCarryOverToQualifying()
    {
        GameSession session = CreateRaceWeekendSession();
        string driver = session.State.PlayerTeam!.Drivers[0].Name;
        TrackSession practice = session.CreateTrackSession(SessionKind.Practice);
        int hardSets = WeekendRules.Allocation.First(item => item.Compound == TyreCompound.Hard).Sets;
        for (int run = 0; run < hardSets; run++)
        {
            Assert.Null(practice.Submit(new SessionRunCommand(driver, TyreCompound.Hard)));
            practice.Step();
            while (practice.GetSnapshot().Cars.Single(car => car.DriverName == driver).State != SessionCarState.Garage)
            {
                practice.Step();
            }
        }

        // Both hard sets are used now; a third run takes the least-worn one.
        PlayerSessionCarSnapshot car = practice.GetSnapshot().PlayerCars[0];
        Assert.Equal((TyreCompound.Hard, 0, hardSets), car.Tyres.First(item => item.Compound == TyreCompound.Hard));
        Assert.Null(practice.Submit(new SessionRunCommand(driver, TyreCompound.Hard)));
        Assert.Contains("1 to", practice.Submit(new SessionRunCommand(driver, TyreCompound.Hard, 0)) ?? string.Empty);
        practice.RunToEnd();

        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Practice, Commands: practice.CommandHistory)).Succeeded);
        TrackSession qualifying = session.CreateTrackSession(SessionKind.Qualifying);
        Assert.Equal(0, qualifying.GetSnapshot().PlayerCars[0].Tyres.First(item => item.Compound == TyreCompound.Hard).Fresh);
    }

    [Fact]
    public void SessionsAreDeterministicAndSaved()
    {
        GameSession first = CreateRaceWeekendSession();
        GameSession second = CreateRaceWeekendSession();
        foreach (GameSession session in new[] { first, second })
        {
            Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Practice, Simulate: true)).Succeeded);
            Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true)).Succeeded);
        }

        Assert.Equal(
            JsonSerializer.Serialize(first.CurrentWeekend()),
            JsonSerializer.Serialize(second.CurrentWeekend()));

        string path = Path.Combine(Path.GetTempPath(), $"paddock-weekend-{Guid.NewGuid():N}.json");
        try
        {
            GameStore.Save(path, first.State);
            GameSession restored = GameStore.Restore(path, CreateNamePools());
            Assert.Equal(
                JsonSerializer.Serialize(first.CurrentWeekend()),
                JsonSerializer.Serialize(restored.CurrentWeekend()));
        }
        finally
        {
            File.Delete(path);
        }
    }

    internal static GameSession CreateRaceWeekendSession(int seed = 2026)
    {
        GameSession session = GameSession.Create(seed, CreateNamePools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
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
