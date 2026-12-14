using System.Text.Json;
using PaddockMaster.Cli;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

/// <summary>The car view (design board 14), the parts x-ray (board 04c) and Car &amp; parts (board 02).</summary>
public sealed class CarViewTests
{
    [Fact]
    public void CarProfileRanksEveryAreaAgainstTheWholeField()
    {
        GameSession session = CreateSeasonSession(races: 2);
        CarProfileSnapshot car = session.GetCarProfile();

        Assert.Equal(CarProfile.Areas, car.Areas.Select(area => area.Area));
        Assert.All(car.Areas, area =>
        {
            Assert.Equal(LeagueGenerator.TeamCount, area.Teams);
            Assert.InRange(area.Rank, 1, area.Teams);
            Assert.InRange(area.Value, 0, 100);
        });
        Assert.All(car.Strong, area =>
            Assert.True(car.Areas.Single(item => item.Area == area).VersusAverage >= CarProfile.Margin));
        Assert.All(car.Weak, area =>
            Assert.True(car.Areas.Single(item => item.Area == area).VersusAverage <= -CarProfile.Margin));
        Assert.Equal("NO-01", car.CarName);
    }

    [Fact]
    public void BestTracksCoverTheCalendarBestFirstWithResultsAndTheNextRace()
    {
        GameSession session = CreateSeasonSession(races: 2);
        CarProfileSnapshot car = session.GetCarProfile();
        Season season = session.State.Season!;

        Assert.Equal(season.Calendar.Count, car.Circuits.Count);
        Assert.Equal(car.Circuits.OrderByDescending(circuit => circuit.Fit).Select(circuit => circuit.Fit), car.Circuits.Select(circuit => circuit.Fit));
        CircuitFitSnapshot next = Assert.Single(car.Circuits, circuit => circuit.IsNext);
        Assert.Equal(season.CurrentEventIndex + 1, next.Round);
        Assert.Equal(2, car.Circuits.Count(circuit => circuit.BestFinish is not null));
        Assert.All(car.Circuits, circuit => Assert.InRange(circuit.Fit, 0, 100));
    }

    [Fact]
    public void SuggestionsAreUpgradesTheTeamCanStartOrIsBuilding()
    {
        GameSession session = CreateSeasonSession(races: 0);
        Assert.True(session.Execute(new StartPartProjectCommand(CarPart.Floor, "v2a")).Succeeded);
        CarProfileSnapshot car = session.GetCarProfile();

        Assert.NotEmpty(car.Suggestions);
        Assert.All(car.Suggestions, suggestion =>
        {
            SpecNodeSnapshot spec = session.GetPartTree(suggestion.Part).Specs.Single(item => item.Id == suggestion.SpecId);
            Assert.Contains(spec.Status, new[] { SpecStatus.Available, SpecStatus.Building });
            Assert.Equal(spec.Status == SpecStatus.Building, suggestion.Building);
            Assert.True(suggestion.AreaGain > 0);
        });
        Assert.Contains(car.Suggestions, suggestion => suggestion.DriverNumber == 1);
        Assert.Contains(car.Suggestions, suggestion => suggestion.StaffRole == StaffRules.TechnicalDirector);
    }

    [Fact]
    public void ReadingTheCarProfileChangesNothing()
    {
        GameSession session = CreateSeasonSession(races: 1);
        string before = JsonSerializer.Serialize(session.State);

        session.GetCarProfile();

        Assert.Equal(before, JsonSerializer.Serialize(session.State));
    }

    [Fact]
    public void XRayLightsOnlyTheChosenPart()
    {
        foreach (CarPart part in CarDevelopment.AllParts)
        {
            int lit = 0;
            for (int y = 0; y < CarSprite.Height; y++)
            {
                for (int x = 0; x < CarSprite.Width; x++)
                {
                    lit += CarSprite.IsPart(part, x, y) ? 1 : 0;
                }
            }

            Assert.True(lit > 20, $"{part} has {lit} pixels");
        }

        var theme = new Theme(ascii: true);
        IReadOnlyList<string> gearbox = CarSprite.XRay(CarPart.Gearbox, 32, 4, theme);
        IReadOnlyList<string> wing = CarSprite.XRay(CarPart.FrontWing, 32, 4, theme);
        Assert.Equal(4, gearbox.Count);
        string Plain(IReadOnlyList<string> rows) => string.Join('\n', rows.Select(Spectre.Console.Markup.Remove));
        Assert.All(gearbox, row => Assert.Equal(32, Spectre.Console.Markup.Remove(row).Length));
        Assert.Contains('#', Plain(gearbox));
        // The car faces left: the front wing lights up at the nose, the gearbox at the back.
        int FirstLit(IReadOnlyList<string> rows) => rows.Select(Spectre.Console.Markup.Remove)
            .Select(row => row.IndexOf('#')).Where(index => index >= 0).Min();
        Assert.True(FirstLit(wing) < FirstLit(gearbox));
    }

    [Fact]
    public void WornPartsPutReplaceFirstOtherwiseTheUpgradeTree()
    {
        var part = new PartSnapshot(CarPart.Gearbox, "Gearbox", "v1", 18, 1, "HIGH", 240_000, false);

        Assert.Equal(CarPartsRenderer.PartAction.Replace, CarPartsRenderer.PrimaryAction(part));
        Assert.Equal(CarPartsRenderer.PartAction.StartProject, CarPartsRenderer.PrimaryAction(part with { Condition = 90, Risk = "low" }));
        Assert.Equal(CarPartsRenderer.PartAction.Detail, CarPartsRenderer.PrimaryAction(part with { Condition = 90, Risk = "low", Building = true }));
        Assert.Contains("a failure at Spa retires the car", CarPartsRenderer.PartAdvice(part, "Spa"));
    }

    [Theory]
    [InlineData(80, 24)]
    [InlineData(120, 40)]
    public void CarAndPartsDrawsTheXRayAtEverySize(int width, int height)
    {
        GameSession session = CreateSeasonSession(races: 0);
        var console = new TestConsole().Width(width).Height(height);
        ManagementScreen screen = CreateScreen(console, session);
        var renderer = new CarPartsRenderer(new Theme());

        screen.Browse(
            "Car & parts",
            9,
            4,
            (index, inner) => renderer.CarParts(session.GetSnapshot().Team!, index, inner, screen.BodyRows),
            "ARROWS move  ENTER select  R replace  D detail  ESC back");

        string[] frame = LastFrame(console.Output);
        Assert.Equal(height - 1, frame.Length);
        Assert.All(frame, line => Assert.Equal(width, line.Length));
        string text = string.Join('\n', frame);
        Assert.Contains("FLOOR v1", text);
        Assert.Contains("key at SIL", text);
        int brailleRows = frame.Count(line => line.Any(ch => ch is > '⠀' and <= '⣿'));
        Assert.True(brailleRows >= 4, $"{brailleRows} rows of car");
        if (height > 24)
        {
            Assert.True(brailleRows > 5, "a taller terminal draws a bigger car");
        }
    }

    [Fact]
    public void CarTabFitsAtLargerSizesAndKeepsTheSelectionInView()
    {
        GameSession session = CreateSeasonSession(races: 1);
        CarProfileSnapshot car = session.GetCarProfile();
        var renderer = new TeamViewRenderer(new Theme());
        int last = car.Suggestions.Count - 1;

        foreach ((int width, int height) in new[] { (80, 24), (120, 40) })
        {
            var console = new TestConsole().Width(width).Height(height);
            ManagementScreen screen = CreateScreen(console, session);
            screen.Browse(
                "Team view",
                car.Suggestions.Count,
                last,
                (index, inner) => renderer.Body(session.GetSnapshot(), TeamTab.Car, index, inner, screen.BodyRows, car),
                TeamViewRenderer.Hints(TeamTab.Car));

            string[] frame = LastFrame(console.Output);
            Assert.Equal(height - 1, frame.Length);
            Assert.All(frame, line => Assert.Equal(width, line.Length));
            UpgradeSuggestionSnapshot selected = car.Suggestions[last];
            Assert.Contains(frame, line => line.Contains("▸ ") && line.Contains($"{selected.PartName} {selected.SpecId}"));
        }
    }

    private static GameSession CreateSeasonSession(int races)
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Assert.True(session.Execute(new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand(8, 6)).Succeeded);
        for (int race = 0; race < races; race++)
        {
            Assert.True(session.Execute(new CompleteCurrentSeasonRaceCommand()).Succeeded);
            Assert.True(session.Execute(new AdvanceToNextSeasonEventCommand()).Succeeded);
        }

        return session;
    }

    private static ManagementScreen CreateScreen(TestConsole console, GameSession session) => new(
        console,
        new KeyQueue(new[] { new ConsoleKeyInfo('\0', ConsoleKey.Escape, false, false, false) }),
        new Theme(),
        session.GetSnapshot,
        animate: false,
        sleep: _ => { });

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
}
