using System.Text.RegularExpressions;
using PaddockMaster.Cli.Help;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;
using PaddockMaster.Tests.RaceDisplay;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class HelpTests
{
    private static readonly HelpContent Content = HelpContent.Load(HelpContent.DefaultPath);

    [Fact]
    public void ShippedContentLoadsWithTheGlossaryLast()
    {
        Assert.True(Content.Topics.Count >= 10);
        Assert.Equal(HelpContent.GlossaryId, Content.Topics[^1].Id);
        Assert.All(
            Content.Topics.SelectMany(topic => topic.Body),
            line => Assert.True(line.Length <= HelpContent.MaxLineWidth, line));
    }

    [Theory]
    [InlineData("GAP")]
    [InlineData("INT")]
    [InlineData("Tyre age")]
    [InlineData("Pit window")]
    [InlineData("Undercut")]
    public void GlossaryExplainsTheTermsTheRaceScreenUses(string term)
    {
        Assert.Contains(Content.Glossary, entry => entry.Term == term);
        Assert.NotNull(Content.Find(term).Topic);
    }

    [Fact]
    public void EveryHelpReferenceInTheContentLeadsSomewhere()
    {
        string[] references = Content.Topics
            .SelectMany(topic => topic.Body)
            .SelectMany(line => Regex.Matches(line, @"\bhelp ([a-z]+)(?=,|\s*$)").Select(match => match.Groups[1].Value))
            .Distinct()
            .ToArray();

        Assert.NotEmpty(references);
        Assert.All(references, reference => Assert.NotNull(Content.Find(reference).Topic));
    }

    [Theory]
    [InlineData("pit", "pit")]
    [InlineData("PIT", "pit")]
    [InlineData("box", "pit")]
    [InlineData("undercut", "strategy")]
    [InlineData("glossary", "glossary")]
    [InlineData("manag", "management")]
    public void FindResolvesIdsAliasesAndPrefixes(string query, string expectedId)
    {
        Assert.Equal(expectedId, Content.Find(query).Topic?.Id);
    }

    [Fact]
    public void FindShowsAGlossaryTermOnItsOwnPage()
    {
        HelpTopic topic = Content.Find("gap").Topic!;

        Assert.Equal("GAP", topic.Title);
        Assert.Contains("leader", topic.Body[0]);
    }

    [Fact]
    public void FindExplainsUnknownAndAmbiguousQueries()
    {
        HelpLookup unknown = Content.Find("banana");
        HelpLookup ambiguous = Content.Find("p");

        Assert.Null(unknown.Topic);
        Assert.Contains("No help for `banana`", unknown.Message);
        Assert.Null(ambiguous.Topic);
        Assert.Contains("more than one", ambiguous.Message);
        Assert.Null(Content.Find(null).Message);
    }

    [Fact]
    public void ParseRejectsLongLinesAndDuplicateNames()
    {
        string longLine = new('x', HelpContent.MaxLineWidth + 1);
        Assert.Throws<InvalidDataException>(() => HelpContent.Parse(
            $$"""{"topics":[{"id":"a","title":"A","body":["{{longLine}}"]}]}"""));
        Assert.Throws<InvalidDataException>(() => HelpContent.Parse(
            """{"topics":[{"id":"a","title":"A","body":["x"]},{"id":"b","title":"B","aliases":["a"],"body":["y"]}]}"""));
    }

    [Theory]
    [InlineData("help", null)]
    [InlineData("help pit", "pit")]
    [InlineData("h tyre age", "tyre age")]
    [InlineData("?", null)]
    [InlineData("? gap", "gap")]
    [InlineData("?gap", "gap")]
    public void ParserTurnsHelpAndQuestionMarkIntoShowHelp(string input, string? topic)
    {
        CommandParseResult result = CommandParser.Parse(input);

        Assert.Equal(new ShowHelpCommand(topic), result.Command);
    }

    [Fact]
    public void OverlayNavigatesTheIndexAndScrollsTopics()
    {
        var overlay = new HelpOverlay(Content, new Theme(noColor: true));
        overlay.Open();

        Assert.Null(overlay.Topic);
        overlay.HandleKey(Key(ConsoleKey.UpArrow));
        overlay.HandleKey(Key(ConsoleKey.Enter));
        Assert.Equal(HelpContent.GlossaryId, overlay.Topic?.Id);

        _ = overlay.Build(80, 24);
        overlay.HandleKey(Key(ConsoleKey.DownArrow));
        Assert.Equal(1, overlay.Scroll);
        overlay.HandleKey(Key(ConsoleKey.Backspace));
        Assert.Null(overlay.Topic);
        Assert.True(overlay.IsOpen);
        Assert.False(overlay.HandleKey(Key(ConsoleKey.Escape)));
        Assert.False(overlay.IsOpen);
    }

    [Fact]
    public void EveryTopicFitsAnEightyByTwentyFourFrame()
    {
        var overlay = new HelpOverlay(Content, new Theme(noColor: true));
        foreach (HelpTopic topic in Content.Topics.Prepend(null!))
        {
            overlay.Open(topic?.Id);
            var console = new TestConsole().Width(80).Height(24);
            console.Write(overlay.Build(80, 24, "RACE PAUSED"));

            string[] lines = console.Output.Replace("\r", string.Empty).TrimEnd('\n').Split('\n');
            Assert.Equal(24, lines.Length);
            Assert.All(lines, line => Assert.True(line.TrimEnd().Length <= 80, line));
            Assert.Contains("ESC close", console.Output);
        }
    }

    [Fact]
    public async Task QuestionMarkOpensHelpPausesAndEscapeRestores()
    {
        var session = new StubSession();
        PitWallScreenHost host = CreateHost(session, Keys("?"), out TestConsole console);

        await RunBrieflyAsync(host);

        Assert.True(host.IsHelpOpen);
        Assert.True(host.IsPaused);
        Assert.Contains("RACE PAUSED", console.Output);

        PitWallScreenHost closing = CreateHost(
            new StubSession(),
            Keys("?").Append(Key(ConsoleKey.Escape)).Concat(Keys("pit now\r")),
            out _);
        await RunBrieflyAsync(closing);

        Assert.False(closing.IsHelpOpen);
        Assert.False(closing.IsPaused);
    }

    [Fact]
    public async Task HelpKeepsThePauseTheRaceAlreadyHad()
    {
        PitWallScreenHost host = CreateHost(
            new StubSession(),
            Keys(" ?").Append(Key(ConsoleKey.Escape)),
            out _);

        await RunBrieflyAsync(host);

        Assert.False(host.IsHelpOpen);
        Assert.True(host.IsPaused);
    }

    [Fact]
    public async Task TypedHelpOpensTheTopicAndKeysDoNotLeakIntoTheCommandLine()
    {
        var session = new StubSession();
        PitWallScreenHost host = CreateHost(session, Keys("help pit\rpit now\r"), out _);

        await RunBrieflyAsync(host);

        Assert.True(host.IsHelpOpen);
        Assert.Equal("pit", host.HelpTopic?.Id);
        Assert.Empty(session.Submitted);
    }

    private static PitWallScreenHost CreateHost(
        StubSession session,
        IEnumerable<ConsoleKeyInfo> keys,
        out TestConsole console)
    {
        console = new TestConsole().Width(80).Height(24);
        return new PitWallScreenHost(
            console,
            session,
            Guid.Empty,
            new Theme(noColor: true),
            new RacePacer((_, token) => Task.Delay(TimeSpan.FromMilliseconds(1), token)),
            new BufferedKeys(keys),
            Content);
    }

    private static async Task RunBrieflyAsync(PitWallScreenHost host)
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.RunAsync(1, cancellation.Token));
    }

    private static ConsoleKeyInfo Key(ConsoleKey key)
    {
        return new ConsoleKeyInfo('\0', key, false, false, false);
    }

    private static IEnumerable<ConsoleKeyInfo> Keys(string text)
    {
        return text.Select(character => new ConsoleKeyInfo(
            character,
            character switch
            {
                '\r' => ConsoleKey.Enter,
                ' ' => ConsoleKey.Spacebar,
                '?' => ConsoleKey.Oem2,
                _ => (ConsoleKey)char.ToUpperInvariant(character)
            },
            false,
            false,
            false));
    }

    private sealed class StubSession : IRaceSession
    {
        public List<PitWallCommand> Submitted { get; } = new();

        public bool IsFinished => false;

        public RaceView GetView(Guid teamId)
        {
            return new RaceView(
                1,
                20,
                TimeSpan.Zero,
                RaceSessionPhase.Racing,
                RaceFlagState.Green,
                true);
        }

        public IReadOnlyList<RaceEvent> DrainEvents() => Array.Empty<RaceEvent>();

        public RaceCommandSubmission Submit(PitWallCommand command)
        {
            Submitted.Add(command);
            return new RaceCommandSubmission(RaceCommandSubmissionStatus.Queued, AppliesOnLap: 2);
        }

        public void Step()
        {
        }
    }
}
