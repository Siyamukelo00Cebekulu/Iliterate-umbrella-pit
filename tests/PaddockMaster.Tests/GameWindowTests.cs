using System.Text;
using PaddockMaster.Cli;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

/// <summary>The one size the game is drawn at: its own window, and the screen that helps a small one along.</summary>
public sealed class GameWindowTests
{
    [Fact]
    public void TheGameStartsAgainInAWindowOfItsOwnSize()
    {
        string[] start = GameWindow
            .StartInfo("wt.exe", @"C:\games", @"C:\my games\PaddockMaster.exe", library: null, new[] { "--saves", "a;b" })
            .ArgumentList.ToArray();

        Assert.Equal("160,51", start[Array.IndexOf(start, "--size") + 1]);
        Assert.Equal(@"C:\games", start[Array.IndexOf(start, "--startingDirectory") + 1]);
        // The player's own options go along, and the new window never opens another one.
        Assert.Equal(new[] { @"C:\my games\PaddockMaster.exe", "--saves", @"a\;b", "--here" }, start[^4..]);
    }

    [Fact]
    public void TheGameRunByDotnetNamesItsLibraryToo()
    {
        string[] start = GameWindow.StartInfo("wt.exe", ".", "dotnet.exe", "game.dll", Array.Empty<string>()).ArgumentList.ToArray();

        Assert.Equal(new[] { "dotnet.exe", "game.dll", "--here" }, start[^3..]);
    }

    [Theory]
    [InlineData(220, 60, 160, 51)]
    [InlineData(160, 51, 160, 51)]
    [InlineData(120, 30, 120, 30)]
    public void AScreenIsNeverLargerThanTheGame(int width, int height, int drawnWidth, int drawnHeight)
    {
        var output = new LockedOutput(new Terminal(width, height));

        Assert.Equal((drawnWidth, drawnHeight), (output.Width, output.Height));
    }

    [Theory]
    [InlineData(60, 12)]
    [InlineData(80, 24)]
    [InlineData(120, 30)]
    [InlineData(159, 51)]
    [InlineData(160, 40)]
    public void TheFittingScreenSaysWhatIsMissingAndFitsItself(int width, int height)
    {
        var console = new TestConsole().Width(width).Height(height);
        console.Write(WindowFitScreen.Build(width, height));

        string[] lines = console.Output.Replace("\r", string.Empty).TrimEnd('\n').Split('\n');
        Assert.Equal(height - 1, lines.Length);
        Assert.All(lines, line => Assert.True(line.Length <= width, line));
        Assert.Contains($"{width} of 160", console.Output);
        Assert.Contains($"{height} of 51", console.Output);
        Assert.Contains("ENTER", console.Output);
    }

    [Fact]
    public void TheGameGoesOnByItselfOnceTheWindowFits()
    {
        var console = new TestConsole().Width(120).Height(30);
        int looks = 0;

        WindowFitScreen.Run(console, new NoKeys(), _ =>
        {
            Assert.True(++looks < 100, "The screen never went on.");
            if (looks == 5)
            {
                console.Width(170).Height(55);
            }
        });

        Assert.InRange(looks, 6, 30);
        Assert.Contains("MAKE ROOM FOR THE PIT WALL", console.Output);
        Assert.Contains("THE WINDOW FITS", console.Output);
    }

    [Fact]
    public void AWindowThatFitsIsNotAskedAbout()
    {
        var console = new TestConsole().Width(160).Height(51);

        WindowFitScreen.Run(console, new NoKeys(), _ => Assert.Fail("Nothing to wait for."));

        Assert.Empty(console.Output);
    }

    [Fact]
    public void EnterPlaysInASmallWindow()
    {
        var console = new TestConsole().Width(80).Height(24);

        WindowFitScreen.Run(console, new OneEnter(), _ => Assert.Fail("Enter goes on at once."));

        Assert.Contains("play in this window", console.Output);
    }

    [Theory]
    [InlineData(80, 23)]
    [InlineData(160, 50)]
    public void TheStartUpSequenceFillsTheWindow(int width, int height)
    {
        GameSnapshot snapshot = RaceSummaryTests.StartedSession().GetSnapshot();

        Assert.All(BootSequence.Frames(snapshot, new Theme(), width, height), frame =>
        {
            Assert.Equal(height, frame.Count);
            // Remove drops the spaces of a blank line, hence the bar.
            Assert.All(frame, line => Assert.Equal(width + 1, Markup.Remove(line + "|").Length));
        });
    }

    private sealed class Terminal(int width, int height) : IAnsiConsoleOutput
    {
        public TextWriter Writer => TextWriter.Null;
        public bool IsTerminal => true;
        public int Width => width;
        public int Height => height;

        public void SetEncoding(Encoding encoding)
        {
        }
    }

    private sealed class NoKeys : IKeyReader
    {
        public bool KeyAvailable => false;

        public ConsoleKeyInfo ReadKey() => throw new InvalidOperationException("No key was pressed.");
    }

    private sealed class OneEnter : IKeyReader
    {
        public bool KeyAvailable => true;

        public ConsoleKeyInfo ReadKey() => new('\r', ConsoleKey.Enter, false, false, false);
    }
}
