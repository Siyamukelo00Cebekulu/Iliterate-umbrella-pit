using System.Text.Json;
using PaddockMaster.Cli.RaceDisplay.Tutorial;
using PaddockMaster.Core;

namespace PaddockMaster.Cli.Screens;

/// <summary>The eight stops of the first-session tutorial, in order.</summary>
public enum TutorialStop
{
    Hq = 1,
    Parts,
    Development,
    Staff,
    TeamView,
    Practice,
    Qualifying,
    Race
}

/// <summary>
/// One tutorial card: two lines about the screen and the key it asks for.
/// In the text, <c>{NEXT EVENT}</c> marks a place to look and <c>`C`</c> a key.
/// </summary>
public sealed record FirstSessionTip(int Step, string Title, IReadOnlyList<string> Lines, string Task);

/// <summary>What the player has done of the tutorial in one career.</summary>
public sealed record TutorialProgress(bool Started = false, bool Skipped = false, IReadOnlyList<int>? Done = null)
{
    public IReadOnlyList<int> Steps => Done ?? Array.Empty<int>();

    public bool Finished => Steps.Count >= FirstSessionTutorial.StepCount;
}

/// <summary>
/// The guided first session: a new career walks the player from Team HQ
/// through the car, development, staff and the team view, then through a
/// rehearsal weekend (practice, qualifying and a race on a copy of the
/// career, so none of it counts) before the season's real weekend opens.
/// A step is done when the player reaches the next step's screen or does
/// what the card asks. Each card asks for one key: a screen shows its own
/// card while it is the current step, and every other tutorial screen shows
/// the next key on the way there, so nothing has to be remembered.
/// The CLI only reads this; nothing here touches the career.
/// </summary>
public sealed class FirstSessionTutorial
{
    public const int StepCount = 8;

    /// <summary>Team HQ labels for the rehearsal weekend.</summary>
    public const string TryPractice = "Try practice";
    public const string TryQualifying = "Try qualifying";
    public const string TryRace = "Try the race";

    private readonly Action<TutorialProgress>? _save;

    public FirstSessionTutorial(TutorialProgress? progress = null, Action<TutorialProgress>? save = null)
    {
        Progress = progress ?? new TutorialProgress();
        _save = save;
    }

    public TutorialProgress Progress { get; private set; }

    /// <summary>True while the cards are showing and the real weekend is locked.</summary>
    public bool Active => Progress.Started && !Progress.Skipped && !Progress.Finished;

    /// <summary>The career offers the welcome until the tutorial is started, finished or skipped.</summary>
    public bool OffersWelcome => !Progress.Started && !Progress.Skipped && !Progress.Finished;

    /// <summary>The first step not yet done, while the tutorial is active.</summary>
    public TutorialStop? Current => Active
        ? Enum.GetValues<TutorialStop>().First(stop => !Progress.Steps.Contains((int)stop))
        : null;

    /// <summary>Why the season's own practice, qualifying and race are locked; null when they are open.</summary>
    public string? WeekendLock => Active
        ? "Locked until the tutorial weekend is done. ESC at Team HQ skips the tutorial."
        : null;

    public bool IsDone(TutorialStop stop) => Progress.Steps.Contains((int)stop);

    public void Start() => Set(Progress with { Started = true, Skipped = false });

    public void Skip() => Set(Progress with { Skipped = true });

    /// <summary>From step 1 again, for Office ▸ Tutorial.</summary>
    public void Restart() => Set(new TutorialProgress(Started: true));

    /// <summary>
    /// The player opened <paramref name="stop"/>'s screen. Reaching the step
    /// after the current one completes the current one.
    /// </summary>
    public void Visit(TutorialStop stop)
    {
        if (Current is TutorialStop current && (int)stop == (int)current + 1)
        {
            Complete(current);
        }
    }

    /// <summary>
    /// The player opened a part's upgrades. A project already running counts
    /// as the Development step done: the player started one before the card
    /// asked, and the slots may not take another.
    /// </summary>
    public void VisitDevelopment(bool projectRunning)
    {
        Visit(TutorialStop.Development);
        if (projectRunning)
        {
            Complete(TutorialStop.Development);
        }
    }

    /// <summary>The player did what <paramref name="stop"/>'s card asked. Returns true when that finished the tutorial.</summary>
    public bool Complete(TutorialStop stop)
    {
        if (!Active || Current != stop)
        {
            return false;
        }

        Set(Progress with { Done = Progress.Steps.Append((int)stop).ToArray() });
        return Progress.Finished;
    }

    /// <summary>The card for a framed screen, by its title, or null.</summary>
    public FirstSessionTip? TipFor(string screenTitle, HqContext? hq = null)
    {
        if (StopFor(screenTitle) is not TutorialStop stop || Current is not TutorialStop current)
        {
            return null;
        }

        if (stop == current)
        {
            return Tip(stop, hq ?? new HqContext());
        }

        // Every other tutorial screen points the way to the current step.
        return Pointer(current, stop, hq ?? new HqContext());
    }

    /// <summary>Which stop a framed screen belongs to.</summary>
    public static TutorialStop? StopFor(string screenTitle)
    {
        string title = screenTitle.ToUpperInvariant();
        return title switch
        {
            "TEAM HQ" => TutorialStop.Hq,
            "STAFF" => TutorialStop.Staff,
            "TEAM VIEW" => TutorialStop.TeamView,
            _ when title.StartsWith("CAR & PARTS", StringComparison.Ordinal) => TutorialStop.Parts,
            _ when title.StartsWith("DEVELOPMENT", StringComparison.Ordinal) => TutorialStop.Development,
            _ when title.StartsWith("CIRCUIT GUIDE", StringComparison.Ordinal) => TutorialStop.Practice,
            _ => null
        };
    }

    /// <summary>What Team HQ offers right now, so its card asks for a key that works.</summary>
    public sealed record HqContext(bool CarOpen = true);

    public static string Name(TutorialStop stop) => stop switch
    {
        TutorialStop.Hq => "Team HQ",
        TutorialStop.Parts => "Car & parts",
        TutorialStop.Development => "Development",
        TutorialStop.Staff => "Staff",
        TutorialStop.TeamView => "Team view",
        TutorialStop.Practice => "Practice",
        TutorialStop.Qualifying => "Qualifying",
        _ => "Race"
    };

    public static FirstSessionTip Tip(TutorialStop stop, HqContext hq) => stop switch
    {
        TutorialStop.Hq => new(1, "TEAM HQ", new[]
            {
                "{NEXT EVENT} is your next race and what the car needs there. {BUDGET}",
                "is your money. The menu below is everything you do between races."
            },
            hq.CarOpen
                ? "Press `C` for Car & parts, or `ENTER` on it"
                : "Press `ENTER` on the green bar to set up the team"),
        TutorialStop.Parts => new(2, "CAR & PARTS", new[]
            {
                "Every part wears. {LEFT} is races until it fails; {RISK} is the chance.",
                "The car lights up the selected part; `ENTER` does what the green bar says."
            },
            "Press `D` for the selected part's upgrades"),
        TutorialStop.Development => new(3, "DEVELOPMENT", new[]
            {
                "Each branch improves the part a different way, with the time it gains",
                "at each track, the cost and the odds. Picking one locks the others."
            },
            "Press `ENTER` on a branch to start a project"),
        TutorialStop.Staff => new(4, "STAFF", new[]
            {
                "Your people. Better ratings build upgrades faster and fail less.",
                "An empty seat says vacant: `M` opens the staff market for it."
            },
            "Press `V` for the team view"),
        TutorialStop.TeamView => new(5, "TEAM VIEW", new[]
            {
                "Eight tabs, one team: drivers to history. {LEFT/RIGHT} flips between",
                "them, and the lit tab is where you are. Each tab lists its own keys."
            },
            "`RIGHT` for the next tab, `ESC` when you are done"),
        TutorialStop.Practice => new(6, "PRACTICE", new[]
            {
                "The {TRACK} corner by corner, what it asks of a car, and the weather.",
                "Practice is where the team learns it: laps build the car's setup."
            },
            $"Press `ESC`: {TryPractice} waits at Team HQ"),
        TutorialStop.Qualifying => new(7, "QUALIFYING", QualifyingWhy, $"`ENTER` on {TryQualifying} at Team HQ"),
        _ => new(8, "RACE", RaceWhy, $"`ENTER` on {TryRace} at Team HQ")
    };

    private static readonly string[] PracticeWhy =
    {
        "Practice builds the setup and teaches the tyres. Later you can let the",
        "team run it with Sim practice; this first weekend is a rehearsal."
    };

    private static readonly string[] QualifyingWhy =
    {
        "Qualifying sets the grid: Q1 and Q2 knock out the slowest cars and Q3",
        "decides pole. Later, Sim qualifying lets the team run it for you."
    };

    private static readonly string[] RaceWhy =
    {
        "Plan the race first, then run it: pace, tyres, pit calls and radio.",
        "When it ends, the season's own weekend unlocks and counts for points."
    };

    /// <summary>
    /// The card on <paramref name="screen"/> while the current step is
    /// somewhere else: why the next step matters and the one key that heads
    /// there from this screen. The next screen then gives the key after that.
    /// </summary>
    private static FirstSessionTip Pointer(TutorialStop current, TutorialStop screen, HqContext hq)
    {
        IReadOnlyList<string> why = current switch
        {
            TutorialStop.Hq => new[] { "Team HQ is home: everything between races starts there.", string.Empty },
            TutorialStop.Parts => new[] { "Condition, races left and risk for every part on the car.", string.Empty },
            TutorialStop.Development => new[] { "Every part has an upgrade tree: pick one path and the rest lock.", string.Empty },
            TutorialStop.Staff => new[] { "Good staff make projects faster and safer.", string.Empty },
            TutorialStop.TeamView => new[] { "Drivers, car, money, sponsors and standings, one tab each.", string.Empty },
            TutorialStop.Practice => PracticeWhy,
            TutorialStop.Qualifying => QualifyingWhy,
            _ => RaceWhy
        };
        string task = (screen, current) switch
        {
            (TutorialStop.Hq, TutorialStop.Parts or TutorialStop.Development) when !hq.CarOpen =>
                "Press `ENTER` on the green bar to set up the team first",
            (TutorialStop.Hq, TutorialStop.Parts or TutorialStop.Development) => "Press `C` for Car & parts",
            (TutorialStop.Hq, TutorialStop.Staff) => "Press `S` for staff",
            (TutorialStop.Hq, TutorialStop.TeamView) => "Press `V` for the team view",
            (TutorialStop.Hq, TutorialStop.Practice) => $"`ENTER` on {TryPractice}; nothing in it counts",
            (TutorialStop.Hq, TutorialStop.Qualifying) => $"`ENTER` on {TryQualifying}; nothing in it counts",
            (TutorialStop.Hq, _) => $"`ENTER` on {TryRace}; nothing in it counts",
            (TutorialStop.Parts, TutorialStop.Development) => "Press `D` for the selected part's upgrades",
            (TutorialStop.Staff, TutorialStop.TeamView) => "Press `V` for the team view",
            _ => "Press `ESC` to head back to Team HQ"
        };
        return new((int)current, $"NEXT: {Name(current).ToUpperInvariant()}", why, task);
    }

    /// <summary>The tips on the practice screen during the rehearsal weekend.</summary>
    public static IReadOnlyList<TutorialStep> PracticeSteps() => new[]
    {
        new TutorialStep(
            "PRACTICE",
            new[]
            {
                "{MAP} shows every car on track and {TIMING} the best laps, like the race.",
                "{YOUR CARS} wait in the garage until you send them out."
            },
            "Press `SPACE` to start the clock.",
            (_, now) => !now.Paused),
        new TutorialStep(
            "SEND A CAR OUT",
            new[]
            {
                "Every order is in one menu and goes to the picked car: car 1 now. {Run} asks",
                "how many laps and on which tyre. Laps build setup and teach tyres."
            },
            MenuGuide.Start("Run"),
            (_, now) => now.PitCalls > 0,
            Live: (step, now) => SetLaps(step, now, tryIt: true, new[]
            {
                "`UP` adds a lap to the run and `DOWN` takes one off: see {the order line}.",
                "Three laps on one tyre are enough to learn how long it lasts."
            }),
            FollowsOn: true),
        new TutorialStep(
            "PACE",
            new[]
            {
                "PUSH is quicker but wears the tyres and risks mistakes; SAVE does the",
                "opposite. `-` steps down again. See it under {YOUR CARS}."
            },
            "Press `+` to push.",
            (_, now) => now.PaceChanges > 0),
        new TutorialStep(
            "THE SECOND CAR",
            new[]
            {
                "`2` picks car 2 and `1` car 1; every order goes to the picked car.",
                "{Long run} is six laps on mediums, to learn how long they last."
            },
            "Press `2` to pick car 2.",
            (_, now) => now.SecondCarCalls > 0,
            Live: MenuGuide.To("Long run", car: 2)),
        new TutorialStep(
            "SPEED AND SKIP",
            new[]
            {
                "The clock runs at 1x, 2x, 4x or 8x. The last choice in {Session} hands both",
                "cars to the team and runs the rest at once, like Sim practice at Team HQ."
            },
            MenuGuide.Start("Session", "4x"),
            (_, now) => now.SpeedOrders > 0,
            Live: MenuGuide.To("Session", "4x")),
        // The clock runs while this one waits, and the card asks only for the order that works now.
        new TutorialStep(
            "SETUP",
            new[]
            {
                "After a lap the driver names the weakest part, and the crew can work on it.",
                "That takes four minutes in the garage and makes the car quicker."
            },
            MenuGuide.Start("Setup"),
            (_, now) => now.SetupOrders > 0,
            PausesRace: false,
            Live: (step, now) => now.Setup switch
            {
                SetupStage.NeedsRun => Order(step, now, "Car 1 has not done a lap yet, so send it out first.", "Run"),
                SetupStage.OnFirstLap => step with { Task = "Car 1 is on its first lap: let it finish." },
                SetupStage.NeedsBox => Order(step, now, "Car 1 is on track, as {YOUR CARS} shows, so call it in first.", "Box"),
                SetupStage.ComingIn => step with { Task = "Car 1 is on its way in." },
                _ => step with { Task = MenuGuide.NextKey(now, "Setup", car: 1) }
            }),
        new TutorialStep(
            "KEEP LAPPING",
            new[]
            {
                "More laps and setup changes raise SETUP, worth up to +5 race pace.",
                "When the clock runs out, a key shows the timesheet."
            },
            "Nothing in this session counts.",
            (start, now) => now.Ticks >= start.Ticks + 2 * RaceTutorial.TicksBetweenSteps,
            PausesRace: false)
    };

    /// <summary>The tips on the qualifying screen during the rehearsal weekend.</summary>
    public static IReadOnlyList<TutorialStep> QualifyingSteps() => new[]
    {
        new TutorialStep(
            "QUALIFYING",
            new[]
            {
                "Three rounds: after Q1 and Q2 the slowest cars are knocked out, and",
                "Q3 sets the front of the grid. Only your best lap counts."
            },
            "Press `SPACE` to start the clock.",
            (_, now) => !now.Paused),
        new TutorialStep(
            "SET A LAP",
            new[]
            {
                "{TIMING} marks the drop zone in red: end a round below that line and",
                "you are out. Soft tyres are the quickest over one lap."
            },
            MenuGuide.Start("Run"),
            (_, now) => now.PitCalls > 0,
            Live: (step, now) => SetLaps(step, now, tryIt: false, QualifyingLaps),
            FollowsOn: true),
        new TutorialStep(
            "BOTH CARS",
            new[]
            {
                "Car 2 needs a lap too. Orders go to the picked car, so pick car 2",
                "first, then send it out the same way."
            },
            "Press `2` to pick car 2.",
            (_, now) => now.SecondCarCalls > 0,
            Live: (step, now) => SetLaps(step, now, tryIt: false, QualifyingLaps, car: 2)),
        new TutorialStep(
            "READ THE LAP",
            new[]
            {
                "On a lap, {YOUR CARS} shows each sector and the place you are on for.",
                "Sector colours: purple best of all, green your own best, yellow slower."
            },
            "Watch the sectors come in.",
            (start, now) => now.Ticks >= start.Ticks + RaceTutorial.TicksBetweenSteps,
            PausesRace: false,
            Live: (step, now) => now.LapWorthFinishing switch
            {
                true => step with { Task = "This lap is on for the cut: let it finish." },
                false => step with { Task = "This lap misses the cut: {Box} in the menu gives it up and saves tyres." },
                null => step
            }),
        new TutorialStep(
            "EVERY ROUND",
            new[]
            {
                "Send both cars out again in each round you reach. The last choice in",
                "{Session} lets the team finish for you, the same as Sim qualifying."
            },
            "This grid is only for the rehearsal race.",
            (start, now) => now.Ticks >= start.Ticks + 2 * RaceTutorial.TicksBetweenSteps,
            PausesRace: false)
    };

    private static readonly string[] QualifyingLaps =
    {
        "`UP` and `DOWN` set the laps of the run, one or two: see {the order line}.",
        "A second lap is one more try before coming in, on tyres a lap older."
    };

    /// <summary>
    /// A card that sends a car out. Once the {Run} list is open it explains the
    /// laps, and with <paramref name="tryIt"/> asks for a lap more before the tyre.
    /// </summary>
    private static TutorialStep SetLaps(TutorialStep step, TutorialSignals now, bool tryIt, string[] laps, int? car = null)
    {
        step = step with { Task = MenuGuide.NextKey(now, "Run", car: car) };
        return now.Menu is not { List: "Run" } menu ? step : step with
        {
            Lines = laps,
            Task = tryIt && menu.Count < 2 ? "Press `UP` for a run of two laps." : step.Task
        };
    }

    /// <summary>The setup card when car 1 needs another order before the crew can work on it.</summary>
    private static TutorialStep Order(TutorialStep step, TutorialSignals now, string why, string order) =>
        step with { Lines = new[] { step.Lines[0], why }, Task = MenuGuide.NextKey(now, order, car: 1) };

    private void Set(TutorialProgress progress)
    {
        Progress = progress;
        _save?.Invoke(progress);
    }
}

/// <summary>
/// Keeps one career's tutorial progress in a small file of its own, in a
/// tutorial folder beside the saves folder, named like the save slot.
/// </summary>
public sealed class TutorialProgressStore
{
    private readonly string _path;

    public TutorialProgressStore(string path)
    {
        _path = path;
    }

    public string Path => _path;

    /// <summary>The file for <paramref name="slotName"/>.</summary>
    public static TutorialProgressStore ForSlot(string saveDirectory, string slotName)
    {
        string root = System.IO.Path.GetDirectoryName(System.IO.Path.TrimEndingDirectorySeparator(saveDirectory))
            ?? saveDirectory;
        return new TutorialProgressStore(System.IO.Path.Combine(
            root,
            "tutorial",
            SaveSlotStore.ToFileName(slotName) + ".json"));
    }

    /// <summary>
    /// The progress a career begins its session with. A new career always
    /// starts afresh, even in a slot an earlier career used; a career saved
    /// before the tutorial existed gets no welcome, only Office ▸ Tutorial.
    /// </summary>
    public TutorialProgress Open(bool newCareer)
    {
        if (!newCareer)
        {
            return Load() ?? new TutorialProgress(Skipped: true);
        }

        var fresh = new TutorialProgress();
        Save(fresh);
        return fresh;
    }

    /// <summary>The career's progress, or null for a career that has never had one.</summary>
    public TutorialProgress? Load()
    {
        try
        {
            return File.Exists(_path)
                ? JsonSerializer.Deserialize<TutorialProgress>(File.ReadAllText(_path)) ?? new TutorialProgress()
                : null;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            // A damaged file only costs the tutorial, never the game.
            return new TutorialProgress();
        }
    }

    public void Save(TutorialProgress progress)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(progress));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Forgets the career's progress, for a deleted save.</summary>
    public void Delete()
    {
        try
        {
            File.Delete(_path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A leftover file is harmless: a new career in the slot starts afresh.
        }
    }
}
