using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// Choosing both cars' setups at a race weekend. Up/Down pick a setting,
/// Left/Right move it, Tab changes car; C copies the other car, W and D lean the
/// crew's setup towards rain or a dry race, L loads the setup saved for the
/// circuit, S saves this one, R hands it back to the crew.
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
        bool failed = false;
        GameSnapshot snapshot = session.GetSnapshot();
        string team = snapshot.Team is TeamSnapshot own ? $"{own.Name} {(theme.Ascii ? "-" : "·")} {own.Budget:C0}" : string.Empty;
        (int Width, int Height) Size() => (Math.Max(60, console.Profile.Width), Math.Max(12, console.Profile.Height - 1));
        IRenderable Frame()
        {
            (int width, int height) = Size();
            return new AmberTint(
                new Markup(string.Join('\n', CarSetupRenderer.Build(theme, bench, new SetupView(car, row, note, failed, team), width, height))),
                !theme.NoColor);
        }

        // Runs a command and says what it did, or why it could not.
        void Do(GameCommand command, string done)
        {
            CommandResult result = session.Execute(command);
            failed = !result.Succeeded;
            note = failed ? result.Error ?? "That did not work." : done;
            bench = session.GetSetupBench()!;
        }

        void Lean(SetupLeanKind kind)
        {
            CarSetupSheet sheet = bench.Cars[car];
            SetupLean lean = sheet.Leans.Single(item => item.Kind == kind);
            if (lean.Setup == sheet.Crew && bench.Locked is null)
            {
                (note, failed) = ($"The best ranges leave no room to lean {CarSetupRenderer.Surname(sheet)}'s car that way.", true);
                return;
            }

            Do(new SetCarSetupCommand(sheet.DriverName, lean.Setup),
                $"{kind} lean fitted to {CarSetupRenderer.Surname(sheet)}. R puts the crew's setup back.");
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
                (note, failed) = (string.Empty, false);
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
                    case ConsoleKey.W:
                        Lean(SetupLeanKind.Wet);
                        break;
                    case ConsoleKey.D:
                        Lean(SetupLeanKind.Dry);
                        break;
                    case ConsoleKey.L when bench.Saved is SavedSetup saved:
                        Do(new SetCarSetupCommand(sheet.DriverName, saved.Setup), $"Loaded the setup saved from {saved.DriverName}.");
                        break;
                    case ConsoleKey.L:
                        (note, failed) = ($"No setup is saved for {bench.Circuit} yet. S saves this one.", true);
                        break;
                    case ConsoleKey.S:
                        Do(new SaveCarSetupCommand(sheet.DriverName), $"Saved for {bench.Circuit}. L loads it, this season or later.");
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
