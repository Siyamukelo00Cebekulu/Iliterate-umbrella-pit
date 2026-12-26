using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// Shows a race summary until the player leaves it. 1-4, LEFT/RIGHT and TAB
/// change page; UP/DOWN scroll, or pick a car on the orders page, where
/// PAGE UP/DOWN scroll instead. S on the setups page keeps the better setup.
/// </summary>
public static class RaceSummaryScreen
{
    public static void Run(
        IAnsiConsole console,
        IKeyReader keys,
        Theme theme,
        RaceSummaryRenderer renderer,
        RaceSummaryPage page = RaceSummaryPage.Summary,
        Action<TimeSpan>? sleep = null,
        Func<DebriefCar, string>? saveSetup = null)
    {
        sleep ??= Thread.Sleep;
        int scroll = 0;
        int car = renderer.InitialCar;
        DebriefCar? toSave = saveSetup is null ? null : renderer.SetupToSave;
        string? saveKey = toSave is null ? null : $"save {toSave.ShortName}'s setup";
        (int Width, int Height) Size() => (Math.Max(60, console.Profile.Width), Math.Max(12, console.Profile.Height - 1));
        IRenderable Frame()
        {
            (int width, int height) = Size();
            return new AmberTint(
                new Markup(string.Join('\n', renderer.Build(page, width, height, scroll, car, saveKey))),
                !theme.NoColor);
        }

        console.Clear(true);
        console.Live(Frame()).Start(context =>
        {
            context.Refresh();
            while (true)
            {
                (int Width, int Height) size = Size();
                while (!keys.KeyAvailable)
                {
                    sleep(TimeSpan.FromMilliseconds(40));
                    if (Size() != size)
                    {
                        size = Size();
                        console.Clear(true);
                        context.UpdateTarget(Frame());
                    }
                }

                ConsoleKeyInfo key = keys.ReadKey();
                int pages = Enum.GetValues<RaceSummaryPage>().Length;
                int limit = renderer.MaximumScroll(page, size.Width, size.Height, car);
                int screenful = Math.Max(1, size.Height - RaceSummaryRenderer.FixedRows - 1);
                scroll = Math.Min(scroll, limit);
                bool orders = page == RaceSummaryPage.Orders;
                RaceSummaryPage before = page;
                switch (key.Key)
                {
                    case ConsoleKey.Enter or ConsoleKey.Escape or ConsoleKey.Backspace:
                        return;
                    case ConsoleKey.LeftArrow:
                    case ConsoleKey.Tab when key.Modifiers.HasFlag(ConsoleModifiers.Shift):
                        page = (RaceSummaryPage)(((int)page + pages - 1) % pages);
                        break;
                    case ConsoleKey.RightArrow or ConsoleKey.Tab:
                        page = (RaceSummaryPage)(((int)page + 1) % pages);
                        break;
                    case ConsoleKey.UpArrow when orders:
                        car = (car + renderer.CarCount - 1) % renderer.CarCount;
                        break;
                    case ConsoleKey.DownArrow when orders:
                        car = (car + 1) % renderer.CarCount;
                        break;
                    case ConsoleKey.UpArrow:
                        scroll = Math.Max(0, scroll - 1);
                        break;
                    case ConsoleKey.DownArrow:
                        scroll = Math.Min(limit, scroll + 1);
                        break;
                    case ConsoleKey.PageUp:
                        scroll = Math.Max(0, scroll - screenful);
                        break;
                    case ConsoleKey.PageDown or ConsoleKey.Spacebar:
                        scroll = Math.Min(limit, scroll + screenful);
                        break;
                    case ConsoleKey.Home:
                        scroll = 0;
                        break;
                    case ConsoleKey.End:
                        scroll = limit;
                        break;
                    case ConsoleKey.S when page == RaceSummaryPage.Setups && toSave is not null:
                        saveKey = saveSetup!(toSave);
                        break;
                    default:
                        if (key.KeyChar >= '1' && key.KeyChar < '1' + pages)
                        {
                            page = (RaceSummaryPage)(key.KeyChar - '1');
                        }

                        break;
                }

                if (page != before)
                {
                    scroll = 0;
                }

                context.UpdateTarget(Frame());
            }
        });
    }
}
