using System.Text;
using System.Text.RegularExpressions;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Iso;
using PaddockMaster.Cli.RaceDisplay.Pixels;
using Spectre.Console;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests.RaceDisplay;

/// <summary>Pictures in real pixels: what the terminal is asked, and what is sent to it.</summary>
public sealed class PixelScreenTests
{
    private const string Esc = "\u001b";
    private const string SixelStart = "\u001bP0;1;0q";
    private static readonly Rgb Grass = new(40, 80, 40);
    private static readonly Rgb Road = new(60, 60, 70);

    // ---- What the terminal answers -------------------------------------------

    [Theory]
    [InlineData("\u001b[?62;4;9;22c", true)]
    [InlineData("\u001b[?61;4c", true)]
    [InlineData("\u001b[?1;2c", false)]
    // The first number is the class of terminal, not a feature.
    [InlineData("\u001b[?4;6c", false)]
    [InlineData("\u001b[?64;14;40c", false)]
    [InlineData("", false)]
    public void PicturesAreOnlyUsedWhereTheTerminalSaysItShowsThem(string answer, bool supported)
    {
        var screen = new PixelScreen();
        screen.Read(answer, 100, 30);

        Assert.Equal(supported, screen.Supported);
    }

    [Fact]
    public void TheSizeOfACellAndTheBackgroundComeFromTheTerminal()
    {
        var screen = new PixelScreen();
        screen.Read($"{Esc}[4;510;850t{Esc}[6;17;8t{Esc}]11;rgb:1919/1a1a/1b1b{Esc}\\{Esc}[?62;4c", 100, 30);

        // 850 pixels over 100 columns: finer than the rounded 8.
        Assert.Equal(8.5, screen.CellWidth);
        Assert.Equal(17, screen.CellHeight);
        Assert.Equal(new Rgb(0x19, 0x1a, 0x1b), screen.Background);
    }

    [Fact]
    public void AWindowSizeThatDisagreesWithTheCellIsIgnored()
    {
        var screen = new PixelScreen();
        screen.Read($"{Esc}[4;1200;1900t{Esc}[6;17;8t{Esc}[?62;4c", 100, 30);

        Assert.Equal((8, 17), (screen.CellWidth, screen.CellHeight));
    }

    [Fact]
    public void ASizeNoCellCanHaveTurnsPicturesOff()
    {
        var screen = new PixelScreen();
        screen.Read($"{Esc}[6;0;0t{Esc}[?62;4c", 100, 30);

        Assert.False(screen.Supported);
    }

    [Fact]
    public void AskingStopsAsSoonAsTheLastAnswerIsIn()
    {
        var answer = new Queue<char>($"{Esc}[6;20;10t{Esc}[?62;4c!");
        var asked = new StringWriter();
        var screen = new PixelScreen();
        screen.Ask(asked, () => answer.TryDequeue(out char next) ? next : null, 80, 24, TimeSpan.FromSeconds(30));

        Assert.True(screen.Supported);
        Assert.Equal('!', Assert.Single(answer));
        Assert.EndsWith($"{Esc}[c", asked.ToString());
    }

    [Fact]
    public void ATerminalThatStaysSilentGetsNoPictures()
    {
        var screen = new PixelScreen();
        screen.Ask(new StringWriter(), () => null, 80, 24, TimeSpan.FromMilliseconds(20));

        Assert.False(screen.Supported);
    }

    [Fact]
    public void AfterAZoomTheSizeIsAskedAgain()
    {
        PixelScreen screen = PixelScreen.With(8, 17, Grass);
        var asked = new StringWriter();
        screen.AskSize(asked);

        Assert.NotEmpty(asked.ToString());
        Assert.True(screen.AwaitsSize);
        screen.ReadSize($"{Esc}[6;24;12t", 100, 30);
        Assert.True(screen.AwaitsSize);
        screen.ReadSize($"{Esc}[4;720;1200t", 100, 30);
        Assert.False(screen.AwaitsSize);
        Assert.Equal((12, 24), (screen.CellWidth, screen.CellHeight));

        var none = new StringWriter();
        new PixelScreen().AskSize(none);
        Assert.Empty(none.ToString());
    }

    // ---- What is sent --------------------------------------------------------

    [Fact]
    public void TheFrameSkipsThePictureAndKeepsTheTextRoundIt()
    {
        PixelScreen screen = PixelScreen.With(2, 4, Grass);
        screen.Stage(Picture(4, 3));
        string sent = screen.Weave(Frame(4, 3));

        Assert.DoesNotContain(PixelScreen.Cell, sent);
        Assert.StartsWith($"{Esc}[?2026h", sent);
        Assert.EndsWith($"{Esc}[?2026l", sent);
        Assert.Equal(3, Regex.Matches(sent, "\u001b\\[4C\\|").Count);
        Assert.Equal(1, Count(sent, SixelStart));
    }

    [Fact]
    public void OnlyTheStripsThatChangedAreSent()
    {
        PixelScreen screen = PixelScreen.With(2, 4, Grass);
        screen.Stage(Picture(4, 9));
        Assert.Equal(3, Count(screen.Weave(Frame(4, 9)), SixelStart));

        screen.Stage(Picture(4, 9));
        Assert.Equal(0, Count(screen.Weave(Frame(4, 9)), SixelStart));

        PixelImage moved = Picture(4, 9);
        moved.Pixels[5 * 4 * 8] = Road;
        screen.Stage(moved);
        Assert.Equal(1, Count(screen.Weave(Frame(4, 9)), SixelStart));

        // A tag that moves leaves its old letters on the picture unless that part is sent again.
        PixelImage tagged = moved with { Labels = new[] { new IsoLabel(1, 0, "P1", Road, Grass) } };
        screen.Stage(tagged);
        Assert.Equal(1, Count(screen.Weave(Frame(4, 9)), SixelStart));
    }

    [Fact]
    public void AnotherScreenOverThePictureMeansAllOfItIsSentAgain()
    {
        PixelScreen screen = PixelScreen.With(2, 4, Grass);
        screen.Stage(Picture(4, 6));
        screen.Weave(Frame(4, 6));

        Assert.Equal("cursor only", screen.Weave("cursor only"));
        Assert.Equal(0, Count(screen.Weave(Frame(4, 6)), SixelStart));
        Assert.Equal("pit\nwall\n", screen.Weave("pit\nwall\n"));
        Assert.Equal(2, Count(screen.Weave(Frame(4, 6)), SixelStart));
    }

    [Fact]
    public void AStillPictureIsRepeatedBeforeTheTerminalDropsIt()
    {
        PixelScreen screen = PixelScreen.With(500, 500, Grass);
        int sent = 0;
        for (int frame = 0; frame < 40; frame++)
        {
            // The lower strip changes in every frame, the upper one never.
            PixelImage image = Picture(2, 6, 1000, 3000);
            image.Pixels[^1] = new Rgb((byte)frame, 0, 0);
            screen.Stage(image);
            sent += Count(screen.Weave(Frame(2, 6)), SixelStart);
        }

        Assert.InRange(sent, 42, 60);
    }

    [Fact]
    public void AWholeFrameGoesToTheTerminalInOneWrite()
    {
        var terminal = new CountingWriter();
        PixelScreen screen = PixelScreen.With(2, 4, Grass);
        var console = new PixelConsole(new TestConsole().Width(20).Height(10), terminal, screen);
        screen.Stage(Picture(4, 3));
        console.Write(new Panel(new PixelPicture(4, 3, Array.Empty<IsoLabel>())));

        Assert.Equal(1, terminal.Writes);
        Assert.DoesNotContain(PixelScreen.Cell, terminal.Text.ToString());
        Assert.Contains(SixelStart, terminal.Text.ToString());
    }

    // ---- The picture itself --------------------------------------------------

    [Theory]
    [InlineData(1, 1)]
    [InlineData(37, 6)]
    [InlineData(40, 51)]
    public void ASixelImageHoldsEveryPixel(int width, int height)
    {
        var pixels = new Rgb[width * height];
        for (int index = 0; index < pixels.Length; index++)
        {
            pixels[index] = (index * 7 / 5 % 4) switch { 0 => new Rgb(255, 0, 0), 1 => new Rgb(0, 255, 0), 2 => new Rgb(0, 0, 255), _ => new Rgb(255, 255, 255) };
        }

        var text = new StringBuilder();
        Sixel.Append(text, pixels, width);

        Assert.Equal(pixels, Decode(text.ToString(), width, height));
    }

    [Fact]
    public void TooManyShadesAreRoundedToWhatATerminalCanHold()
    {
        Rgb[] pixels = Enumerable.Range(0, 64 * 64).Select(index => new Rgb((byte)(index % 64 * 4), (byte)(index / 64 * 4), 90)).ToArray();
        var text = new StringBuilder();
        Sixel.Append(text, pixels, 64);

        int colours = Regex.Matches(text.ToString(), "#\\d+;2;").Count;
        Assert.InRange(colours, 64, Sixel.MaxColours);
        Rgb[] shown = Decode(text.ToString(), 64, 64);
        Assert.All(pixels.Zip(shown), pair => Assert.True(Math.Abs(pair.First.R - pair.Second.R) <= 32 && Math.Abs(pair.First.G - pair.Second.G) <= 32));
    }

    // ---- Helpers -------------------------------------------------------------

    private static PixelImage Picture(int columns, int rows, int? width = null, int? height = null)
    {
        (int across, int down) = (width ?? columns * 2, height ?? rows * 4);
        var pixels = new Rgb[across * down];
        Array.Fill(pixels, Grass);
        return new PixelImage(columns, rows, across, down, pixels, Array.Empty<IsoLabel>());
    }

    private static string Frame(int columns, int rows) =>
        string.Concat(Enumerable.Repeat($"|{new string(PixelScreen.Cell, columns)}|\n", rows));

    private static int Count(string text, string part) => text.Split(part).Length - 1;

    /// <summary>A small sixel reader, written from the format and not from the encoder.</summary>
    private static Rgb[] Decode(string text, int width, int height)
    {
        Match image = Regex.Match(text, "^\u001bP[\\d;]*q\"1;1;(\\d+);(\\d+)(.*)\u001b\\\\$", RegexOptions.Singleline);
        Assert.True(image.Success);
        Assert.Equal((width, height), (int.Parse(image.Groups[1].Value), int.Parse(image.Groups[2].Value)));
        var pixels = new Rgb[width * height];
        var colours = new Dictionary<int, Rgb>();
        (int x, int top, int colour) = (0, 0, 0);
        foreach (Match token in Regex.Matches(image.Groups[3].Value, "#(\\d+);2;(\\d+);(\\d+);(\\d+)|#(\\d+)|!(\\d+)([?-~])|([?-~])|(\\$)|(-)"))
        {
            int Number(int group) => int.Parse(token.Groups[group].Value);
            byte Level(int group) => (byte)Math.Round(Number(group) * 2.55);
            if (token.Groups[1].Success)
            {
                colours[Number(1)] = new Rgb(Level(2), Level(3), Level(4));
            }
            else if (token.Groups[5].Success)
            {
                colour = Number(5);
            }
            else if (token.Groups[9].Success)
            {
                x = 0;
            }
            else if (token.Groups[10].Success)
            {
                (x, top) = (0, top + 6);
            }
            else
            {
                int times = token.Groups[6].Success ? Number(6) : 1;
                int bits = (token.Groups[6].Success ? token.Groups[7] : token.Groups[8]).Value[0] - 63;
                for (; times > 0; times--, x++)
                {
                    for (int line = 0; line < 6; line++)
                    {
                        if ((bits & 1 << line) != 0)
                        {
                            pixels[(top + line) * width + x] = colours[colour];
                        }
                    }
                }
            }
        }

        return pixels;
    }

    private sealed class CountingWriter : TextWriter
    {
        public StringBuilder Text { get; } = new();

        public int Writes { get; private set; }

        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value) => Write(value.ToString());

        public override void Write(string? value)
        {
            Writes++;
            Text.Append(value);
        }
    }
}
