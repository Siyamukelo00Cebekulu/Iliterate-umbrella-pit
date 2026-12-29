using System.Text;
using System.Threading.Channels;
using PaddockMaster.Cli.Help;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Iso;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.RaceDisplay.Tutorial;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay;

/// <summary>What a typed session line asks for.</summary>
public sealed record SessionInput(
    SessionCommand? Command = null,
    int? SelectCar = null,
    int? Speed = null,
    bool TogglePause = false,
    bool Skip = false,
    string? HelpTopic = null,
    bool Help = false,
    string? Error = null,
    int PaceStep = 0);

/// <summary>
/// Runs practice or qualifying live on the session screen. Time passes like a
/// race (a sector every ten seconds at 1x); typed commands go to the session
/// and are recorded so the game can replay the session exactly. `skip` hands
/// both cars to the team and runs the rest at once.
/// </summary>
public sealed class SessionScreenHost
{
    private const int MessageLimit = 12;

    /// <summary>The map moves the cars between ticks, a few times a second.</summary>
    private const int MapFrameMs = 250;

    /// <summary>Ticks an answer stays on the command line before the hints return.</summary>
    private const int FeedbackTicks = 2;

    private static readonly PaceMode[] PaceLadder = { PaceMode.Conserve, PaceMode.Neutral, PaceMode.Push };
    private readonly IAnsiConsole _console;
    private readonly TrackSession _session;
    private readonly string _playerTeam;
    private readonly string _circuitName;
    private readonly SessionScreenRenderer _renderer;
    private readonly RacePacer _pacer;
    private readonly IRaceKeyInput _keyInput;
    private readonly HelpOverlay? _help;
    private readonly bool _tint;
    private readonly Theme _theme;
    private readonly RaceTutorial? _tutorial;
    private readonly Func<TimeSpan, CancellationToken, Task> _frameDelay;
    private int _ticks;
    private int _runs;
    private int _secondCarRuns;
    private int _speedOrders;
    private int _helpOpens;
    private int _paceChanges;
    private int _setupOrders;
    private int _feedbackTick;
    private (int Car, int Laps)? _boxArmed;
    private readonly OrderMenu _menu = new();
    private readonly StringBuilder _buffer = new();
    private readonly List<string> _messages = new();
    private string? _feedback;
    private bool _paused;
    private bool _pausedBeforeHelp;
    private int _speed = 1;
    private RaceCamera _camera = RaceCamera.Circuit;
    private bool _following;
    private (int Tick, double Fraction) _shown;

    public SessionScreenHost(
        IAnsiConsole console,
        TrackSession session,
        string playerTeam,
        string circuitName,
        Theme theme,
        HelpContent? help = null,
        RacePacer? pacer = null,
        IRaceKeyInput? keyInput = null,
        Func<TimeSpan, CancellationToken, Task>? frameDelay = null,
        RaceTutorial? tutorial = null)
    {
        _console = console;
        _theme = theme;
        _tutorial = tutorial;
        _session = session;
        _playerTeam = playerTeam;
        _circuitName = circuitName;
        _renderer = new SessionScreenRenderer(theme);
        _tint = !theme.NoColor;
        _pacer = pacer ?? new RacePacer();
        _keyInput = keyInput ?? new ConsoleInputPump(theme.Pixels);
        _frameDelay = frameDelay ?? Task.Delay;
        _help = help is null ? null : new HelpOverlay(help, theme);
        Drain();
    }

    public int SelectedCar { get; private set; } = 1;

    public bool IsPaused => _paused;

    /// <summary>Where the track is seen from.</summary>
    public RaceCamera Camera => _camera;

    public int Speed => _speed;

    public IReadOnlyList<string> Messages => _messages;

    /// <summary>The tutorial whose card sits under the session, if any.</summary>
    public RaceTutorial? Tutorial => _tutorial;

    public string? Feedback => _feedback;

    /// <summary>
    /// Reads one typed line. Commands never name a car: they go to
    /// <paramref name="selectedCar"/>, picked with 1 or 2, and a number in
    /// `run` is the lap count.
    /// </summary>
    public static SessionInput Parse(string input, int selectedCar, IReadOnlyList<string> drivers)
    {
        string[] words = input.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return new SessionInput();
        }

        // The race's word for coming in works here too.
        string verb = words[0] == "pit" ? "box" : words[0];
        string[] rest = words[1..];
        if (verb is "?" or "help" or "h")
        {
            return new SessionInput(Help: true, HelpTopic: rest.Length > 0 ? string.Join(' ', rest) : "sessions");
        }

        if (verb is "p" or "pause")
        {
            return new SessionInput(TogglePause: true);
        }

        if (verb is "skip" or "quit" or "q" or "sim")
        {
            return new SessionInput(Skip: true);
        }

        if (verb is "speed" or "x")
        {
            return rest.Length == 1 && int.TryParse(rest[0].TrimEnd('x'), out int speed) && speed is 1 or 2 or 4 or 8
                ? new SessionInput(Speed: speed)
                : new SessionInput(Error: "Speed is 1, 2, 4 or 8.");
        }

        if (verb is "1" or "2" or "car")
        {
            string number = verb == "car" && rest.Length > 0 ? rest[0] : verb;
            return number is "1" or "2" && int.Parse(number) <= drivers.Count
                ? new SessionInput(SelectCar: int.Parse(number))
                : new SessionInput(Error: "Pick car 1 or 2.");
        }

        if (verb is "+" or "-")
        {
            return new SessionInput(PaceStep: verb == "+" ? 1 : -1);
        }

        if (verb == "pace")
        {
            PaceMode? pace = rest.Length != 1 ? null : rest[0] switch
            {
                "push" => PaceMode.Push,
                "std" or "standard" or "neutral" => PaceMode.Neutral,
                "save" or "conserve" => PaceMode.Conserve,
                _ => null
            };
            return pace is PaceMode mode
                ? new SessionInput(new SessionPaceCommand(drivers[selectedCar - 1], mode))
                : new SessionInput(Error: "Pace is push, std or save.");
        }

        if (verb == "setup")
        {
            return rest.Length == 0
                ? new SessionInput(new SessionSetupCommand(drivers[selectedCar - 1]))
                : new SessionInput(Error: "Type setup on its own: the feedback says what changes.");
        }

        bool longRun = verb == "long";
        if (longRun)
        {
            verb = "run";
            rest = rest.Where(word => word != "run").ToArray();
        }

        if (!"run".StartsWith(verb) && !"abort".StartsWith(verb) && !"box".StartsWith(verb) &&
            !"auto".StartsWith(verb) && verb != "go")
        {
            return new SessionInput(Error: $"Unknown command '{verb}'. Try: run soft 3, long run, box, setup, pace push, speed 4, skip.");
        }

        int car = selectedCar;
        int? laps = null;
        TyreCompound? tyre = null;
        bool run = !"abort".StartsWith(verb) && !"box".StartsWith(verb) && !"auto".StartsWith(verb);
        foreach (string word in rest)
        {
            if (word is "out" or "on" or "for" or "laps" or "lap" or "now")
            {
                continue;
            }

            if (Tyre(word) is TyreCompound compound)
            {
                tyre = compound;
            }
            else if (word.StartsWith('x') && int.TryParse(word[1..], out int timesLaps))
            {
                laps = timesLaps;
            }
            else if (int.TryParse(word, out int number))
            {
                // Only `run` takes a number, once: anything else is the old car number.
                if (!run || laps is not null)
                {
                    return new SessionInput(Error: "Commands no longer take a car number: press 1 or 2 to pick the car.");
                }

                laps = number;
            }
            else
            {
                return new SessionInput(Error: $"Did not understand '{word}'.");
            }
        }

        if (car < 1 || car > drivers.Count)
        {
            return new SessionInput(Error: $"There is no car {car}.");
        }

        string driver = drivers[car - 1];
        if ("abort".StartsWith(verb) || "box".StartsWith(verb))
        {
            return new SessionInput(new SessionAbortCommand(driver));
        }

        return "auto".StartsWith(verb)
            ? new SessionInput(new SessionAutoCommand(driver))
            : new SessionInput(new SessionRunCommand(driver, tyre, laps ?? (longRun ? SetupRules.LongRunLaps : 1)));
    }

    private static TyreCompound? Tyre(string word) => word switch
    {
        "s" or "soft" or "softs" => TyreCompound.Soft,
        "m" or "med" or "medium" or "mediums" => TyreCompound.Medium,
        "h" or "hard" or "hards" => TyreCompound.Hard,
        "i" or "int" or "inter" or "inters" or "intermediate" or "intermediates" => TyreCompound.Intermediate,
        "w" or "wet" or "wets" => TyreCompound.Wet,
        _ => null
    };

    /// <summary>Handles a typed line now (used by the key loop and by tests).</summary>
    public void Submit(string input)
    {
        IReadOnlyList<string> drivers = _session.GetSnapshot().PlayerCars.Select(car => car.DriverName).ToArray();
        SessionInput parsed = Parse(input, SelectedCar, drivers);
        _feedback = parsed.Error;
        _feedbackTick = Volatile.Read(ref _ticks);
        if (parsed.Command is SessionAbortCommand && AsksBeforeBoxing())
        {
            return;
        }

        if (parsed.Command is SessionAbortCommand)
        {
            _boxArmed = null;
        }

        if (parsed.Help)
        {
            OpenHelp(parsed.HelpTopic);
        }
        else if (parsed.TogglePause)
        {
            _paused = !_paused;
        }
        else if (parsed.Speed is int speed)
        {
            _speed = speed;
            _speedOrders++;
            _feedback = $"Speed {speed}x.";
        }
        else if (parsed.SelectCar is int car)
        {
            SelectedCar = car;
        }
        else if (parsed.Skip)
        {
            SkipToEnd();
        }
        else if (parsed.PaceStep != 0)
        {
            StepPace(parsed.PaceStep);
        }
        else if (parsed.Command is SessionCommand command)
        {
            Give(command);
        }
    }

    private void Give(SessionCommand command)
    {
        string? error = _session.Submit(command);
        if (error is null)
        {
            CountOrder(command);
        }

        _feedback = error ?? command switch
        {
            SessionRunCommand run => $"{SessionScreenRenderer.ShortName(run.DriverName)}: out you go, {run.Laps} lap{(run.Laps == 1 ? string.Empty : "s")}.",
            SessionPaceCommand pace => $"{SessionScreenRenderer.ShortName(pace.DriverName)}: {PaceName(pace.Pace)} pace.",
            SessionSetupCommand setup => $"{SessionScreenRenderer.ShortName(setup.DriverName)}: changing the setup.",
            SessionAbortCommand abort => $"{SessionScreenRenderer.ShortName(abort.DriverName)}: box, box.",
            _ => $"{SessionScreenRenderer.ShortName(command.DriverName)}: the team runs this car now."
        };
    }

    /// <summary>
    /// A qualifying lap that is on for the cut is not thrown away by one word:
    /// the first `box` asks, and Y or a second `box` on the same lap brings the car in.
    /// </summary>
    private bool AsksBeforeBoxing()
    {
        TrackSessionSnapshot snapshot = _session.GetSnapshot();
        SessionCarSnapshot? car = snapshot.Cars.FirstOrDefault(item => item.CarNumber == SelectedCar);
        if (snapshot.Kind != SessionKind.Qualifying || car is null || snapshot.LapWorthFinishing(SelectedCar) != true ||
            _boxArmed == (SelectedCar, car.Laps))
        {
            return false;
        }

        _boxArmed = (SelectedCar, car.Laps);
        _feedback = null;
        return true;
    }

    /// <summary>The question about giving a lap up. It stays until it is answered or that lap is over.</summary>
    private DecisionView? BoxQuestion(TrackSessionSnapshot snapshot)
    {
        if (_boxArmed is not { } asked ||
            snapshot.Cars.FirstOrDefault(car => car.CarNumber == asked.Car) is not { State: SessionCarState.Flying } car ||
            car.Laps != asked.Laps)
        {
            return null;
        }

        int? place = snapshot.PlayerCars.First(item => item.CarNumber == asked.Car).PredictedPosition;
        return new DecisionView(
            $"CAR {asked.Car}",
            $"Give the lap up? {SessionScreenRenderer.ShortName(car.DriverName)} is on for P{place}.",
            new[] { "Box now", "Finish the lap" });
    }

    private void CountOrder(SessionCommand command)
    {
        switch (command)
        {
            case SessionRunCommand:
                _runs++;
                _secondCarRuns += SelectedCar == 2 ? 1 : 0;
                break;
            case SessionPaceCommand:
                _paceChanges++;
                break;
            case SessionSetupCommand:
                _setupOrders++;
                break;
        }
    }

    /// <summary>One step up or down the pace ladder for the selected car.</summary>
    private void StepPace(int direction)
    {
        PlayerSessionCarSnapshot? car = _session.GetSnapshot().PlayerCars.FirstOrDefault(item => item.CarNumber == SelectedCar);
        if (car is null)
        {
            return;
        }

        int current = Array.IndexOf(PaceLadder, car.Pace);
        int next = Math.Clamp(current + direction, 0, PaceLadder.Length - 1);
        string name = SessionScreenRenderer.ShortName(car.DriverName);
        if (next == current)
        {
            _feedback = $"{name} is already on {PaceName(car.Pace)} pace.";
            return;
        }

        var order = new SessionPaceCommand(car.DriverName, PaceLadder[next]);
        _feedback = _session.Submit(order) ?? $"{name}: {PaceName(order.Pace)} pace.";
        if (_feedback.EndsWith(" pace.", StringComparison.Ordinal))
        {
            CountOrder(order);
        }
    }

    private static string PaceName(PaceMode pace) => pace switch
    {
        PaceMode.Push => "push",
        PaceMode.Conserve => "save",
        _ => "standard"
    };

    /// <summary>Both cars to the team plan, and the rest of the session run at once.</summary>
    public void SkipToEnd()
    {
        foreach (PlayerSessionCarSnapshot car in _session.GetSnapshot().PlayerCars.Where(car => !car.Auto))
        {
            _session.Submit(new SessionAutoCommand(car.DriverName));
        }

        _session.RunToEnd();
        Drain();
    }

    public IReadOnlyList<string> BuildLines(int width = 80, int height = 24) =>
        _renderer.Lines(_session.GetSnapshot(), State(), width, height);

    /// <summary>The screen with the track picture, and whether the camera is beside a car.</summary>
    private IRenderable BuildScreen(int width, int height)
    {
        TrackSessionSnapshot snapshot = _session.GetSnapshot();
        SessionScreenState state = State();
        // The clock can start a new sector between reading the session and reading
        // the clock: within a sector no car goes backwards.
        double fraction = snapshot.Tick == _shown.Tick ? Math.Max(_shown.Fraction, state.SectorFraction) : state.SectorFraction;
        _shown = (snapshot.Tick, fraction);
        _following = SessionScreenRenderer.CameraFor(snapshot, state) == RaceCamera.Follow;
        return _renderer.Build(snapshot, state with { SectorFraction = fraction }, width, height);
    }

    public Task RunAsync(int speedMultiplier = 1, CancellationToken cancellationToken = default)
    {
        _ = RacePacer.GetTickInterval(speedMultiplier);
        _speed = speedMultiplier;
        StepTutorial();
        return _console.Live(Frame()).StartAsync(async context =>
        {
            context.Refresh();
            using var run = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Channel<ConsoleKeyInfo> input = Channel.CreateUnbounded<ConsoleKeyInfo>();
            Task inputTask = _keyInput.ReadKeysAsync(input.Writer, run.Token);
            int ticked = 0;
            long lastMapFrame = Environment.TickCount64;
            (int, int) size = (_console.Profile.Width, _console.Profile.Height);
            Task pacing = _pacer.RunAsync(
                () => _session.IsFinished,
                _session.Step,
                () => _speed,
                () =>
                {
                    Interlocked.Increment(ref _ticks);
                    Interlocked.Exchange(ref ticked, 1);
                },
                run.Token,
                () => _paused || _tutorial?.HoldsAt(Volatile.Read(ref _ticks)) == true);
            try
            {
                while (!_session.IsFinished)
                {
                    bool refresh = Interlocked.Exchange(ref ticked, 0) != 0;
                    if (refresh)
                    {
                        Drain();
                        if (Volatile.Read(ref _ticks) - _feedbackTick >= FeedbackTicks)
                        {
                            _feedback = null;
                        }
                    }

                    if (!_paused && Environment.TickCount64 - lastMapFrame >= IsoRaceMap.Pace(_theme, _following, MapFrameMs).FrameMs)
                    {
                        lastMapFrame = Environment.TickCount64;
                        refresh = true;
                    }

                    while (input.Reader.TryRead(out ConsoleKeyInfo key))
                    {
                        HandleKey(key);
                        StepTutorial();
                        refresh = true;
                    }

                    if (StepTutorial())
                    {
                        refresh = true;
                    }

                    if (size != (_console.Profile.Width, _console.Profile.Height))
                    {
                        // Zooming changes the size of a cell as well as how many fit.
                        size = (_console.Profile.Width, _console.Profile.Height);
                        _theme.Pixels?.AskSize(_console.Profile.Out.Writer);
                        refresh = true;
                    }

                    if (refresh)
                    {
                        context.UpdateTarget(Frame());
                    }

                    if (pacing.IsCompleted && !_session.IsFinished)
                    {
                        await pacing.ConfigureAwait(false);
                        throw new InvalidOperationException("The session clock stopped before the flag.");
                    }

                    await _frameDelay(TimeSpan.FromMilliseconds(IsoRaceMap.Pace(_theme, _following, MapFrameMs).RestMs), run.Token).ConfigureAwait(false);
                }

                Drain();
                // The last laps can run between two frames: let the tutorial see them.
                StepTutorial();
                context.UpdateTarget(Frame());
                if (!Console.IsInputRedirected)
                {
                    // Leave the final timesheet up until a key.
                    while (!input.Reader.TryRead(out _))
                    {
                        await _frameDelay(TimeSpan.FromMilliseconds(50), run.Token).ConfigureAwait(false);
                    }
                }
            }
            finally
            {
                run.Cancel();
                try
                {
                    await inputTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (run.IsCancellationRequested)
                {
                }

                try
                {
                    await pacing.ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (run.IsCancellationRequested)
                {
                }
            }
        });
    }

    private SessionScreenState State()
    {
        TrackSessionSnapshot snapshot = _session.GetSnapshot();
        return new SessionScreenState(
            _circuitName,
            SelectedCar,
            _buffer.ToString(),
            _feedback,
            _paused,
            _speed,
            _messages,
            _pacer.SectorProgress,
            _camera,
            _menu.View(OrderMenu.ForSession(snapshot, SelectedCar)),
            BoxQuestion(snapshot));
    }

    private IRenderable Frame()
    {
        int width = _console.Profile.Width;
        int height = _console.Profile.Height;
        if (_help?.IsOpen == true)
        {
            return new AmberTint(_help.Build(width, height, "SESSION PAUSED"), _tint);
        }

        TutorialStep? step = _tutorial?.Card;
        if (step is not null || (_tutorial is { IsFinished: false } && !_session.IsFinished))
        {
            // The card has the foot of the screen until the tutorial is over, between
            // two steps too, so the session above it never changes size.
            const string Running = "The session is running. Nothing in it counts for your career.";
            return new AmberTint(
                new Rows(
                    BuildScreen(width, height - TutorialCard.Height),
                    step is null
                        ? TutorialCard.BuildBetween(_theme, _tutorial!.StepNumber, _tutorial.Steps.Count, width, Running)
                        : TutorialCard.Build(
                            _theme,
                            step,
                            _tutorial!.StepNumber,
                            _tutorial.Steps.Count,
                            _paused,
                            width,
                            waiting: "The session waits for you. Nothing in it counts for your career.",
                            running: Running)),
                _tint);
        }

        return new AmberTint(BuildScreen(width, height), _tint);
    }

    /// <summary>
    /// Lets the tutorial show its next step or close the current one, pausing
    /// or resuming the clock as it asks. Returns true when the card changed.
    /// </summary>
    public bool StepTutorial()
    {
        if (_tutorial is null || _tutorial.IsFinished)
        {
            return false;
        }

        TrackSessionSnapshot snapshot = _session.GetSnapshot();
        TutorialStep? before = _tutorial.Current;
        TutorialRequest request = _tutorial.Update(new TutorialSignals(
            Volatile.Read(ref _ticks),
            _paused,
            SelectedCar,
            PitWallScreenFocus.PitWall,
            _help?.IsOpen == true,
            _speed,
            _paceChanges,
            _runs,
            _helpOpens,
            _speedOrders,
            _secondCarRuns,
            _setupOrders,
            Setup: SetupStageOf(snapshot),
            LapWorthFinishing: snapshot.LapWorthFinishing(SelectedCar)));
        if (request == TutorialRequest.Pause)
        {
            _paused = true;
        }
        else if (request == TutorialRequest.Resume)
        {
            _paused = false;
        }

        return !ReferenceEquals(before, _tutorial.Current);
    }

    /// <summary>What car 1 needs before `setup` would be accepted.</summary>
    private static SetupStage SetupStageOf(TrackSessionSnapshot snapshot)
    {
        SessionCarSnapshot? car = snapshot.Cars.FirstOrDefault(item => item.CarNumber == 1);
        bool hasFeedback = snapshot.PlayerCars.FirstOrDefault(item => item.CarNumber == 1)?.Feedback is not null;
        return car?.State switch
        {
            SessionCarState.OutLap or SessionCarState.Flying => hasFeedback ? SetupStage.NeedsBox : SetupStage.OnFirstLap,
            SessionCarState.InLap => SetupStage.ComingIn,
            _ => hasFeedback ? SetupStage.Ready : SetupStage.NeedsRun
        };
    }

    /// <summary>The screen as text, card included, for tests.</summary>
    public IRenderable BuildFrame() => Frame();

    private void Drain()
    {
        foreach (SessionEvent sessionEvent in _session.DrainEvents())
        {
            if (SessionScreenRenderer.Describe(sessionEvent, _playerTeam) is string line)
            {
                _messages.Add(line);
            }
        }

        if (_messages.Count > MessageLimit)
        {
            _messages.RemoveRange(0, _messages.Count - MessageLimit);
        }
    }

    private void HandleKey(ConsoleKeyInfo key)
    {
        if (_help?.IsOpen == true)
        {
            if (!_help.HandleKey(key))
            {
                _help.Close();
                _paused = _pausedBeforeHelp;
            }

            return;
        }

        if (_menu.IsOpen && HandleMenuKey(key))
        {
            return;
        }

        bool empty = _buffer.Length == 0;
        switch (key.Key)
        {
            case ConsoleKey.Enter when string.IsNullOrWhiteSpace(_buffer.ToString()):
                _buffer.Clear();
                _menu.Open();
                return;
            case ConsoleKey.Enter:
                string line = _buffer.ToString();
                _buffer.Clear();
                Submit(line);
                return;
            case ConsoleKey.Backspace:
                if (_buffer.Length > 0)
                {
                    _buffer.Length--;
                }

                return;
            case ConsoleKey.Escape:
                _buffer.Clear();
                return;
            case ConsoleKey.F3:
                _camera = _camera == RaceCamera.Follow ? RaceCamera.Circuit : RaceCamera.Follow;
                return;
            case ConsoleKey.F6:
                _paused = !_paused;
                return;
            case ConsoleKey.Spacebar when empty:
                _paused = !_paused;
                return;
        }

        if (empty && key.KeyChar is '1' or '2' or '?' or '+' or '=' or '-')
        {
            Submit(key.KeyChar == '=' ? "+" : key.KeyChar.ToString());
            return;
        }

        if (empty && char.ToLowerInvariant(key.KeyChar) is 'y' or 'n')
        {
            Answer(char.ToLowerInvariant(key.KeyChar) == 'y');
            return;
        }

        if (!char.IsControl(key.KeyChar) && _buffer.Length < 60)
        {
            _buffer.Append(key.KeyChar);
        }
    }

    /// <summary>As in the race: a car key goes back to the first list, and typing closes the menu.</summary>
    private bool HandleMenuKey(ConsoleKeyInfo key)
    {
        if (_menu.Handle(key, OrderMenu.ForSession(_session.GetSnapshot(), SelectedCar)) is OrderMenuResult picked)
        {
            if (picked.Order is not null)
            {
                Submit(picked.Order);
            }

            return true;
        }

        if (key.KeyChar is '1' or '2')
        {
            _menu.Reset();
        }
        else if (!char.IsControl(key.KeyChar) && key.KeyChar is not (' ' or '?' or '+' or '=' or '-'))
        {
            _menu.Close();
        }

        return false;
    }

    /// <summary>Y or N to the question about giving up a good lap.</summary>
    private void Answer(bool yes)
    {
        TrackSessionSnapshot snapshot = _session.GetSnapshot();
        if (BoxQuestion(snapshot) is null)
        {
            _boxArmed = null;
            _feedback = "There is no question to answer.";
        }
        else if (yes)
        {
            // To the car that was asked about, whichever is selected now.
            string driver = snapshot.PlayerCars.First(car => car.CarNumber == _boxArmed!.Value.Car).DriverName;
            _boxArmed = null;
            Give(new SessionAbortCommand(driver));
        }
        else
        {
            _boxArmed = null;
            _feedback = "Staying out on this lap.";
        }

        _feedbackTick = Volatile.Read(ref _ticks);
    }

    private void OpenHelp(string? topic)
    {
        if (_help is null)
        {
            _feedback = "HELP UNAVAILABLE: content/help.json was not found.";
            return;
        }

        if (!_help.IsOpen)
        {
            _pausedBeforeHelp = _paused;
            _helpOpens++;
        }

        _paused = true;
        _help.Open(topic);
    }
}
