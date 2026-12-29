using System.Text.Json;
using PaddockMaster.Cli;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class CarDevelopmentTests
{
    [Fact]
    public void NewTeamsStartOnNewOriginalPartsThatChangeNothing()
    {
        GameSession session = CreateSession();
        Team team = session.State.PlayerTeam!;

        IReadOnlyList<FittedPart> parts = CarDevelopment.PartsOf(team);
        Assert.Equal(9, parts.Count);
        Assert.All(parts, part => Assert.Equal((CarDevelopment.BaseSpec, 100), (part.Spec, part.Condition)));
        Assert.All(CarDevelopment.AttributeDeltas(team).Values, delta => Assert.Equal(0, delta));
        Assert.Equal(2, CarDevelopment.Slots(team));
    }

    [Fact]
    public void EveryPartHasATreeOfTwoBranchesAndADurableSpec()
    {
        foreach (CarPart part in CarDevelopment.AllParts)
        {
            string[] ids = CarDevelopment.SpecsFor(part).Select(spec => spec.Id).ToArray();
            Assert.Equal(new[] { "v1", "v2a", "v3a", "v2b", "v3b", "v2c" }, ids);
            Assert.Equal("v2a", CarDevelopment.Spec(part, "v3a").Parent);
            Assert.True(CarDevelopment.Spec(part, "v2c").WearFactor < 1);
            Assert.True(CarDevelopment.Spec(part, "v3a").Cost > CarDevelopment.Spec(part, "v2a").Cost);
        }
    }

    [Fact]
    public void StartingAProjectPaysForItAndFillsASlot()
    {
        GameSession session = CreateSession();
        int budget = session.State.PlayerTeam!.Budget;
        PartSpec spec = CarDevelopment.Spec(CarPart.Floor, "v2a");

        CommandResult result = session.Execute(new StartPartProjectCommand(CarPart.Floor, "v2a"));

        Assert.True(result.Succeeded, result.Error);
        Team team = session.State.PlayerTeam!;
        Assert.Equal(budget - spec.Cost, team.Budget);
        PartProject project = Assert.Single(CarDevelopment.ProjectsOf(team));
        Assert.Equal((CarPart.Floor, "v2a", 3), (project.Part, project.Spec, project.RacesRemaining));
        Assert.Contains(result.Events, gameEvent => gameEvent is PartProjectStartedEvent);
    }

    [Fact]
    public void ProjectsAreLimitedBySlotsOnePerPartAndTheTree()
    {
        GameSession session = CreateSession();

        Assert.False(session.Execute(new StartPartProjectCommand(CarPart.Floor, "v3a")).Succeeded);
        Assert.True(session.Execute(new StartPartProjectCommand(CarPart.Floor, "v2a")).Succeeded);
        CommandResult samePart = session.Execute(new StartPartProjectCommand(CarPart.Floor, "v2b"));
        Assert.False(samePart.Succeeded);
        Assert.Contains("already has a project", samePart.Error);
        Assert.True(session.Execute(new StartPartProjectCommand(CarPart.Brakes, "v2a")).Succeeded);
        CommandResult full = session.Execute(new StartPartProjectCommand(CarPart.Gearbox, "v2a"));
        Assert.False(full.Succeeded);
        // The refusal says when to come back.
        int races = session.State.PlayerTeam!.PartProjects!.Min(project => project.RacesRemaining);
        Assert.Equal($"Slots full: next free in {races} races.", full.Error);
    }

    [Fact]
    public void AFinishedProjectFitsTheNewSpecAndClosesTheOtherBranch()
    {
        Team team = CreateSession().State.PlayerTeam! with
        {
            PartProjects = new[] { new PartProject(CarPart.Floor, "v2a", 1, 3, 800_000, 100) }
        };
        CarAttributes before = new CarRatingResolver().Resolve(team).Attributes;

        PartRaceReport report = CarDevelopment.AfterRace(team, CircuitProfile.Neutral, new SeededRandom(1));
        team = team with { Parts = report.Parts, PartProjects = report.Projects };

        FittedPart floor = CarDevelopment.PartsOf(team).Single(part => part.Part == CarPart.Floor);
        Assert.Equal(("v2a", 100), (floor.Spec, floor.Condition));
        Assert.Empty(report.Projects);
        CarAttributes after = new CarRatingResolver().Resolve(team).Attributes;
        Assert.Equal(before.Downforce + 5, after.Downforce);
        Assert.Equal(before.DragEfficiency - 2, after.DragEfficiency);
        Assert.Null(CarDevelopment.BlockReason(team, CarDevelopment.Spec(CarPart.Floor, "v3a")));
        Assert.StartsWith("Closed", CarDevelopment.BlockReason(team, CarDevelopment.Spec(CarPart.Floor, "v2b")));
        Assert.StartsWith("Closed", CarDevelopment.BlockReason(team, CarDevelopment.Spec(CarPart.Floor, "v3b")));
    }

    [Fact]
    public void AFailedProjectRefundsHalfAndLeavesThePartAsItWas()
    {
        Team team = CreateSession().State.PlayerTeam! with
        {
            PartProjects = new[] { new PartProject(CarPart.Floor, "v2a", 1, 3, 800_000, 0) }
        };

        PartRaceReport report = CarDevelopment.AfterRace(team, CircuitProfile.Neutral, new SeededRandom(1));

        var finished = Assert.Single(report.Finished);
        Assert.False(finished.Succeeded);
        Assert.Equal(400_000, finished.Refund);
        Assert.Equal("v1", report.Parts.Single(part => part.Part == CarPart.Floor).Spec);
    }

    [Fact]
    public void WornPartsCostReliabilityAndANewPartRestoresIt()
    {
        GameSession session = CreateSession();
        Team team = session.State.PlayerTeam!;
        int reliability = new CarRatingResolver().Resolve(team).Attributes.Reliability;
        Team worn = team with
        {
            Parts = CarDevelopment.PartsOf(team)
                .Select(part => part.Part == CarPart.Gearbox ? part with { Condition = 10 } : part)
                .ToArray()
        };

        Assert.Equal(reliability - 6, new CarRatingResolver().Resolve(worn).Attributes.Reliability);
        // 20 points under the threshold: 20 x 20 x 0.35 = 140, scaled by the chief mechanic.
        Assert.Equal(
            (int)Math.Round(140 * StaffRules.EffectsOf(worn).FailureRiskScale),
            CarDevelopment.FailureRisk(worn));
        Assert.Equal("HIGH", CarDevelopment.Risk(10));

        string path = Path.Combine(Path.GetTempPath(), $"paddock-parts-{Guid.NewGuid():N}.json");
        try
        {
            GameStore.Save(path, session.State with { PlayerTeam = worn });
            session = GameStore.Restore(path, CreateNamePools());
        }
        finally
        {
            File.Delete(path);
        }

        CommandResult replaced = session.Execute(new ReplacePartCommand(CarPart.Gearbox));
        Assert.True(replaced.Succeeded, replaced.Error);
        Assert.Equal(100, CarDevelopment.PartsOf(session.State.PlayerTeam!).Single(part => part.Part == CarPart.Gearbox).Condition);
        Assert.Equal(team.Budget - CarDevelopment.ReplaceCost(CarPart.Gearbox), session.State.PlayerTeam!.Budget);
        Assert.False(session.Execute(new ReplacePartCommand(CarPart.Gearbox)).Succeeded);
    }

    [Fact]
    public void RacingWearsEveryCarsPartsAndMovesProjectsOn()
    {
        GameSession session = CreateSession();
        Assert.True(session.Execute(new StartPartProjectCommand(CarPart.RearWing, "v2b")).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand(8, 8)).Succeeded);

        Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);

        Team team = session.State.PlayerTeam!;
        Assert.All(CarDevelopment.PartsOf(team), part => Assert.InRange(part.Condition, 70, 99));
        Assert.Equal(2, Assert.Single(CarDevelopment.ProjectsOf(team)).RacesRemaining);
        Assert.All(session.State.AiTeams!, aiTeam =>
            Assert.All(CarDevelopment.PartsOf(aiTeam), part => Assert.True(part.Condition < 100)));
    }

    [Fact]
    public void UpgradesPayOffDifferentlyByCircuit()
    {
        CarAttributes car = CarAttributes.Uniform(70);
        PartSpec v1 = CarDevelopment.Spec(CarPart.RearWing, "v1");
        PartSpec highDownforce = CarDevelopment.Spec(CarPart.RearWing, "v2a");
        PartSpec lowDrag = CarDevelopment.Spec(CarPart.RearWing, "v2b");
        CircuitProfile suzuka = SeasonCalendar.Find("Suzuka").Character;
        CircuitProfile monza = SeasonCalendar.Find("Monza").Character;

        Assert.True(CarDevelopment.LapTimeEffect(car, v1, highDownforce, suzuka) <
            CarDevelopment.LapTimeEffect(car, v1, highDownforce, monza));
        Assert.True(CarDevelopment.LapTimeEffect(car, v1, lowDrag, monza) < 0);
        Assert.True(CarDevelopment.LapTimeEffect(car, v1, lowDrag, monza) <
            CarDevelopment.LapTimeEffect(car, v1, lowDrag, suzuka));
    }

    [Fact]
    public void SavesWithoutPartsLoadOnNewParts()
    {
        GameSession session = CreateSession();
        Assert.True(session.Execute(new StartPartProjectCommand(CarPart.Ers, "v2c")).Succeeded);
        string json = GameStore.Serialize(session.State);
        GameState loaded = JsonSerializer.Deserialize<GameState>(json)!;
        Assert.Equal(session.State.PlayerTeam!.PartProjects, loaded.PlayerTeam!.PartProjects);

        Team legacy = loaded.PlayerTeam with { Parts = null, PartProjects = null };
        Assert.Equal(9, CarDevelopment.PartsOf(legacy).Count);
        Assert.Empty(CarDevelopment.ProjectsOf(legacy));
    }

    [Fact]
    public void CarAndPartsScreenFitsEightyByTwentyFour()
    {
        GameSession session = CreateSession();
        Assert.True(session.Execute(new StartPartProjectCommand(CarPart.Floor, "v2a")).Succeeded);
        var console = new TestConsole().Width(80).Height(24);
        ManagementScreen screen = CreateScreen(console, session);
        var renderer = new CarPartsRenderer(new Theme());

        screen.Browse(
            "Car & parts · NO-01",
            9,
            1,
            (index, width) => renderer.CarParts(session.GetSnapshot().Team!, index, width, screen.BodyRows),
            "ARROWS move  ENTER select  R replace  D detail  ESC back");

        string[] frame = LastFrame(console.Output);
        Assert.Equal(23, frame.Length);
        Assert.All(frame, line => Assert.Equal(80, line.Length));
        string text = string.Join('\n', frame);
        Assert.Contains("CAR & PARTS · NO-01", text);
        Assert.Contains("PART      SPEC CONDITION     LEFT  RISK", text);
        Assert.Contains("Power unit", text);
        Assert.Contains("ERS", text);
        Assert.Contains("GEARBOX v1 ·", text);
        Assert.Contains("PERFORMANCE", text);
        Assert.DoesNotContain("key at", text);
        Assert.Contains("SLOTS 1/2", text);
        Assert.Contains("Floor v2a", text);
        Assert.Contains("downforce +", text);
        Assert.Contains("free slot", text);
        Assert.Contains("▶ START PROJECT", text);
        // The x-ray car is drawn in braille between the part title and PERFORMANCE.
        Assert.Contains(frame, line => line.Any(ch => ch is > '\u2800' and <= '\u28FF'));
    }

    [Fact]
    public void DevelopmentTreeScreenFitsAndShowsWhatIsLocked()
    {
        GameSession session = CreateSession();
        var console = new TestConsole().Width(80).Height(24);
        ManagementScreen screen = CreateScreen(console, session);
        var renderer = new CarPartsRenderer(new Theme());

        screen.Browse(
            "Development · Floor",
            5,
            0,
            (index, width) => renderer.Tree(session.GetPartTree(CarPart.Floor), index, "SPA", width),
            "ARROWS pick  ENTER start  LEFT/RIGHT other part  ESC back");

        string[] frame = LastFrame(console.Output);
        Assert.Equal(23, frame.Length);
        Assert.All(frame, line => Assert.Equal(80, line.Length));
        string text = string.Join('\n', frame);
        Assert.Contains("FITTED  Floor v1", text);
        Assert.Contains("v2a HIGH DOWNFORCE", text);
        Assert.Contains("v3a GROUND EFFECT", text);
        Assert.Contains("locked", text);
        Assert.Contains("ready", text);
        Assert.Contains("Lap time", text);
        Assert.Contains("SPA", text);
    }

    private static GameSession CreateSession()
    {
        GameSession session = GameSession.Create(2026, CreateNamePools());
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        return session;
    }

    private static ManagementScreen CreateScreen(TestConsole console, GameSession session)
    {
        return new ManagementScreen(
            console,
            new KeyQueue(new[] { new ConsoleKeyInfo('\0', ConsoleKey.Escape, false, false, false) }),
            new Theme(),
            session.GetSnapshot,
            animate: false,
            sleep: _ => { });
    }

    private static string[] LastFrame(string output)
    {
        string text = output.Replace("\r", string.Empty);
        int start = text.LastIndexOf('╔');
        int end = text.IndexOf('╝', start);
        return text[start..(end + 1)].Split('\n');
    }

    private sealed class KeyQueue : IKeyReader
    {
        private readonly Queue<ConsoleKeyInfo> _keys;

        public KeyQueue(IEnumerable<ConsoleKeyInfo> keys)
        {
            _keys = new Queue<ConsoleKeyInfo>(keys);
        }

        public bool KeyAvailable => _keys.Count > 0;

        public ConsoleKeyInfo ReadKey() => _keys.Dequeue();
    }

    private static NamePools CreateNamePools()
    {
        return new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
    }
}
