using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Title;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// Choosing each car's race plan between qualifying and the start. Tab or
/// Up/Down pick a choice, Left/Right change it, A to D load a ready plan, E
/// the engineer's for both cars; Enter locks the plans in and goes to the
/// grid. Every change is a command, so what is on screen is what the car has.
/// </summary>
public static class RaceStrategyScreen
{
    /// <summary>True to go to the grid; false when the player went back, or there is nothing to plan.</summary>
    public static bool Run(IAnsiConsole console, IKeyReader keys, Theme theme, GameSession session, Action<TimeSpan>? sleep = null)
    {
        if (session.GetStrategyBoard() is not StrategyBoard board || board.Cars.Count == 0)
        {
            return false;
        }

        sleep ??= Thread.Sleep;
        bool practised = session.CurrentWeekend()?.PracticeDone == true;
        var focus = new StrategyFocus(0, StrategyChoice.StartTyre);
        string note = string.Empty;
        bool go = false;
        (int Width, int Height) Size() => (Math.Max(60, console.Profile.Width), Math.Max(12, console.Profile.Height - 1));
        IRenderable Frame()
        {
            (int width, int height) = Size();
            return new AmberTint(
                new Markup(string.Join('\n', RaceStrategyRenderer.Build(theme, board, focus, note, practised, width, height))),
                !theme.NoColor);
        }

        bool Set(StrategyCar car, CarStrategy plan)
        {
            CommandResult result = session.Execute(new SetRaceStrategyCommand(car.DriverName, plan));
            if (!result.Succeeded)
            {
                note = result.Error ?? "That did not work.";
            }

            return result.Succeeded;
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
                StrategyCar car = board.Cars[focus.Car];
                CarStrategy? changed = null;
                switch (key.Key)
                {
                    case ConsoleKey.Escape or ConsoleKey.Backspace:
                        return;
                    case ConsoleKey.Enter:
                        // A car left alone runs the plan that was on screen.
                        if (board.Cars.All(item => Set(item, item.Plan)))
                        {
                            go = true;
                            return;
                        }

                        break;
                    case ConsoleKey.UpArrow:
                    case ConsoleKey.Tab when key.Modifiers.HasFlag(ConsoleModifiers.Shift):
                        focus = focus.Move(-1, board);
                        break;
                    case ConsoleKey.DownArrow or ConsoleKey.Tab:
                        focus = focus.Move(1, board);
                        break;
                    case ConsoleKey.LeftArrow:
                        changed = StrategyChoices.Change(board, car, focus.Choice, -1);
                        break;
                    case ConsoleKey.RightArrow:
                        changed = StrategyChoices.Change(board, car, focus.Choice, 1);
                        break;
                    case ConsoleKey.N:
                        changed = car.Plan with { StopLap = null };
                        break;
                    case ConsoleKey.E:
                        foreach (StrategyCar item in board.Cars)
                        {
                            Set(item, item.Ready[0].Plan);
                        }

                        board = session.GetStrategyBoard()!;
                        note = note.Length > 0 ? note : "Both cars are on the engineer's plan.";
                        break;
                    case >= ConsoleKey.A and <= ConsoleKey.D when key.Key - ConsoleKey.A < car.Ready.Count:
                        changed = car.Ready[key.Key - ConsoleKey.A].Plan;
                        note = $"{car.DriverName}: plan {key.Key}, {StrategyChoices.Name(changed)}.";
                        break;
                    default:
                        if (key.KeyChar is '1' or '2' && key.KeyChar - '1' < board.Cars.Count)
                        {
                            focus = focus with { Car = key.KeyChar - '1' };
                        }

                        break;
                }

                if (changed is not null && changed != car.Plan && Set(car, changed))
                {
                    board = session.GetStrategyBoard()!;
                }

                context.UpdateTarget(Frame());
            }
        });
        return go;
    }
}

public enum StrategyChoice
{
    StartTyre,
    PlannedStop,
    NextTyre,
    OpeningPace,
    RainStop
}

/// <summary>The choice the keys act on.</summary>
public sealed record StrategyFocus(int Car, StrategyChoice Choice)
{
    /// <summary>The next choice, running on into the other car.</summary>
    public StrategyFocus Move(int by, StrategyBoard board)
    {
        int count = Enum.GetValues<StrategyChoice>().Length;
        int all = count * board.Cars.Count;
        int at = (Car * count + (int)Choice + by + all) % all;
        return new StrategyFocus(at / count, (StrategyChoice)(at % count));
    }
}

/// <summary>What a choice can be set to, and what a plan is called.</summary>
public static class StrategyChoices
{
    /// <summary>The plan with one choice moved left or right.</summary>
    public static CarStrategy Change(StrategyBoard board, StrategyCar car, StrategyChoice choice, int by)
    {
        CarStrategy plan = car.Plan;
        T Step<T>(IReadOnlyList<T> values, T now) =>
            values[Math.Clamp(values.ToList().IndexOf(now) + by, 0, values.Count - 1)];
        return choice switch
        {
            StrategyChoice.StartTyre => plan with { StartTyre = Step(StrategyRules.Slicks, plan.StartTyre) },
            // No stop sits below the first lap; from it the stop comes in at its best lap.
            StrategyChoice.PlannedStop => plan with
            {
                StopLap = plan.StopLap is not int stop ? by > 0 ? car.BestStopLaps[plan.NextTyre] : null
                    : stop + by < StrategyRules.FirstStopLap ? null
                    : Math.Min(stop + by, StrategyRules.LastStopLap(board.Laps))
            },
            StrategyChoice.NextTyre => plan.StopLap is null
                ? plan with { StopLap = car.BestStopLaps[plan.NextTyre] }
                : plan with { NextTyre = Step(StrategyRules.Slicks, plan.NextTyre) },
            StrategyChoice.OpeningPace => plan with { OpeningPace = Step(StrategyRules.OpeningPaces, plan.OpeningPace) },
            _ => plan with { RainStopLap = Step(board.Rain.StopLaps, plan.RainStopLap) }
        };
    }

    public static string Tyres(TyreCompound tyre) => tyre switch
    {
        TyreCompound.Intermediate => "inters",
        TyreCompound.Wet => "wets",
        _ => tyre.ToString().ToLowerInvariant() + "s"
    };

    /// <summary>"mediums, no stop" or "softs, then hards".</summary>
    public static string Name(CarStrategy plan) =>
        Tyres(plan.StartTyre) + (plan.StopLap is null ? ", no stop" : $", then {Tyres(plan.NextTyre)}");

    /// <summary>The same kind of plan: two cars' best laps to stop differ by a lap or two.</summary>
    public static bool Alike(CarStrategy a, CarStrategy b) =>
        a.StartTyre == b.StartTyre && a.StopLap is null == b.StopLap is null &&
        (a.StopLap is null || (a.NextTyre == b.NextTyre && Math.Abs(a.StopLap.Value - b.StopLap!.Value) <= 2)) &&
        a.OpeningPace == b.OpeningPace && a.RainStopLap == b.RainStopLap;
}
