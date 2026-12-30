using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.Title;

/// <summary>
/// Shown before the title while the window is smaller than the game: how much
/// is missing and how to get it, redrawn as the window changes. The game goes
/// on by itself once it fits, and Enter plays in the window as it is, on the
/// smaller versions of the screens.
/// </summary>
public static class WindowFitScreen
{
    /// <summary>Looks in a row that must find the window large enough, so a window being dragged is left alone.</summary>
    private const int SteadyLooks = 8;
    private static readonly TimeSpan Look = TimeSpan.FromMilliseconds(50);

    /// <summary>Returns once the window fits or the player wants to play in it anyway.</summary>
    public static void Run(IAnsiConsole console, IKeyReader keys, Action<TimeSpan>? sleep = null)
    {
        sleep ??= Thread.Sleep;
        (int Width, int Height) Size() => (console.Profile.Width, console.Profile.Height);
        (int Width, int Height) size = Size();
        if (GameWindow.Fits(size.Width, size.Height))
        {
            return;
        }

        console.Clear(true);
        console.Live(Build(size.Width, size.Height)).Start(context =>
        {
            context.Refresh();
            int steady = 0;
            while (steady < SteadyLooks)
            {
                if (keys.KeyAvailable)
                {
                    if (keys.ReadKey().Key == ConsoleKey.Enter)
                    {
                        return;
                    }

                    continue;
                }

                sleep(Look);
                (int Width, int Height) now = Size();
                steady = now == size && GameWindow.Fits(now.Width, now.Height) ? steady + 1 : 0;
                if (now != size)
                {
                    size = now;
                    console.Clear(true);
                    context.UpdateTarget(Build(size.Width, size.Height));
                }
            }
        });
        console.Clear(true);
    }

    public static IRenderable Build(int width, int height)
    {
        // One row short of the window, so drawing the frame never scrolls it.
        int rows = Math.Max(8, height - 1);
        bool roomy = rows >= 18;
        string Gauge(string name, int has, int needs)
        {
            const int Cells = 24;
            int full = Math.Min(Cells, has * Cells / needs);
            string bar = RetroPalette.Normal(new string('#', full)) + RetroPalette.Dim(new string('.', Cells - full));
            return $"{RetroPalette.Normal(name.PadRight(8))}{bar}{RetroPalette.Bright($"{has,5}")}{RetroPalette.Normal($" of {needs,-3}")}" +
                (has >= needs ? RetroPalette.StartLightGreen(" OK") : "   ");
        }

        bool fits = GameWindow.Fits(width, height);
        var lines = new List<string>
        {
            RetroPalette.Bright(fits ? "THE WINDOW FITS" : "MAKE ROOM FOR THE PIT WALL"),
            RetroPalette.Normal("Every screen is drawn for one window size."),
            string.Empty,
            Gauge("COLUMNS", width, GameWindow.Width),
            Gauge("ROWS", height, GameWindow.Height),
            string.Empty,
            RetroPalette.Normal("Hold CTRL and press - for smaller text, or make the window larger."),
            RetroPalette.Normal("The game starts by itself once it fits."),
            string.Empty,
            RetroPalette.Bright("ENTER") + RetroPalette.Dim(" play in this window, on smaller screens")
        };
        if (!roomy)
        {
            lines.RemoveAll(line => line.Length == 0);
        }

        int above = Math.Max(0, (rows - 2 - lines.Count) / 2);
        return new Panel(new Rows(Enumerable.Repeat(" ", above)
            .Concat(lines.Select(line => line.Length == 0 ? " " : line))
            .Take(rows - 2)
            .Select(line => new Markup(line).Centered())))
        {
            Border = BoxBorder.Double,
            BorderStyle = new Style(RetroPalette.Amber),
            Width = Math.Max(20, width),
            Height = rows,
            Expand = true
        };
    }
}
