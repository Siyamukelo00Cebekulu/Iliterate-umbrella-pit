using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Layouts;

namespace PaddockMaster.Cli.RaceDisplay.Tutorial;

/// <summary>
/// What the tutorial can see of the pit wall at one moment. The counts run
/// from the start of the session, so an order given before its step still
/// counts: <see cref="PitCalls"/> is pit calls (or practice and qualifying
/// runs) for either car, <see cref="SecondCarCalls"/> those for car 2,
/// <see cref="SetupOrders"/> setup changes in practice, and
/// <see cref="SpeedOrders"/> every accepted <c>speed</c> order, even one that
/// keeps the speed it had. <see cref="OpenPitCar"/> is the car with a pit call
/// that can still be cancelled, <see cref="Setup"/> what car 1 needs before a
/// setup change, and <see cref="LapWorthFinishing"/> whether the lap a car is
/// on would make the cut (null with no lap to judge).
/// <see cref="StopCallCar"/> is the car the engineer is asking to bring in,
/// <see cref="PlannedStop"/> the next stop of the race plan,
/// <see cref="RaceDone"/> how much of the race has been run, 0 to 1, and
/// <see cref="Menu"/> the order menu as it is drawn, null while it is closed.
/// </summary>
public sealed record TutorialSignals(
    int Ticks,
    bool Paused,
    int SelectedCar,
    PitWallScreenFocus Focus,
    bool HelpOpen,
    int Speed,
    int PaceChanges,
    int PitCalls,
    int HelpOpens,
    int SpeedOrders = 0,
    int SecondCarCalls = 0,
    int SetupOrders = 0,
    int? OpenPitCar = null,
    SetupStage Setup = SetupStage.Ready,
    bool? LapWorthFinishing = null,
    int? StopCallCar = null,
    double RaceDone = 0,
    IReadOnlyList<int>? RetiredCars = null,
    int MenuOpens = 0,
    OrderMenuView? Menu = null,
    PlannedStopSignal? PlannedStop = null);

/// <summary>A stop the race plan has waiting, and whether it is only a lap away.</summary>
public sealed record PlannedStopSignal(int Car, int Lap, bool Near);

/// <summary>What car 1 needs before the crew can change its setup.</summary>
public enum SetupStage
{
    Ready,
    NeedsRun,
    OnFirstLap,
    NeedsBox,
    ComingIn
}

/// <summary>
/// One lesson: what to read, what to do, and how to tell it was done.
/// In <see cref="Lines"/> and <see cref="Task"/>, <c>{TIMING}</c> marks a place
/// on screen to look at and <c>`F2`</c> marks a key to press; the card
/// colours them so the player's eye goes to the right spot.
/// <see cref="Done"/> gets the signals from when the step appeared and now.
/// A task is done whenever the player did it, before the step too, so it is
/// judged on the session's counts; only a step that just waits uses the first.
/// <see cref="Live"/> rewords the card for the moment, so it never names the
/// wrong car or asks for an order that would be refused. A step that
/// <see cref="FollowsOn"/> comes up as soon as the one before it is done.
/// </summary>
public sealed record TutorialStep(
    string Title,
    IReadOnlyList<string> Lines,
    string Task,
    Func<TutorialSignals, TutorialSignals, bool> Done,
    bool PausesRace = true,
    Func<TutorialStep, TutorialSignals, TutorialStep>? Live = null,
    bool FollowsOn = false);

public enum TutorialRequest
{
    None,
    Pause,
    Resume
}

/// <summary>
/// The guided race. Most steps appear a lap after the last one was done: the
/// race pauses, a card explains one thing and asks the player to try it, and
/// the race carries on once they have. A step the player has already done
/// (they found the key before the card asked) is passed over, so the
/// tutorial never waits for an order the race would refuse a second time.
/// The pacer asks <see cref="HoldsAt"/> before every tick, so a step never
/// slips past while the screen catches up.
/// </summary>
public sealed class RaceTutorial
{
    /// <summary>Sectors the race runs between one step and the next.</summary>
    public const int TicksBetweenSteps = 3;

    /// <summary>The part of the race run by which the pit lesson stops waiting for the engineer.</summary>
    public const double LatestStopLesson = 0.65;

    private readonly object _sync = new();
    private readonly IReadOnlyList<TutorialStep> _steps;
    private int _index = -1;
    private int _readyAt;
    private bool _presenting;
    private bool _finished;
    private TutorialSignals? _start;
    private TutorialSignals? _latest;

    public RaceTutorial(IReadOnlyList<TutorialStep>? steps = null)
    {
        _steps = steps ?? DefaultSteps();
    }

    public IReadOnlyList<TutorialStep> Steps => _steps;

    /// <summary>The step on screen, or null between steps and after the last.</summary>
    public TutorialStep? Current
    {
        get
        {
            lock (_sync)
            {
                return _presenting ? _steps[_index] : null;
            }
        }
    }

    /// <summary>The step on screen as its card reads right now, or null.</summary>
    public TutorialStep? Card
    {
        get
        {
            lock (_sync)
            {
                if (!_presenting)
                {
                    return null;
                }

                TutorialStep step = _steps[_index];
                return step.Live is null || _latest is null ? step : step.Live(step, _latest);
            }
        }
    }

    /// <summary>1-based number of the step on screen.</summary>
    public int StepNumber
    {
        get
        {
            lock (_sync)
            {
                return _index + 1;
            }
        }
    }

    public bool IsFinished
    {
        get
        {
            lock (_sync)
            {
                return _finished;
            }
        }
    }

    /// <summary>True when the next step is due and the race should wait for it.</summary>
    public bool HoldsAt(int ticks)
    {
        lock (_sync)
        {
            return !_finished && !_presenting && ticks >= _readyAt;
        }
    }

    /// <summary>
    /// Shows the next step when it is due, or closes the current one once the
    /// player has done it. Returns whether the race should pause or resume.
    /// </summary>
    public TutorialRequest Update(TutorialSignals now)
    {
        lock (_sync)
        {
            _latest = now;
            if (_finished)
            {
                return TutorialRequest.None;
            }

            if (!_presenting)
            {
                return now.Ticks < _readyAt ? TutorialRequest.None : ShowNext(now);
            }

            TutorialStep step = _steps[_index];
            if (!step.Done(_start!, now))
            {
                return TutorialRequest.None;
            }

            _presenting = false;
            _readyAt = now.Ticks + TicksBetweenSteps;
            if (_index == _steps.Count - 1)
            {
                _finished = true;
            }
            else if (_steps[_index + 1].FollowsOn &&
                !_steps[_index + 1].Done(now with { Paused = true }, now with { Paused = true }))
            {
                // Straight on to the next card, without a sector run in between.
                return ShowNext(now);
            }

            return step.PausesRace && now.Paused ? TutorialRequest.Resume : TutorialRequest.None;
        }
    }

    /// <summary>Puts up the next step the player has not already done.</summary>
    private TutorialRequest ShowNext(TutorialSignals now)
    {
        while (++_index < _steps.Count)
        {
            TutorialStep next = _steps[_index];
            // Judge it as the card would show it: a pausing step stops the race.
            TutorialSignals shown = next.PausesRace ? now with { Paused = true } : now;
            if (next.Done(shown, shown))
            {
                continue;
            }

            _presenting = true;
            _start = now;
            return next.PausesRace ? TutorialRequest.Pause : TutorialRequest.None;
        }

        _finished = true;
        return TutorialRequest.None;
    }

    public static IReadOnlyList<TutorialStep> DefaultSteps() => new[]
    {
        new TutorialStep(
            "THE RACE",
            new[]
            {
                "{MAP} shows every car on the circuit, with {YOUR CARS} below it.",
                "{TIMING} is on the right with {STRATEGY} below it. {RADIO} is lower down."
            },
            "Press `SPACE` to start the race.",
            (_, now) => !now.Paused),
        new TutorialStep(
            "YOUR CARS",
            new[]
            {
                "The {marker} in {TIMING} shows your cars. Keys and orders act on the car",
                "you pick with `1` or `2`, named on {the order line} at the bottom."
            },
            "Press `2` to select your second car.",
            (_, now) => now.SelectedCar == 2),
        new TutorialStep(
            "PACE",
            new[]
            {
                "PUSH is quicker but wears the tyres and burns fuel; SAVE does the",
                "opposite. STD sits between them. See it under {YOUR CARS}."
            },
            "Press `+` or `-` to change the selected car's pace.",
            (_, now) => now.PaceChanges > 0),
        new TutorialStep(
            "ORDERS",
            new[]
            {
                "Every order is in one menu on {the order line}: pit stops, pace, battery,",
                "fuel, team orders and more. The arrows choose and `ENTER` picks."
            },
            "Press `ENTER` to open the menu.",
            // The race waits while they look round: done once it is closed again.
            (_, now) => now.MenuOpens > 0 && now.Menu is null,
            Live: (step, now) => now.Menu switch
            {
                null => step,
                { List: null } => step with { Task = "Have a look along it, then press `ESC` to close it." },
                _ => step with { Task = "Press `ESC` to go back to the first list." }
            }),
        new TutorialStep(
            "THE PIT WALL SCREEN",
            new[]
            {
                "The race has two screens. `F2` is the pit wall: the numbers behind the",
                "race, with telemetry, pit plans, battles and the rain forecast."
            },
            "Press `F2`.",
            (_, now) => now.Focus == PitWallScreenFocus.PitWall),
        new TutorialStep(
            "BACK TO THE RACE",
            new[]
            {
                "{STRATEGY} ranks your pit plans, best first. {BATTLE} shows who you can",
                "pass, {WEATHER} when rain is due. `Tab` also switches screens."
            },
            "Press `F1`.",
            (_, now) => now.Focus == PitWallScreenFocus.Map),
        new TutorialStep(
            "RACE SPEED",
            new[]
            {
                "The race runs at 1x, 2x, 4x or 8x. `SPACE` pauses it at any time,",
                "and you can still give orders while it is paused."
            },
            MenuGuide.Start("Race", "4x"),
            (_, now) => now.SpeedOrders > 0,
            Live: MenuGuide.To("Race", "4x")),
        new TutorialStep(
            "HELP",
            new[]
            {
                "Every key, order and panel is explained in the help, and the",
                "race pauses while it is open."
            },
            "Press `?` to open the help, then `ESC` to close it.",
            (_, now) => now.HelpOpens > 0 && !now.HelpOpen),
        new TutorialStep(
            "WAIT FOR THE CALL",
            new[]
            {
                "This race needs a stop, for fuel and fresh tyres. {STRATEGY} shows when,",
                "and the engineer asks in the bar over the order line. Give it a few laps."
            },
            "Watch the race. {8x}, under {Race} in the menu, gets there sooner.",
            (_, now) => now.StopCallCar is not null || now.PitCalls > 0 ||
                (now.PlannedStop is PlannedStopSignal stop ? stop.Near : now.RaceDone >= LatestStopLesson),
            PausesRace: false,
            Live: (step, now) => now.PlannedStop is not PlannedStopSignal stop ? step : step with
            {
                Title = "WAIT FOR THE STOP",
                Lines = new[]
                {
                    $"Your plan brings car {stop.Car} in on lap {stop.Lap}: see its orders in {{YOUR CARS}}.",
                    "The radio says when the stop is a lap away, and you can still change it."
                }
            }),
        PitStops,
        new TutorialStep(
            "YOU'RE READY",
            new[]
            {
                "That's the tutorial. Nothing in this race counts for your career.",
                "Watch it to the flag, or pick {Skip to the flag} under {Race} in the menu."
            },
            "Enjoy the race.",
            (start, now) => now.Ticks >= start.Ticks + 2 * TicksBetweenSteps,
            PausesRace: false)
    };

    /// <summary>
    /// The stop the engineer asks for, or the one the race plan makes by itself.
    /// When there is neither by late in the race, the card practises the call instead and takes it back at once,
    /// because a stop nobody needs costs the race.
    /// </summary>
    private static readonly TutorialStep PitStops = new(
        "PIT STOPS",
        new[]
        {
            "The engineer wants a car in: {the bright bar} asks, and the radio says why.",
            "A stop costs about 20s, and gives the car fresh tyres and a full tank."
        },
        "Press `Y` to box, or `N` to stay out.",
        (start, now) => start.PitCalls > 0 || RunningCar(now) is null ||
            (start.StopCallCar is not null ? now.PitCalls > 0 || now.StopCallCar is null
                : start.PlannedStop is not null ? now.PitCalls > 0 || !now.Paused
                : now.PitCalls > 0 && now.OpenPitCar is null),
        Live: LivePitStops,
        FollowsOn: true);

    private static TutorialStep LivePitStops(TutorialStep step, TutorialSignals now)
    {
        // The answer goes to the car that asked, so there is no car to pick first.
        if (now.StopCallCar is not null)
        {
            return step;
        }

        if (now.PlannedStop is PlannedStopSignal stop)
        {
            return step with
            {
                Lines = new[]
                {
                    $"Car {stop.Car} boxes at the end of lap {stop.Lap}, as you planned: about 20s for fresh",
                    "tyres and a full tank. {Cancel stop}, under {Pit} in the menu, calls it off."
                },
                Task = "Press `SPACE` to race on and let it come in."
            };
        }

        int car = now.OpenPitCar ?? RunningCar(now) ?? now.SelectedCar;
        return step with
        {
            Lines = new[]
            {
                "The engineer has not asked for a stop yet, so practise the call: order",
                "one for the marked tyre, then take it back while there is time."
            },
            Task = MenuGuide.NextKey(now, "Pit", now.PitCalls > 0 ? "Cancel stop" : null, car)
        };
    }

    /// <summary>The selected car, or the other one when that has retired.</summary>
    private static int? RunningCar(TutorialSignals now) =>
        new[] { now.SelectedCar, 3 - now.SelectedCar }
            .Where(car => now.RetiredCars?.Contains(car) != true)
            .Select(car => (int?)car)
            .FirstOrDefault();
}
