using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PaddockMaster.Core;

namespace PaddockMaster.Tests;

/// <summary>Pins the team-run sessions: the screen's extra data must never move a lap time.</summary>
public sealed class TrackSessionPlanTests
{
    [Theory]
    [InlineData(2026, SessionKind.Practice, "1A89058875A6")]
    [InlineData(2026, SessionKind.Qualifying, "D9720FDF3DCD")]
    [InlineData(77, SessionKind.Practice, "3C94A24DAB4B")]
    [InlineData(77, SessionKind.Qualifying, "B17F96BC0749")]
    [InlineData(5, SessionKind.Qualifying, "6110DAA60720")]
    public void TeamRunSessionsKeepTheirLapTimes(int seed, SessionKind kind, string expected)
    {
        // Pinned with 20-lap races: the race's length moves its forecast, and
        // so whether the crew sets the cars up for rain.
        GameSession game = TrackSessionTests.CreateRaceWeekendSession(seed);
        Assert.True(game.Execute(new SetRaceLengthCommand(RaceLength.Short)).Succeeded);
        Assert.Equal(expected, Fingerprint(game.CreateTrackSession(kind, simulate: true)));
    }

    /// <summary>The same sessions before cars had setups: a grid without them must still drive these laps.</summary>
    [Theory]
    [InlineData(2026, SessionKind.Practice, "F8CADAC5095C")]
    [InlineData(2026, SessionKind.Qualifying, "704CF87CB6E6")]
    [InlineData(77, SessionKind.Practice, "9820BEFDDF0D")]
    [InlineData(77, SessionKind.Qualifying, "C90E2C283A1B")]
    [InlineData(5, SessionKind.Qualifying, "2504F3C68E89")]
    public void CarsWithoutASetupKeepTheirOldLapTimes(int seed, SessionKind kind, string expected)
    {
        GameSession game = TrackSessionTests.CreateRaceWeekendSession(seed);
        Team team = game.State.PlayerTeam!;
        SeasonEvent round = game.State.Season!.Calendar[0];
        IReadOnlyList<RaceEntry> grid = SeasonEngine.BuildGrid(
            team, game.State.League!, new SeededRandom(round.Seed), round.Practice, game.State.AiTeams, 0, game.CurrentWeekend());
        Assert.Equal(expected, Fingerprint(new TrackSession(
            kind,
            grid,
            SeasonCalendar.Find(round.Name).Character,
            unchecked(round.Seed * 31 + (kind == SessionKind.Practice ? 1 : 2)),
            team.Name,
            game.CurrentWeekend()!,
            team.Drivers.Take(2).Select((driver, index) => (driver.Name, Gain: WeekendRules.SetupGain(team, index + 1)))
                .ToDictionary(item => item.Name, item => item.Gain),
            autoPlayer: true)));
    }

    private static string Fingerprint(TrackSession track)
    {
        track.RunToEnd();
        string laps = string.Join('\n', track.Events.OfType<SessionLapEvent>().Select(lap =>
            string.Create(CultureInfo.InvariantCulture, $"{lap.Tick} {lap.DriverName} {lap.LapTime:0.000} {lap.Tyre}")));
        string setups = string.Join(' ', track.GetSnapshot().PlayerCars.Select(car => car.Setup));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(laps + setups)))[..12];
    }

    [Fact]
    public void ASetupChangeWorksOnTheWeakestPartAndHoldsTheCarInTheGarage()
    {
        TrackSession track = Practice(out string driver);
        Assert.Contains("needs a timed lap", track.Submit(new SessionSetupCommand(driver)));
        Assert.Null(track.Submit(new SessionRunCommand(driver, TyreCompound.Soft, 2)));
        Assert.Contains("in the garage", track.Submit(new SessionSetupCommand(driver)));
        StepUntilGarage(track);

        PlayerSessionCarSnapshot before = Own(track);
        SetupArea weakest = Assert.IsType<SetupArea>(before.Feedback);
        Assert.Equal(before.SetupAreas.Min(area => area.Percent), Part(before, weakest).Percent);
        Assert.Null(track.Submit(new SessionSetupCommand(driver)));
        Assert.Contains("under way", track.Submit(new SessionSetupCommand(driver)));
        Assert.Contains("waiting for the setup", track.Submit(new SessionRunCommand(driver)));
        Assert.Equal((weakest, 240), (Own(track).SetupWork, Own(track).SetupSecondsLeft));
        track.Step();
        Assert.Contains("waiting for the setup", track.Submit(new SessionRunCommand(driver)));
        track.Step();

        PlayerSessionCarSnapshot after = Own(track);
        Assert.Null(after.SetupWork);
        Assert.Equal(Part(before, weakest).Percent + SetupRules.ChangeGain, Part(after, weakest).Percent);
        Assert.Equal(before.Setup + SetupRules.ChangeGain / 5, after.Setup);
        // The driver has to try it before the next change.
        Assert.Null(after.Feedback);
        Assert.Contains("needs a timed lap", track.Submit(new SessionSetupCommand(driver)));
        Assert.Null(track.Submit(new SessionRunCommand(driver)));
    }

    [Fact]
    public void SetupIsFixedInQualifying()
    {
        TrackSession track = TrackSessionTests.CreateRaceWeekendSession().CreateTrackSession(SessionKind.Qualifying);
        Assert.Contains("fixed", track.Submit(new SessionSetupCommand(Own(track).DriverName)));
    }

    [Fact]
    public void SetupPartsAverageToTheSetupAndStopAtFull()
    {
        double[] weights = SetupRules.Weights(CircuitProfile.Neutral);
        var areas = new double[5];
        for (int lap = 1; lap <= 12; lap++)
        {
            SetupRules.Learn(areas, weights, 10 * areas.Length);
            Assert.Equal(Math.Min(100, lap * 10), SetupRules.Overall(areas));
            Assert.All(areas, area => Assert.InRange(area, 0, 100));
        }
    }

    [Fact]
    public void PushIsQuickerAndWearsMoreThanSave()
    {
        (double Lap, double Wear) Drive(PaceMode pace)
        {
            TrackSession track = Practice(out string driver);
            Assert.Null(track.Submit(new SessionPaceCommand(driver, pace)));
            Assert.Null(track.Submit(new SessionRunCommand(driver, TyreCompound.Medium, 4)));
            Assert.Equal(pace, Own(track).Pace);
            track.Step();
            double lap = Own(track).ExpectedLap!.Value;
            for (int tick = 0; tick < 9; tick++)
            {
                track.Step();
            }

            return (lap, Own(track).TyreLaps!.Value);
        }

        (double Lap, double Wear) push = Drive(PaceMode.Push);
        (double Lap, double Wear) neutral = Drive(PaceMode.Neutral);
        (double Lap, double Wear) save = Drive(PaceMode.Conserve);
        Assert.True(push.Lap < neutral.Lap && neutral.Lap < save.Lap);
        Assert.True(push.Wear > neutral.Wear && neutral.Wear > save.Wear);
    }

    [Fact]
    public void AnOrderedRunShowsItsOutLapAndCanBeCalledOff()
    {
        TrackSession track = Practice(out string driver);
        Assert.Null(track.Submit(new SessionRunCommand(driver, TyreCompound.Hard, 3)));
        SessionCarSnapshot car = track.GetSnapshot().Cars.Single(item => item.DriverName == driver);
        Assert.Equal((SessionCarState.OutLap, TyreCompound.Hard), (car.State, car.Tyre!.Value));
        Assert.Contains("already on the way out", track.Submit(new SessionRunCommand(driver)));
        Assert.Null(track.Submit(new SessionAbortCommand(driver)));
        StepUntilGarage(track);
        Assert.Equal(0, track.GetSnapshot().Cars.Single(item => item.DriverName == driver).Laps);
        Assert.Null(track.Submit(new SessionRunCommand(driver)));
    }

    [Fact]
    public void TheProgrammeTicksOffEachRun()
    {
        TrackSession track = Practice(out string driver);
        Assert.Equal(new PracticeProgramme(false, false, 0, 0), Own(track).Programme);
        track.Submit(new SessionRunCommand(driver, TyreCompound.Soft));
        StepUntilGarage(track);
        Assert.Equal(new PracticeProgramme(true, true, 0, 0), Own(track).Programme);
        track.Submit(new SessionRunCommand(driver, TyreCompound.Medium, SetupRules.LongRunLaps));
        StepUntilGarage(track);
        Assert.Equal(new PracticeProgramme(true, true, SetupRules.LongRunLaps, 0), Own(track).Programme);
    }

    [Fact]
    public void QualifyingMarksSectorsAndPredictsTheLap()
    {
        TrackSession track = TrackSessionTests.CreateRaceWeekendSession().CreateTrackSession(SessionKind.Qualifying);
        string driver = Own(track).DriverName;
        track.Submit(new SessionRunCommand(driver, TyreCompound.Soft, 2));
        for (int tick = 0; tick < 6; tick++)
        {
            track.Step();
        }

        SessionCarSnapshot car = track.GetSnapshot().Cars.Single(item => item.DriverName == driver);
        PlayerSessionCarSnapshot own = Own(track);
        Assert.Equal(2, car.CurrentSectors.Count);
        Assert.Equal(2, own.SectorDeltas.Count);
        Assert.Equal(car.SectorDelta!.Value, own.SectorDeltas.Sum(), 2);
        Assert.Equal(SectorMark.None, car.SectorMarks[2]);
        Assert.All(car.SectorMarks.Take(2), mark => Assert.NotEqual(SectorMark.None, mark));
        double predicted = own.PredictedLap!.Value;
        track.Step();
        car = track.GetSnapshot().Cars.Single(item => item.DriverName == driver);
        Assert.Equal(predicted, car.LastLap!.Value, 0.5);
        Assert.Contains(track.GetSnapshot().Cars, item => item.SectorMarks.Contains(SectorMark.SessionBest));
    }

    [Fact]
    public void NewOrdersReplayToTheSameWeekend()
    {
        GameSession session = TrackSessionTests.CreateRaceWeekendSession();
        TrackSession live = session.CreateTrackSession(SessionKind.Practice);
        string driver = Own(live).DriverName;
        live.Submit(new SessionPaceCommand(driver, PaceMode.Push));
        live.Submit(new SessionRunCommand(driver, TyreCompound.Soft, 3));
        StepUntilGarage(live);
        Assert.Null(live.Submit(new SessionSetupCommand(driver)));
        live.RunToEnd();
        Assert.True(session.Execute(new RunTrackSessionCommand(SessionKind.Practice, Commands: live.CommandHistory)).Succeeded);
        CarWeekend car = session.CurrentWeekend()!.Cars.Single(item => item.DriverName == driver);
        Assert.Equal(Own(live).Setup, car.Setup);
        Assert.True(car.Setup > SetupRules.ChangeGain / 5);
    }

    private static TrackSession Practice(out string driver)
    {
        TrackSession track = TrackSessionTests.CreateRaceWeekendSession().CreateTrackSession(SessionKind.Practice);
        driver = Own(track).DriverName;
        return track;
    }

    private static PlayerSessionCarSnapshot Own(TrackSession track) => track.GetSnapshot().PlayerCars[0];

    private static SetupAreaSnapshot Part(PlayerSessionCarSnapshot car, SetupArea area) =>
        car.SetupAreas.Single(item => item.Area == area);

    private static void StepUntilGarage(TrackSession track)
    {
        do
        {
            track.Step();
        }
        while (track.GetSnapshot().Cars.Single(car => car.CarNumber == 1).State != SessionCarState.Garage);
    }
}
