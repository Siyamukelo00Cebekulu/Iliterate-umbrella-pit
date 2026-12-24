using PaddockMaster.Cli.RaceDisplay.Layouts;

namespace PaddockMaster.Cli.RaceDisplay.Tutorial;

/// <summary>
/// What the tutorial can see of the pit wall at one moment. The counts run
/// from the start of the session, so an order given before its step still
/// counts: <see cref="PitCalls"/> is pit calls (or practice and qualifying
/// runs) for either car, <see cref="SecondCarCalls"/> those for car 2,
/// <see cref="SetupOrders"/> setup changes in practice, and
/// <see cref="SpeedOrders"/> every accepted <c>speed</c> order, even one that
/// keeps the speed it had.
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
    int SetupOrders = 0);

/// <summary>
/// One lesson: what to read, what to do, and how to tell it was done.
/// In <see cref="Lines"/> and <see cref="Task"/>, <c>{TIMING}</c> marks a place
/// on screen to look at and <c>`F2`</c> marks a key or command to use; the card
/// colours them so the player's eye goes to the right spot.
/// <see cref="Done"/> gets the signals from when the step appeared and now.
/// A task is done whenever the player did it, before the step too, so it is
/// judged on the session's counts; only a step that just waits uses the first.
/// </summary>
public sealed record TutorialStep(
    string Title,
    IReadOnlyList<string> Lines,
    string Task,
    Func<TutorialSignals, TutorialSignals, bool> Done,
    bool PausesRace = true);

public enum TutorialRequest
{
    None,
    Pause,
    Resume
}

/// <summary>
/// The guided race. Each step appears a lap after the last one was done: the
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

    private readonly object _sync = new();
    private readonly IReadOnlyList<TutorialStep> _steps;
    private int _index = -1;
    private int _readyAt;
    private bool _presenting;
    private bool _finished;
    private TutorialSignals? _start;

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
            if (_finished)
            {
                return TutorialRequest.None;
            }

            if (!_presenting)
            {
                if (now.Ticks < _readyAt)
                {
                    return TutorialRequest.None;
                }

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

            return step.PausesRace && now.Paused ? TutorialRequest.Resume : TutorialRequest.None;
        }
    }

    public static IReadOnlyList<TutorialStep> DefaultSteps() => new[]
    {
        new TutorialStep(
            "THE PIT WALL",
            new[]
            {
                "{MAP} shows every car on the circuit, with {YOUR CARS} below it.",
                "{TIMING} is on the right, with {STRATEGY} and {RADIO} below."
            },
            "Press `SPACE` to start the race.",
            (_, now) => !now.Paused),
        new TutorialStep(
            "YOUR CARS",
            new[]
            {
                "The {marker} in {TIMING} shows your cars. Keys and commands act on",
                "the car you pick with `1` or `2`, named on the {command line}."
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
            "TIMING SCREEN",
            new[]
            {
                "`F1` to `F4` switch screens. `F2` shows the whole field with every column:",
                "interval, last and best lap, pit stops and team."
            },
            "Press `F2`.",
            (_, now) => now.Focus == PitWallScreenFocus.Timing),
        new TutorialStep(
            "RACE DATA",
            new[]
            {
                "`F3` puts strategy, battles, telemetry and the weather on one screen.",
                "`F4` is the classic pit wall, with the full car panel and commentary."
            },
            "Press `F3`.",
            (_, now) => now.Focus == PitWallScreenFocus.Data),
        new TutorialStep(
            "BACK TO THE MAP",
            new[]
            {
                "The map is home: {MAP}, {TIMING}, {STRATEGY}, {RADIO}, {YOUR CARS}.",
                "`Tab` also steps through the screens in turn."
            },
            "Press `F1`.",
            (_, now) => now.Focus == PitWallScreenFocus.Map),
        new TutorialStep(
            "PIT STOPS",
            new[]
            {
                "Type in the {command line} and press `ENTER`: it goes to car 2, the",
                "selected car. A pit call waits for the pit entry; `pit cancel` undoes it."
            },
            "Type `pit now hard` and press `ENTER`.",
            (_, now) => now.PitCalls > 0),
        new TutorialStep(
            "RACE SPEED",
            new[]
            {
                "The race runs at 1x, 2x, 4x or 8x. `SPACE` pauses it at any time,",
                "and the pit wall still takes commands while it is paused."
            },
            "Type `speed 4` and press `ENTER`.",
            (_, now) => now.SpeedOrders > 0),
        new TutorialStep(
            "HELP",
            new[]
            {
                "Every key, command and panel is explained in the help, and the",
                "race pauses while it is open."
            },
            "Press `?` to open the help, then `ESC` to close it.",
            (_, now) => now.HelpOpens > 0 && !now.HelpOpen),
        new TutorialStep(
            "YOU'RE READY",
            new[]
            {
                "That's the tutorial. Nothing in this race counts for your career.",
                "Watch it to the flag, or type `quit` twice to leave."
            },
            "Enjoy the race.",
            (start, now) => now.Ticks >= start.Ticks + 2 * TicksBetweenSteps,
            PausesRace: false)
    };
}
