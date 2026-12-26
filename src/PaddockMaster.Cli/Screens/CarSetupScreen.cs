using System.Globalization;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// Choosing both cars' setups at a race weekend. Up/Down pick a setting,
/// Left/Right move it, Tab changes car; C copies the other car, L loads the
/// setup kept for the circuit, S keeps this one, R hands it back to the crew.
/// Every change is a command, so what is on screen is what the car has.
/// </summary>
public static class CarSetupScreen
{
    public const string MenuLabel = "Car setup";

    public static void Run(IAnsiConsole console, IKeyReader keys, Theme theme, GameSession session, Action<TimeSpan>? sleep = null)
    {
        if (session.GetSetupBench() is not SetupBench bench || bench.Cars.Count == 0)
        {
            return;
        }

        sleep ??= Thread.Sleep;
        int car = 0;
        int row = 0;
        string note = string.Empty;
        (int Width, int Height) Size() => (Math.Max(60, console.Profile.Width), Math.Max(12, console.Profile.Height - 1));
        IRenderable Frame()
        {
            (int width, int height) = Size();
            return new AmberTint(
                new Markup(string.Join('\n', CarSetupRenderer.Build(theme, bench, car, row, note, width, height))),
                !theme.NoColor);
        }

        // Runs a command and says what it did, or why it could not.
        void Do(GameCommand command, string done)
        {
            CommandResult result = session.Execute(command);
            note = result.Succeeded ? done : result.Error ?? "That did not work.";
            bench = session.GetSetupBench()!;
        }

        void Move(int clicks)
        {
            CarSetupSheet sheet = bench.Cars[car];
            SetupSetting setting = CarSetup.Settings[row];
            CarSetup moved = sheet.Setup.With(setting, sheet.Setup[setting] + clicks);
            if (moved != sheet.Setup)
            {
                Do(new SetCarSetupCommand(sheet.DriverName, moved), string.Empty);
            }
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
                note = string.Empty;
                CarSetupSheet sheet = bench.Cars[car];
                switch (key.Key)
                {
                    case ConsoleKey.Enter or ConsoleKey.Escape or ConsoleKey.Backspace:
                        return;
                    case ConsoleKey.UpArrow:
                        row = (row + CarSetup.Settings.Count - 1) % CarSetup.Settings.Count;
                        break;
                    case ConsoleKey.DownArrow:
                        row = (row + 1) % CarSetup.Settings.Count;
                        break;
                    case ConsoleKey.LeftArrow:
                        Move(-1);
                        break;
                    case ConsoleKey.RightArrow:
                        Move(1);
                        break;
                    case ConsoleKey.Tab:
                        car = (car + 1) % bench.Cars.Count;
                        break;
                    case ConsoleKey.C when bench.Cars.Count > 1:
                        CarSetupSheet other = bench.Cars[(car + 1) % bench.Cars.Count];
                        Do(new SetCarSetupCommand(sheet.DriverName, other.Setup), $"Copied {other.DriverName}'s setup.");
                        break;
                    case ConsoleKey.L when bench.Saved is SavedSetup saved:
                        Do(new SetCarSetupCommand(sheet.DriverName, saved.Setup), $"Loaded the setup kept from {saved.DriverName}.");
                        break;
                    case ConsoleKey.L:
                        note = $"No setup is kept for {bench.Circuit} yet. S keeps this one.";
                        break;
                    case ConsoleKey.S:
                        Do(new SaveCarSetupCommand(sheet.DriverName), $"Kept for {bench.Circuit}. L loads it, this season or later.");
                        break;
                    case ConsoleKey.R:
                        Do(new SetCarSetupCommand(sheet.DriverName, null), "Back to the crew's setup.");
                        break;
                    default:
                        if (key.KeyChar is '1' or '2' && key.KeyChar - '1' < bench.Cars.Count)
                        {
                            car = key.KeyChar - '1';
                        }

                        break;
                }

                context.UpdateTarget(Frame());
            }
        });
    }
}

/// <summary>Draws the car setup screen from a <see cref="SetupBench"/>.</summary>
public static class CarSetupRenderer
{
    private const int LabelWidth = 16;
    private const int MaximumWidth = 120;

    /// <summary>The whole screen, exactly <paramref name="height"/> lines.</summary>
    public static IReadOnlyList<string> Build(
        Theme theme, SetupBench bench, int car, int row, string note, int width, int height)
    {
        int wide = Math.Min(width, MaximumWidth);
        CarSetupSheet sheet = bench.Cars[car];
        SetupSetting setting = CarSetup.Settings[row];
        string dot = theme.Ascii ? "-" : "·";
        string rain = bench.RaceForecast.PeakRain < 0.1
            ? theme.Good("race: dry")
            : theme.Cool($"race: rain {Percent(bench.RaceForecast.PeakRain)}, wet for {Percent(bench.RaceForecast.WetShare)} of it");
        var lines = new List<string>
        {
            " " + TextBlocks.Spread(theme.Header($"CAR SETUP {dot} {bench.Circuit.ToUpperInvariant()}"), rain, wide - 2)
        };
        lines.AddRange(TextBlocks.Box(theme, theme.Header("SETTINGS"), Settings(theme, bench, car, row, wide - 4), wide));
        lines.AddRange(TextBlocks.Box(
            theme,
            theme.Header($"{sheet.DriverName.ToUpperInvariant()} {dot} {(sheet.ByCrew ? "SET BY THE CREW" : "AGAINST THE CREW'S SETUP")}"),
            Change(theme, sheet, setting, wide - 4),
            wide));
        lines.Add(" " + (bench.Locked is string locked && note.Length == 0
            ? theme.Warning(TextBlocks.Fit(theme, locked, wide - 2))
            : theme.Warning(TextBlocks.Fit(theme, note, wide - 2))));
        string Key(string key, string what) => $"{theme.Header(key)} {theme.Muted(what)}";
        lines.Add(" " + string.Join("  ", bench.Locked is null
            ? new[] { Key("ARROWS", "change"), Key("TAB", "car"), Key("C", "copy"), Key("L", "load"), Key("S", "keep"), Key("R", "crew's"), theme.Good("ENTER done") }
            : new[] { Key("UP/DOWN", "setting"), Key("S", "keep"), theme.Good("ENTER back") }));
        while (lines.Count < height)
        {
            lines.Add(string.Empty);
        }

        return lines.Take(height).ToArray();
    }

    private static IReadOnlyList<string> Settings(Theme theme, SetupBench bench, int car, int row, int inner)
    {
        int column = (inner - LabelWidth) / bench.Cars.Count;
        int slider = column >= 34 ? 19 : 10;
        var lines = new List<string>
        {
            new string(' ', LabelWidth) + string.Concat(bench.Cars.Select((sheet, index) =>
            {
                string name = TextBlocks.Fit(theme, $"{sheet.CarNumber} {sheet.DriverName.ToUpperInvariant()}", column - 4);
                return TextBlocks.PadMarkup(index == car
                    ? theme.NoColor ? Markup.Escape($"[{name}]") : theme.Selected($" {name} ")
                    : theme.Muted($" {name} "), column);
            }))
        };
        for (int index = 0; index < CarSetup.Settings.Count; index++)
        {
            SetupSetting setting = CarSetup.Settings[index];
            string name = TextBlocks.Pad($"{(index == row ? theme.OwnCarMarker : " ")} {CarSetupRules.NameOf(setting)}", LabelWidth);
            lines.Add((index == row ? theme.Header(name) : Markup.Escape(name)) + string.Concat(bench.Cars.Select(sheet =>
                TextBlocks.PadMarkup(
                    SetupSliders.Slider(theme, sheet.Range, setting, sheet.Setup[setting], slider) + "  " +
                    SetupSliders.Value(theme, sheet.Range, setting, sheet.Setup[setting]), column))));
        }

        lines.Add("  " + SetupSliders.Legend(theme));
        return lines;
    }

    /// <summary>What the chosen car's setup changes, and what the chosen setting does.</summary>
    private static IReadOnlyList<string> Change(Theme theme, CarSetupSheet sheet, SetupSetting setting, int inner)
    {
        SetupEffect change = sheet.Change;
        string Reading(string name, double value, string text, bool lowIsGood) =>
            $"{theme.Muted(name)} " + (text.TrimStart('+', '-', '0', '.', '%', 's') is "" ? theme.Muted("same")
                : value > 0 == lowIsGood ? theme.Bad(text) : theme.Good(text));
        SetupKnowledge knowledge = sheet.Knowledge[CarSetup.Settings.ToList().IndexOf(setting)];
        string range = $"{CarSetupRules.ValueOf(setting, sheet.Range.Low[setting])} to {CarSetupRules.ValueOf(setting, sheet.Range.High[setting])}";
        string sure = knowledge switch
        {
            SetupKnowledge.Known => $"Practice found the best range: {range}.",
            SetupKnowledge.Close => $"Practice is close: {range}. More laps narrow it.",
            _ => $"A wide guess: {range}. Practice laps narrow it."
        };
        return new[]
        {
            string.Join("   ", new[]
            {
                Reading("Straights", change.StraightSpeed, Signed($"{change.StraightSpeed:+0;-0;0}"), lowIsGood: false),
                Reading("Tyre wear", change.WearPercent, Signed($"{change.WearPercent:+0;-0;0}%"), lowIsGood: true),
                Reading("Wet lap", change.WetSeconds, Signed($"{change.WetSeconds:+0.0;-0.0;0.0}s"), lowIsGood: true),
                Reading("Fuel", change.FuelPercent, Signed($"{change.FuelPercent:+0.0;-0.0;0.0}%"), lowIsGood: true)
            }),
            string.Empty,
            theme.Header(TextBlocks.Fit(theme, $"{CarSetupRules.NameOf(setting)}: {Lesson(setting)}", inner)),
            theme.Muted(TextBlocks.Fit(theme, sure, inner))
        };
    }

    /// <summary>What moving a setting right does, in one line at 80 columns.</summary>
    private static string Lesson(SetupSetting setting) => setting switch
    {
        SetupSetting.FrontWing => "more grip, less speed. Move both wings together.",
        SetupSetting.RearWing => "more grip, best in rain; slower on straights.",
        SetupSetting.Suspension => "firm suits fast corners; soft saves tyres.",
        SetupSetting.RideHeight => "low suits fast corners; high copes with rain.",
        SetupSetting.Gearing => "long is for top speed; short pulls out of corners.",
        SetupSetting.BrakeBias => "forward helps braking; back turns in better.",
        _ => "high is quicker on straights; low saves tyres."
    };

    private static string Percent(double share) => $"{(int)Math.Round(share * 100)}%";

    private static string Signed(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
