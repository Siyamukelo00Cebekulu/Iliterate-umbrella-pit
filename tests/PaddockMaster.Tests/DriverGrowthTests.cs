using System.Text.Json.Nodes;
using PaddockMaster.Core;
using static PaddockMaster.Tests.PeopleFixture;

namespace PaddockMaster.Tests;

/// <summary>Drivers get older, grow towards a hidden limit and fade (design board 68).</summary>
public sealed class DriverGrowthTests
{
    private static Driver Driver(int age, int pace = 70, int peak = 85) =>
        new(new Guid(age, 0, 0, new byte[8]), "Ada Test", pace, new PotentialRange(Math.Max(pace, peak - 4), peak + 4), age, peak);

    private static double AfterSeason(Driver driver, int? engineer, bool coached = false)
    {
        for (int race = 0; race < SeasonEngine.EventCount; race++)
        {
            driver = DriverGrowthRules.AfterRace(driver, engineer, coached);
        }

        return DriverGrowthRules.Exact(driver);
    }

    [Theory]
    [InlineData(20, 0.40)]
    [InlineData(23, 0.32)]
    [InlineData(26, 0.22)]
    [InlineData(29, 0.12)]
    public void ASeasonClosesAShareOfTheRoomLeft(int age, double share)
    {
        double pace = 70;
        for (int race = 0; race < SeasonEngine.EventCount; race++)
        {
            pace += DriverGrowthRules.Step(age, pace, 85, 60, coached: false).Total;
        }

        Assert.Equal(70 + 15 * share, pace, 3);
    }

    [Theory]
    [InlineData(31, 0)]
    [InlineData(34, 0.7)]
    [InlineData(36, 1.8)]
    [InlineData(39, 3.5)]
    public void FromThirtyFourPaceIsLostWhateverTheEngineerDoes(int age, double loss)
    {
        Assert.Equal(70 - loss, AfterSeason(Driver(age, 70, 70), 95, coached: true), 2);
        Assert.Equal(AfterSeason(Driver(age, 70, 70), null), AfterSeason(Driver(age, 70, 70), 95, coached: true), 2);
    }

    [Fact]
    public void AGoodEngineerAndCoachingHelpAndAnEmptySeatHoldsBack()
    {
        Driver driver = Driver(20);
        double none = AfterSeason(driver, null);
        double plain = AfterSeason(driver, 60);
        double good = AfterSeason(driver, 85);
        double coached = AfterSeason(driver, 85, coached: true);

        Assert.True(none < plain && plain < good && good < coached, $"{none} {plain} {good} {coached}");
        Assert.InRange(none - 70, 0.1, (plain - 70) / 2);
    }

    [Fact]
    public void NobodyPassesTheirLimitAndAnUnknownAgeNeverChanges()
    {
        Driver close = Driver(19, 84, 85);
        for (int race = 0; race < 200; race++)
        {
            close = DriverGrowthRules.AfterRace(close, 99, true);
        }

        Assert.InRange(DriverGrowthRules.Exact(close), 84, 85);
        Driver old = Driver(0);
        Assert.Equal(old, DriverGrowthRules.AfterRace(old, 99, true));
        Assert.Equal(old, DriverGrowthRules.Older(old));
    }

    [Fact]
    public void TheRangeClosesInOnTheRealLimitAndNeverLeavesItOut()
    {
        for (int peak = 75; peak <= 90; peak++)
        {
            Driver driver = Driver(20, 70, peak) with { Potential = new PotentialRange(75, 90) };
            for (int step = 0; step < 20; step++)
            {
                driver = DriverGrowthRules.Narrow(driver, 1);
                Assert.InRange(peak, driver.Potential.Minimum, driver.Potential.Maximum);
            }

            Assert.Equal(DriverGrowthRules.NarrowestRange, driver.Potential.Maximum - driver.Potential.Minimum);
        }
    }

    [Fact]
    public void AtThirtyTheRoomIsGone()
    {
        Driver older = DriverGrowthRules.Older(Driver(29, 70, 85));

        Assert.Equal((30, 70, new PotentialRange(70, 70)), (older.Age, older.Peak, older.Potential));
    }

    [Fact]
    public void EveryDriverInANewCareerHasAnAgeAndALimitInsideTheRange()
    {
        GameState state = Season().State;
        Driver[] everyone = state.AiTeams!.SelectMany(team => team.Drivers)
            .Concat(state.PlayerTeam!.Drivers).Concat(state.AvailableDrivers!).ToArray();

        Assert.All(everyone, driver =>
        {
            Assert.InRange(driver.Age, 18, 40);
            Assert.InRange(driver.Peak, driver.Potential.Minimum, driver.Potential.Maximum);
            Assert.InRange(driver.Pace, 1, driver.Peak);
        });
        Assert.True(everyone.Select(driver => driver.Age).Distinct().Count() > 5);
    }

    [Fact]
    public void RacingMakesAYoungDriverFasterAndTheEngineerWrites()
    {
        GameSession session = WithTeam(Season(), team => team with
        {
            Drivers = team.Drivers.Select((driver, index) => index == 0
                ? driver with { Age = 19, Pace = 60, PaceFraction = 0, Peak = 90, Potential = new PotentialRange(82, 96) }
                : driver).ToArray()
        });
        // The chart starts from the pace given here, not the one the season opened with.
        session = With(session, state => state with { PaceLog = new[] { new PacePoint(state.PlayerTeam!.Drivers[0].Id, 1, 0, 60) } });
        Race(session, 4);

        Driver after = session.State.PlayerTeam!.Drivers[0];
        Assert.True(after.Pace >= 63, $"{after.Pace}");
        Assert.True(after.Potential.Maximum - after.Potential.Minimum < 14);
        Assert.Contains(session.Events.OfType<DriverPaceChangedEvent>(), change => change.DriverId == after.Id && change.NewPace > change.PreviousPace);
        Mail mail = session.State.Mail!.First(item => item.Kind == MailKind.Growth);
        Assert.Equal(Holder(session, StaffRules.RaceEngineer, 1).Name, mail.From);
        Assert.DoesNotContain("90", mail.Body);

        DriverGrowthSnapshot growth = session.GetDriverGrowth()[0];
        Assert.Equal(4, growth.Raced.Max(point => point.Round));
        Assert.Equal((3, SeasonEngine.EventCount), (growth.Forecast[^1].Season, growth.Forecast[^1].Round));
        Assert.True(growth.Forecast[^1].Pace > growth.Pace);
        Assert.InRange(growth.ThisYear, 2.5, 15);
    }

    [Fact]
    public void AWinterAgesEveryoneRetiresTheOldAndBringsRookies()
    {
        GameSession session = WithDeals(Season(), 3);
        session = With(session, state => state with
        {
            AvailableDrivers = state.AvailableDrivers!.Select((driver, index) => index == 0
                ? driver with { Age = 39, Peak = driver.Pace, Potential = new PotentialRange(driver.Pace, driver.Pace) }
                : driver).ToArray()
        });
        Race(session, SeasonEngine.EventCount);
        GameState before = session.State;
        Run(session, new StartNextSeasonCommand());

        Assert.Equal(
            before.PlayerTeam!.Drivers.Select(driver => driver.Age + 1),
            session.State.PlayerTeam!.Drivers.Select(driver => driver.Age));
        string retired = before.AvailableDrivers![0].Name;
        Assert.Contains(session.Events.OfType<DriverRetiredEvent>(), item => item.DriverName == retired && item.Age == 40);
        Assert.DoesNotContain(session.State.AvailableDrivers!, driver => driver.Name == retired);
        Driver[] rookies = session.State.AvailableDrivers!.Where(driver => before.AvailableDrivers!
            .Concat(before.AiTeams!.SelectMany(team => team.Drivers)).All(old => old.Id != driver.Id)).ToArray();
        Assert.True(rookies.Length >= 2);
        Assert.All(rookies, driver => Assert.InRange(driver.Age, 18, DriverGrowthRules.RookieAge));
    }

    [Fact]
    public void SixSeasonsKeepFullGridsUniqueNamesAndSensiblePace()
    {
        GameSession session = Season(seed: 7);
        for (int season = 0; season < 6; season++)
        {
            session = WithDeals(session, 3);
            Race(session, SeasonEngine.EventCount);
            if (session.State.Season!.Review!.CareerOver)
            {
                session = With(session, state => state with { Season = state.Season! with { Review = state.Season.Review! with { Verdict = BoardVerdict.Pleased } } });
            }

            Run(session, new StartNextSeasonCommand());
            Run(session, new StartSeasonCommand(8, 8));
            GameState state = session.State;
            Driver[] grid = state.AiTeams!.SelectMany(team => team.Drivers).Concat(state.PlayerTeam!.Drivers).ToArray();
            Driver[] everyone = grid.Concat(state.AvailableDrivers!).ToArray();
            Assert.All(state.AiTeams!, team => Assert.Equal(2, team.Drivers.Count));
            Assert.Equal(everyone.Length, everyone.Select(driver => driver.Id).Distinct().Count());
            Assert.Equal(everyone.Length, everyone.Select(driver => driver.Name).Distinct().Count());
            Assert.InRange(grid.Average(driver => driver.Pace), 60, 85);
            Assert.InRange(state.AvailableDrivers!.Count, 2, 20);
        }
    }

    [Fact]
    public void ASaveFromBeforeAgesGivesEachDriverTheSameFutureEveryTime()
    {
        GameSession session = Season(races: 2);
        JsonObject json = JsonNode.Parse(GameStore.Serialize(session.State))!.AsObject();
        json["SaveVersion"] = 10;
        foreach (string gone in new[] { "PaceLog", "NextSeasonDeals", "Interviews", "ScoutTarget", "Later" })
        {
            json.Remove(gone);
        }

        foreach (JsonNode? driver in json["PlayerTeam"]!["Drivers"]!.AsArray())
        {
            foreach (string gone in new[] { "Age", "Peak", "PaceFraction" })
            {
                driver!.AsObject().Remove(gone);
            }
        }

        GameSession first = Load(json.ToJsonString());
        GameSession second = Load(json.ToJsonString());

        Assert.Equal(SaveMigrations.CurrentVersion, first.State.SaveVersion);
        Assert.Equal(GameStore.Serialize(first.State), GameStore.Serialize(second.State));
        Assert.All(first.State.PlayerTeam!.Drivers, driver => Assert.InRange(driver.Age, 18, 40));
        Assert.Equal(
            session.State.PlayerTeam!.Drivers.Select(driver => driver.Pace),
            first.State.PlayerTeam!.Drivers.Select(driver => driver.Pace));
        Race(first);
    }

    private static GameSession Load(string json)
    {
        string path = Path.Combine(Path.GetTempPath(), $"paddock-growth-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, json);
            return GameStore.Restore(path, Pools());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
