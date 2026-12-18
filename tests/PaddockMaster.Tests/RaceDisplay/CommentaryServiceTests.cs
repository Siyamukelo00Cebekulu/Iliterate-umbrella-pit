using PaddockMaster.Cli.RaceDisplay.Commentary;
using PaddockMaster.Core;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class CommentaryServiceTests
{
    [Fact]
    public void SameSeedAndEventStreamProduceIdenticalCommentaryWithoutImmediateRepeats()
    {
        CommentaryService first = CreateService(seed: 812, maximumLinesPerTick: 10);
        CommentaryService second = CreateService(seed: 812, maximumLinesPerTick: 10);
        RaceEvent[] events =
        {
            new RaceStartedEvent(20, 20),
            new LapCompletedEvent(1, new[] { "Northstar", "Apex" }),
            new LapCompletedEvent(2, new[] { "Northstar", "Apex" }),
            new LapCompletedEvent(3, new[] { "Apex", "Northstar" }),
            new OvertakeEvent("Northstar", "Apex", 3)
        };
        var context = CreateContext();

        IReadOnlyList<CommentaryLine> firstLines = first.ProcessTick(events, context);
        IReadOnlyList<CommentaryLine> secondLines = second.ProcessTick(events, context);

        Assert.Equal(firstLines, secondLines);
        Assert.NotEqual(firstLines[1].Text, firstLines[2].Text);
        Assert.All(firstLines, line => Assert.DoesNotContain("{", line.Text));
    }

    [Fact]
    public void FloodControlKeepsImportantEventsAndAlwaysRetainsPlayerEvents()
    {
        CommentaryService service = CreateService(seed: 1, maximumLinesPerTick: 3);
        RaceEvent[] events =
        {
            new RaceStartedEvent(20, 20),
            new LapCompletedEvent(1, new[] { "Apex", "Northstar" }),
            new OvertakeEvent("Apex", "Comet", 1),
            new PitCompletedEvent("Northstar", TyreCompound.Hard),
            new MechanicalFailureEvent("Northstar", 1)
        };

        IReadOnlyList<CommentaryLine> lines = service.ProcessTick(events, CreateContext());

        Assert.Equal(3, lines.Count);
        Assert.Contains(lines, line => line.Text.Contains("passes", StringComparison.Ordinal) ||
            line.Text.Contains("Position change", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.EventType == nameof(PitCompletedEvent));
        Assert.Contains(lines, line => line.EventType == nameof(MechanicalFailureEvent));
        Assert.All(
            lines.Where(line =>
                line.EventType is nameof(PitCompletedEvent) or nameof(MechanicalFailureEvent)),
            line => Assert.True(line.InvolvesPlayer));

        RaceEvent[] onlyPlayerEvents =
        {
            new OvertakeEvent("Northstar", "Apex", 2),
            new PitCompletedEvent("Northstar", TyreCompound.Soft),
            new PaceChangedEvent("Northstar", PaceMode.Push),
            new MechanicalFailureEvent("Northstar", 3)
        };
        IReadOnlyList<CommentaryLine> playerLines =
            service.ProcessTick(onlyPlayerEvents, CreateContext());

        Assert.Equal(4, playerLines.Count);
        Assert.All(playerLines, line => Assert.True(line.InvolvesPlayer));
    }

    [Fact]
    public void HistoryIsBoundedToConfiguredRingBufferCapacity()
    {
        CommentaryService service = CreateService(
            seed: 33,
            maximumLinesPerTick: 10,
            bufferCapacity: 4);
        RaceEvent[] events = Enumerable.Range(1, 7)
            .Select(lap => (RaceEvent)new PitCompletedEvent(
                "Northstar",
                lap % 2 == 0 ? TyreCompound.Medium : TyreCompound.Hard))
            .ToArray();

        IReadOnlyList<CommentaryLine> produced =
            service.ProcessTick(events, CreateContext());

        Assert.Equal(4, service.History.Count);
        Assert.Equal(produced.TakeLast(4), service.History);
    }

    [Fact]
    public void APassBetweenTeammatesNamesTheDrivers()
    {
        CommentaryService service = CreateService(seed: 4, maximumLinesPerTick: 10);
        RaceEvent[] events =
        {
            new OvertakeEvent("Helix Motorsport", "Helix Motorsport", 12, "Gabriel Silva", "Carla Reyes"),
            new OvertakeEvent("Helix Motorsport", "Helix Motorsport", 14, "Carla Reyes", "Gabriel Silva")
        };

        IReadOnlyList<CommentaryLine> lines = service.ProcessTick(events, CreateContext());

        Assert.Equal(2, lines.Count);
        Assert.All(lines, line =>
        {
            Assert.Equal(nameof(OvertakeEvent), line.EventType);
            Assert.DoesNotContain("Helix Motorsport passes Helix Motorsport", line.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("{", line.Text, StringComparison.Ordinal);
        });
        Assert.Contains("Gabriel Silva", lines[0].Text, StringComparison.Ordinal);
        Assert.True(
            lines[0].Text.IndexOf("Gabriel Silva", StringComparison.Ordinal) <
                lines[0].Text.IndexOf("Carla Reyes", StringComparison.Ordinal),
            lines[0].Text);
    }

    [Fact]
    public void ASwapBetweenUnnamedTeammatesIsLeftOut()
    {
        CommentaryService service = CreateService(seed: 4, maximumLinesPerTick: 10);

        IReadOnlyList<CommentaryLine> lines = service.ProcessTick(
            new RaceEvent[] { new OvertakeEvent("Apex", "Apex", 3) },
            CreateContext());

        Assert.Empty(lines);
    }

    [Fact]
    public void APassBetweenTeamsStillNamesTheTeams()
    {
        CommentaryService service = CreateService(seed: 4, maximumLinesPerTick: 10);

        CommentaryLine line = Assert.Single(service.ProcessTick(
            new RaceEvent[] { new OvertakeEvent("Apex", "Comet", 3, "Ann Lee", "Bo Kim") },
            CreateContext()));

        Assert.Contains("Apex", line.Text, StringComparison.Ordinal);
        Assert.Contains("Comet", line.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void LoadReadsValidatedJsonContent()
    {
        string path = Path.Combine(
            AppContext.BaseDirectory,
            "content",
            "commentary.json");

        CommentaryService service = CommentaryService.Load(path, seed: 5);
        IReadOnlyList<CommentaryLine> lines = service.ProcessTick(
            new RaceEvent[] { new RaceStartedEvent(20, 20) },
            CreateContext());

        Assert.Single(lines);
        Assert.Contains("20 laps", lines[0].Text);
    }

    private static CommentaryService CreateService(
        int seed,
        int maximumLinesPerTick,
        int bufferCapacity = 200)
    {
        return CommentaryService.Load(
            Path.Combine(AppContext.BaseDirectory, "content", "commentary.json"),
            seed,
            maximumLinesPerTick,
            bufferCapacity);
    }

    private static CommentaryContext CreateContext()
    {
        return new CommentaryContext(
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Northstar"
            });
    }
}
