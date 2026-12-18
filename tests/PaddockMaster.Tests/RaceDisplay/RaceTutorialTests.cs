using System.Threading.Channels;
using PaddockMaster.Cli;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.RaceDisplay.Tutorial;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class RaceTutorialTests
{
    private static TutorialSignals Signals(
        int ticks = 0,
        bool paused = false,
        int car = 1,
        PitWallScreenFocus focus = PitWallScreenFocus.PitWall,
        bool helpOpen = false,
        int speed = 1,
        int pace = 0,
        int pits = 0,
        int helps = 0) =>
        new(ticks, paused, car, focus, helpOpen, speed, pace, pits, helps);

    [Fact]
    public void TheFirstStepPausesTheRaceAndClosesWhenThePlayerResumes()
    {
        var tutorial = new RaceTutorial();

        Assert.True(tutorial.HoldsAt(0));
        Assert.Equal(TutorialRequest.Pause, tutorial.Update(Signals()));
        Assert.Equal("THE PIT WALL", tutorial.Current!.Title);
        Assert.False(tutorial.HoldsAt(0));

        Assert.Equal(TutorialRequest.None, tutorial.Update(Signals(paused: true)));
        Assert.NotNull(tutorial.Current);

        Assert.Equal(TutorialRequest.None, tutorial.Update(Signals(paused: false)));
        Assert.Null(tutorial.Current);
    }

    [Fact]
    public void TheNextStepWaitsALapAndTheRaceHoldsForIt()
    {
        var tutorial = new RaceTutorial();
        tutorial.Update(Signals(paused: true));
        tutorial.Update(Signals(ticks: 0, paused: false));

        Assert.False(tutorial.HoldsAt(RaceTutorial.TicksBetweenSteps - 1));
        Assert.Equal(TutorialRequest.None, tutorial.Update(Signals(ticks: RaceTutorial.TicksBetweenSteps - 1)));
        Assert.Null(tutorial.Current);

        Assert.True(tutorial.HoldsAt(RaceTutorial.TicksBetweenSteps));
        Assert.Equal(TutorialRequest.Pause, tutorial.Update(Signals(ticks: RaceTutorial.TicksBetweenSteps)));
        Assert.Equal("YOUR CARS", tutorial.Current!.Title);
    }

    [Fact]
    public void AStepIsOnlyDoneWhenThePlayerDoesWhatItAsks()
    {
        var tutorial = new RaceTutorial(new[]
        {
            new TutorialStep("PACE", new[] { "Pace." }, "Press +.", (start, now) => now.PaceChanges > start.PaceChanges)
        });
        tutorial.Update(Signals(pace: 2));

        // Something else happens: the step stays.
        Assert.Equal(TutorialRequest.None, tutorial.Update(Signals(paused: true, pace: 2, car: 2)));
        Assert.NotNull(tutorial.Current);

        // The pace changes: the step closes and the race resumes.
        Assert.Equal(TutorialRequest.Resume, tutorial.Update(Signals(paused: true, pace: 3)));
        Assert.Null(tutorial.Current);
        Assert.True(tutorial.IsFinished);
        Assert.False(tutorial.HoldsAt(100));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryCardFitsWithoutCuttingAndHidesTheHighlightMarks(bool ascii)
    {
        RaceTutorial tutorial = new();
        for (int index = 0; index < tutorial.Steps.Count; index++)
        {
            TutorialStep step = tutorial.Steps[index];
            var console = new TestConsole().Width(80);
            console.Write(TutorialCard.Build(new Theme(ascii: ascii), step, index + 1, tutorial.Steps.Count, paused: true, width: 80));

            string output = console.Output;
            Assert.DoesNotContain("...", output);
            Assert.DoesNotContain("{", output);
            Assert.DoesNotContain("`", output);
            foreach (string line in step.Lines)
            {
                Assert.Contains(TutorialCard.Plain(line), output);
            }

            Assert.Contains(TutorialCard.Plain(step.Task), output);
        }
    }

    [Fact]
    public void TheCardColoursPlacesToLookAndKeysToPress()
    {
        TutorialStep step = new RaceTutorial().Steps[0];
        var console = new TestConsole().Width(80).Colors(Spectre.Console.ColorSystem.TrueColor).EmitAnsiSequences();
        console.Write(TutorialCard.Build(new Theme(), step, 1, 10, paused: true, width: 80));

        string output = console.Output;
        // {TIMING} in light blue, so the eye goes to the timing panel.
        Assert.Contains("\u001b[1;38;2;90;200;255mTIMING", output);
        // `SPACE` as an amber keycap.
        Assert.Contains("48;2;255;176;0mSPACE", output);
        // The heading is a light-blue bar, so the card itself is easy to spot.
        Assert.Contains("48;2;90;200;255m TUTORIAL", output);
    }

    [Fact]
    public void TheCardFitsTheSmallestTerminalUnderThePitWall()
    {
        var console = new TestConsole().Width(80).Height(24);
        var host = RaceViewer.CreateTutorialHost(console, RaceViewer.TutorialLaps, 7, new Theme());
        host.Tutorial!.Update(Signals());

        host.RenderOnce();

        // Live draws the frame, then redraws it in place: check the first one.
        // The redraw starts straight after the first frame's last line.
        string[] lines = console.Output.Replace("\r", string.Empty).Split('\n').Take(24).ToArray();
        lines[^1] = lines[^1][..lines[^1].IndexOf('╝')] + "╝";
        Assert.StartsWith("LAP", lines[0]);
        Assert.StartsWith("╚", lines[^1]);
        Assert.All(lines, line => Assert.True(line.Length <= 80, line));
        string output = string.Join('\n', lines);
        Assert.Contains("TUTORIAL · 1/10 · THE PIT WALL", output);
        Assert.Contains("Press SPACE to start the race.", output);
        Assert.Contains("TIMING", output);
    }

    [Fact]
    public void TheTutorialRaceGivesThePlayerTwoCars()
    {
        RaceSimulationSession session = RaceViewer.CreateTutorialSession(RaceViewer.TutorialLaps, 7);

        RaceView view = session.GetView(Guid.Empty, 1);

        Assert.Equal(2, view.OwnCars!.Count);
        Assert.Equal(2, view.TimingRows!.Count(row => row.IsPlayerCar));
        Assert.Equal("SIL", view.CircuitCode);
    }

    [Fact]
    public async Task APlayerWhoFollowsEveryStepFinishesTheTutorialAndTheRace()
    {
        var console = new TestConsole().Width(120).Height(30);
        PitWallScreenHost? host = null;
        bool At(string title) => host?.Tutorial?.Current?.Title == title;
        var script = new List<(Func<bool> Ready, ConsoleKeyInfo Key)>();
        void Press(string title, params ConsoleKeyInfo[] keys)
        {
            foreach (ConsoleKeyInfo key in keys)
            {
                script.Add((() => At(title), key));
            }
        }

        Press("THE PIT WALL", Char(' '));
        Press("YOUR CARS", Char('2'));
        Press("PACE", Char('+'));
        Press("TIMING SCREEN", Key(ConsoleKey.F2));
        Press("TRACK MAP", Key(ConsoleKey.F7));
        Press("BACK TO THE WALL", Key(ConsoleKey.F1));
        Press("PIT STOPS", Type("pit 2 now hard"));
        Press("RACE SPEED", Type("speed 4"));
        Press("HELP", Char('?'));
        script.Add((() => host?.IsHelpOpen == true, Key(ConsoleKey.Escape)));

        host = RaceViewer.CreateTutorialHost(
            console,
            RaceViewer.TutorialLaps,
            7,
            new Theme(noColor: true),
            new RacePacer(async (_, _) => await Task.Yield()),
            new ScriptedKeys(script),
            // A slow frame once the last card is up: the rest of the race runs
            // between two frames, as it can on a busy machine.
            (_, token) => Task.Delay(At("YOU'RE READY") ? 500 : 1, token));

        await host.RunAsync(1).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.True(host.Tutorial!.IsFinished);
        Assert.Contains("CHEQUERED FLAG", console.Output);
        Assert.Contains("TUTORIAL · 10/10 · YOU'RE READY", console.Output);
    }

    private static ConsoleKeyInfo Char(char value) => new(value, ConsoleKey.NoName, false, false, false);

    private static ConsoleKeyInfo Key(ConsoleKey key) => new('\0', key, false, false, false);

    private static ConsoleKeyInfo[] Type(string text) =>
        text.Select(Char).Append(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false)).ToArray();

    /// <summary>Sends each key once its condition holds, like a player reading the card first.</summary>
    private sealed class ScriptedKeys : IRaceKeyInput
    {
        private readonly IReadOnlyList<(Func<bool> Ready, ConsoleKeyInfo Key)> _script;

        public ScriptedKeys(IReadOnlyList<(Func<bool> Ready, ConsoleKeyInfo Key)> script)
        {
            _script = script;
        }

        public async Task ReadKeysAsync(ChannelWriter<ConsoleKeyInfo> writer, CancellationToken cancellationToken)
        {
            foreach ((Func<bool> ready, ConsoleKeyInfo key) in _script)
            {
                while (!ready())
                {
                    await Task.Delay(1, cancellationToken).ConfigureAwait(false);
                }

                writer.TryWrite(key);
            }

            writer.TryComplete();
        }
    }
}
