using PaddockMaster.Cli;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests.RaceDisplay;

/// <summary>The engineer's weather calls: the right tyre, asked until answered, gone when out of date.</summary>
public sealed class EngineerTyreCallTests
{
    private const string Player = "Northstar";
    private static readonly Guid TeamId = Guid.NewGuid();

    [Fact]
    public void RainThatIsSettingInIsACallForWetsWhileTheTrackIsOnlyDamp()
    {
        RaceSimulationSession session = CreateSession(Rain(20, from: 3, to: 20, 0.9));
        RunUntilDamp(session);
        RaceConditionsSnapshot now = session.Simulation.GetSnapshot().Conditions!;
        Assert.Equal(TyreCompound.Intermediate, now.IdealTyreFamily);

        Assert.All(session.Simulation.GetWeatherTyreCalls(Player), call => Assert.Equal(TyreCompound.Wet, call.Tyre));
        Assert.Equal(2, session.Simulation.GetWeatherTyreCalls(Player).Count);
        RaceView view = session.GetView(TeamId, 1);
        Assert.StartsWith("Box for wets", view.Weather!.EngineerAdvice);
        Assert.DoesNotContain(view.Radio!.Messages, message =>
            message.NeedsReply && message.QuickOptions!.Any(option => option.Contains("Intermediate")));
        Assert.All(view.Strategy!.Plans!.SelectMany(plan => plan.Stints).Skip(1), stint =>
            Assert.NotEqual(TyreCompound.Intermediate, stint.Tyre));
    }

    [Fact]
    public void ADryStopIsAskedForOnItsBestLapAndNotWhenTheWindowOpens()
    {
        int asked = 0;
        for (int seed = 1; seed <= 12; seed++)
        {
            RaceSimulationSession session = RaceViewer.CreateTutorialSession(RaceViewer.TutorialLaps, seed);
            while (!session.IsFinished)
            {
                int lap = session.Simulation.GetSnapshot().CurrentLap;
                foreach (RadioMessageView call in session.GetView(Guid.Empty).Radio!.Messages.Where(message =>
                    message.NeedsReply && message.Lap == lap && message.Text.Contains("best lap to stop")))
                {
                    RaceStrategyProjectionSnapshot advice = session.Simulation
                        .GetStrategyProjections(RaceViewer.TutorialTeam)
                        .Single(item => item.DriverName == call.Recipient);
                    if (session.Simulation.CurrentTick % RaceSimulation.SectorsPerLap == 0)
                    {
                        asked++;
                        Assert.True(advice.RecommendedPitLap <= lap + 1, $"Seed {seed} L{lap + 1}: best lap L{advice.RecommendedPitLap}");
                        Assert.StartsWith("Box for ", call.Text);
                        Assert.True(call.AsksForStop);
                    }
                }

                session.Step();
            }
        }

        Assert.True(asked > 0);
    }

    [Theory]
    [InlineData(RaceLength.Short)]
    [InlineData(RaceLength.Half)]
    [InlineData(RaceLength.Full)]
    public void TheCallIsForWetsAndRepeatsAtEveryRaceLength(RaceLength length)
    {
        Circuit track = SeasonCalendar.Find("Silverstone");
        int laps = track.LapsFor(length);
        RaceSimulationSession session = CreateSession(Rain(laps, from: 3, to: laps, 0.9), length: length, circuit: track.Character);
        RunUntilDamp(session);

        Assert.Equal(laps, session.GetView(TeamId, 1).TotalLaps);
        Assert.StartsWith("Box for wets?", Question(session)!.Text);
        int asked = Question(session)!.Lap!.Value;
        StepLap(session);
        Assert.StartsWith("Box for wets?", Question(session)!.Text);
        Assert.Equal(asked + 1, Question(session)!.Lap);
    }

    [Fact]
    public void LightRainIsStillACallForInters()
    {
        RaceSimulationSession session = CreateSession(Rain(20, from: 3, to: 20, 0.4));
        RunUntilDamp(session);

        Assert.All(session.Simulation.GetWeatherTyreCalls(Player), call =>
        {
            Assert.Equal(TyreCompound.Intermediate, call.Tyre);
            Assert.True(call.SecondsLostPerLap > 0);
        });
        Assert.Equal(2, session.Simulation.GetWeatherTyreCalls(Player).Count);
    }

    [Fact]
    public void AnUnansweredTyreCallStaysOpenAndIsMadeAgainEachLapWithoutPilingUp()
    {
        RaceSimulationSession session = CreateSession(Rain(20, from: 3, to: 20, 0.9));
        RunUntilDamp(session);
        RadioMessageView first = Question(session)!;

        for (int lap = 0; lap < 3; lap++)
        {
            StepLap(session);
            RaceView view = session.GetView(TeamId, 1);
            RadioMessageView open = Question(session)!;
            Assert.True(open.IsUnread);
            Assert.True(open.Lap > first.Lap);
            Assert.Equal(view.CurrentLap, open.Lap);
            Assert.StartsWith("Box for wets?", open.Text);
            Assert.EndsWith("s a lap.", open.Text);
            Assert.Single(view.Radio!.Messages, message => message.NeedsReply && message.Recipient == "Driver A");
            Assert.True(view.Radio.UnreadCount >= 1);
        }
    }

    [Fact]
    public void TheQuestionIsReadableOnTheSmallestScreen()
    {
        RaceSimulationSession session = CreateSession(Rain(20, from: 3, to: 20, 0.9));
        RunUntilDamp(session);
        foreach (PitWallScreenFocus focus in Enum.GetValues<PitWallScreenFocus>())
        {
            var console = new TestConsole().Width(80).Height(24);
            console.Write(new PitWallScreenRenderer(new Theme()).Build(session.GetView(TeamId, 1), 80, 24, 1, focus));
            Assert.Contains("Box for wets?", console.Output);
        }
    }

    [Fact]
    public void StayOutIsRespectedForThreeLapsAndAPaceOrderIsNoAnswer()
    {
        RaceSimulationSession session = CreateSession(Rain(20, from: 3, to: 20, 0.9));
        RunUntilDamp(session);

        session.Submit(new SetPaceCommand(1, PitWallPaceMode.Conserve));
        Assert.NotNull(Question(session));

        Assert.Equal("Driver A: staying out.", new PitWallCommandController(session).Process("radio 2").Feedback);
        int turnedDown = session.GetView(TeamId, 1).CurrentLap;
        while (session.GetView(TeamId, 1).CurrentLap < turnedDown + 3)
        {
            Assert.DoesNotContain("Box for wets?", Question(session)?.Text ?? string.Empty);
            session.Step();
        }

        Assert.Contains("Box for wets?", Question(session)!.Text);
    }

    [Fact]
    public void ACallIsTakenDownWhenTheTrackComesBackToTheTyre()
    {
        // A short, light shower: slicks are wrong for a while, then right again.
        for (int seed = 1; seed < 30; seed++)
        {
            RaceSimulationSession session = CreateSession(Rain(30, from: 3, to: 5, 0.5), seed);
            bool asked = false;
            while (!session.IsFinished)
            {
                session.Step();
                RaceConditionsSnapshot now = session.Simulation.GetSnapshot().Conditions!;
                bool weatherCall = Question(session)?.Text is string text &&
                    (text.StartsWith("Box for inters", StringComparison.Ordinal) || text.StartsWith("Box for wets", StringComparison.Ordinal));
                asked |= weatherCall;
                if (weatherCall && RaceWeather.SuitsTrack(TyreCompound.Medium, now.Wetness))
                {
                    Assert.Fail($"Seed {seed}: the call was still up on a dry track.");
                }
            }

            if (asked)
            {
                return;
            }
        }

        Assert.Fail("No race brought out a call.");
    }

    [Fact]
    public void NoTyreCallIsMadeForAStopThatCannotPayBack()
    {
        // Damp only for the last two laps: a stop costs far more than it wins.
        RaceSimulationSession session = CreateSession(Rain(12, from: 11, to: 12, 0.35));
        while (!session.IsFinished)
        {
            Assert.Empty(session.Simulation.GetWeatherTyreCalls(Player));
            session.Step();
        }
    }

    [Fact]
    public void AModerateChanceOfRainIsMentionedInsteadOfNoRain()
    {
        bool possible = false;
        for (int seed = 0; seed < 40; seed++)
        {
            RaceSimulationSession session = CreateSession(Rain(30, from: 28, to: 28, 0), seed);
            RaceView view = session.GetView(TeamId, 1);
            int highest = view.Weather!.Forecast!.Max(point => point.RainProbabilityPercent ?? 0);
            string advice = view.Weather.EngineerAdvice!;
            Assert.Equal(highest is >= 30 and < 60, advice.StartsWith("Rain possible, L", StringComparison.Ordinal));
            Assert.Equal(highest < 30, advice == "Dry. No rain expected.");
            possible |= highest is >= 30 and < 60;
        }

        Assert.True(possible);
    }

    [Fact]
    public void StayOutAdviceSaysWhatAStopGainsOrCosts()
    {
        var words = new HashSet<string>();
        for (int seed = 0; seed < 12; seed++)
        {
            RaceSimulationSession session = CreateSession(Rain(20, from: 1, to: 1, 0), seed);
            while (!session.IsFinished)
            {
                foreach (RaceStrategyProjectionSnapshot advice in session.Simulation.GetStrategyProjections(Player))
                {
                    if (advice.PlannedStops == 0)
                    {
                        Assert.Matches(@"^Stay out: a stop (gains only|costs) \d+\.\ds\.", advice.Recommendation);
                        words.Add(advice.Recommendation.Contains("gains only") ? "gains" : "costs");
                    }
                }

                StepLap(session);
            }
        }

        Assert.Contains("costs", words);
    }

    private static RadioMessageView? Question(RaceSimulationSession session) => session.GetView(TeamId, 1).Radio!.Messages
        .LastOrDefault(message => message.NeedsReply && message.Recipient == "Driver A");

    private static double[] Rain(int laps, int from, int to, double rain) =>
        Enumerable.Range(1, laps).Select(lap => lap >= from && lap <= to ? rain : 0).ToArray();

    private static void RunUntilDamp(RaceSimulationSession session)
    {
        while (session.Simulation.GetSnapshot().Conditions!.IdealTyreFamily == TyreCompound.Medium)
        {
            session.Step();
        }
    }

    private static void StepLap(RaceSimulationSession session)
    {
        for (int sector = 0; sector < RaceSimulation.SectorsPerLap; sector++)
        {
            session.Step();
        }
    }

    private static RaceSimulationSession CreateSession(
        double[] rain,
        int seed = 9,
        RaceLength length = RaceLength.Short,
        CircuitProfile? circuit = null)
    {
        RaceEntry[] grid = Enumerable.Range(1, 20)
            .Select(index => new RaceEntry($"Team {index}", 70, 70, 100, 70, DriverName: $"Rival {index}"))
            .ToArray();
        grid[4] = new RaceEntry(Player, 70, 70, 100, 72, DriverName: "Driver A");
        grid[5] = new RaceEntry(Player, 70, 70, 100, 71, DriverName: "Driver B");
        var simulation = new RaceSimulation(
            grid, rain.Length, seed, circuit, new RaceSettings(true, false, false, new[] { Player }, rain).At(length, rain.Length));
        simulation.RunQualifying();
        simulation.Start();
        return new RaceSimulationSession(simulation, TeamId, Player, new[] { "Driver A", "Driver B" });
    }
}
