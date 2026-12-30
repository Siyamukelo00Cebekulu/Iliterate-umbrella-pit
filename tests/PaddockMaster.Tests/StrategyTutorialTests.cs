using System.Text.RegularExpressions;
using PaddockMaster.Cli;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.RaceDisplay.Tutorial;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using PaddockMaster.Tests.RaceDisplay;
using Spectre.Console;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

/// <summary>The tutorial's lessons on the race strategy screen.</summary>
public sealed class StrategyTutorialTests
{
    [Theory]
    [InlineData(80, 24)]
    [InlineData(120, 30)]
    [InlineData(160, 51)]
    public void APlayerWhoPressesWhatEachCardAsksEndsOnTheGrid(int width, int height)
    {
        var tutorial = new StrategyTutorial();
        var plans = new RaceViewer.TutorialPlans(RaceViewer.TutorialLaps, 7);
        var player = new CardReader(tutorial);
        var console = new TestConsole().Width(width).Height(height);

        Assert.True(RaceStrategyScreen.Run(console, player, new Theme(), plans.Board, plans.Set, practised: false, tutorial: tutorial));

        Assert.Equal(StrategyTutorial.Steps.Select(step => step.Title), player.Seen);
        // The engineer's plan is on both cars, and the race can run them.
        Assert.Equal(plans.Board().Cars.Select(car => car.Ready[0].Plan), plans.Board().Cars.Select(car => car.Plan));
        Assert.Equal(2, plans.Chosen.Count);
        Assert.Contains("TUTORIAL · 6/6 · TO THE GRID", console.Output);
    }

    [Fact]
    public void ALessonAlreadyDoneIsPassedOver()
    {
        var tutorial = new StrategyTutorial();

        tutorial.Update(new StrategySignals(PlansLoaded: 1, Moves: 2, EngineerPlans: 1));
        Assert.Equal("CHANGE A CHOICE", tutorial.Current.Title);

        tutorial.Update(new StrategySignals(PlansLoaded: 1, Moves: 2, Changes: 1, SecondCarPicks: 1, EngineerPlans: 1));
        Assert.Equal(("TO THE GRID", 6), (tutorial.Current.Title, tutorial.StepNumber));
    }

    [Theory]
    [InlineData(80, 24, false)]
    [InlineData(80, 24, true)]
    [InlineData(120, 30, false)]
    [InlineData(160, 51, false)]
    public void TheCardLeavesEveryChoiceInView(int width, int height, bool plain)
    {
        var plans = new RaceViewer.TutorialPlans(RaceViewer.TutorialLaps, 7);
        var console = new TestConsole().Width(width).Height(height);

        // Going back at once: the first frame is all there is.
        Assert.False(RaceStrategyScreen.Run(
            console, new Back(), new Theme(plain, plain), plans.Board, plans.Set, practised: false, tutorial: new StrategyTutorial()));

        string text = console.Output;
        foreach (string part in new[]
        {
            "READY PLANS", "START TYRE", "PLANNED STOP", "NEXT TYRE", "FIRST 5 LAPS", "IF RAIN, BOX", "TYRE LIFE USED", "FUEL LEFT",
            "Press B to put the second plan on the car.", "ENTER grid"
        })
        {
            Assert.Contains(part, text);
        }

        // At its own size the game shows the whole board, card and all.
        Assert.Equal(width == GameWindow.Width, text.Contains("WHAT RIVALS MAY DO", StringComparison.Ordinal));
        // The first and last line of a frame also hold the codes that move the cursor.
        Assert.All(text.Replace("\r", string.Empty).Split('\n').Skip(1).Take(height - 3), line => Assert.True(line.Length <= width, line));
    }

    [Fact]
    public void EveryCardFitsAndAsksForOneKey()
    {
        string[] places = { "READY PLANS", "TYRE LIFE USED", "FUEL LEFT", "no fuel" };
        foreach (TutorialStep card in StrategyTutorial.Steps)
        {
            Assert.Single(MenuKeys.Asked(card));
            Assert.All(card.Lines, line => Assert.True(TutorialCard.Plain(line).Length <= 76, line));
            Assert.True(TutorialCard.Plain(card.Task).Length <= 74, card.Task);
            Assert.All(
                Regex.Matches(string.Concat(card.Lines), "{([^}]+)}").Select(match => match.Groups[1].Value),
                place => Assert.Contains(place, places));
        }
    }

    [Fact]
    public void TheTutorialRaceRunsThePlansMadeForIt()
    {
        var plans = new RaceViewer.TutorialPlans(RaceViewer.TutorialLaps, 7);
        StrategyCar car = plans.Board().Cars[0];
        CarStrategy plan = car.Plan with { StartTyre = TyreCompound.Hard, StopLap = 9 };
        Assert.False(plans.Set(car.DriverName, plan with { StopLap = 1 }).Succeeded);
        Assert.True(plans.Set(car.DriverName, plan).Succeeded);

        RaceSimulationSession race = RaceViewer.CreateTutorialSession(RaceViewer.TutorialLaps, 7, plans.Chosen);

        IReadOnlyList<OwnCarView> cars = race.GetView(Guid.Empty, 1).OwnCars!;
        Assert.Equal((TyreCompound.Hard, 9, false), (cars[0].TyreCompound, cars[0].PlannedStopLap, cars[0].PlannedStopNear));
        Assert.Null(cars[1].PlannedStopLap);
    }

    [Fact]
    public void TheRehearsalHasPlansToMakeAndKeepsThemOutOfTheCareer()
    {
        GameSession career = RaceSummaryTests.StartedSession();
        GameState before = career.State;
        GameSession rehearsal = career.CreateRehearsal();
        Assert.True(rehearsal.Execute(new RunTrackSessionCommand(SessionKind.Qualifying, Simulate: true)).Succeeded);

        var tutorial = new StrategyTutorial();
        Assert.True(RaceStrategyScreen.Run(
            new TestConsole().Width(160).Height(51), new CardReader(tutorial), new Theme(), rehearsal, tutorial: tutorial));

        Assert.All(rehearsal.CurrentWeekend()!.Cars, car => Assert.NotNull(car.Strategy));
        Assert.Same(before, career.State);
    }

    /// <summary>Presses the one key the card on screen asks for.</summary>
    private sealed class CardReader(StrategyTutorial tutorial) : IKeyReader
    {
        public List<string> Seen { get; } = new();

        public bool KeyAvailable => true;

        public ConsoleKeyInfo ReadKey()
        {
            Assert.DoesNotContain(tutorial.Current.Title, Seen);
            Seen.Add(tutorial.Current.Title);
            return Assert.Single(MenuKeys.Asked(tutorial.Current));
        }
    }

    private sealed class Back : IKeyReader
    {
        public bool KeyAvailable => true;

        public ConsoleKeyInfo ReadKey() => new('\u001b', ConsoleKey.Escape, false, false, false);
    }
}
