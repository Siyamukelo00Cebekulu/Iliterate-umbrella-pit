using PaddockMaster.Cli.Help;
using PaddockMaster.Cli.RaceDisplay.Iso;
using PaddockMaster.Cli.RaceDisplay.Pixels;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Cli.RaceDisplay.Tutorial;
using PaddockMaster.Cli.Screens;
using Spectre.Console;
using Spectre.Console.Rendering;
using System.Text;
using System.Threading.Channels;

namespace PaddockMaster.Cli.RaceDisplay;

public sealed class PitWallScreenHost
{
    private readonly IAnsiConsole _console;
    private readonly IRaceSession _raceSession;
    private readonly Guid _playerTeamId;
    private readonly PitWallScreenRenderer _renderer;
    private readonly RacePacer _pacer;
    private readonly IRaceKeyInput _keyInput;
    private readonly PitWallCommandController _commandController;
    private const int CommandHistoryLimit = 20;
    private const int AnimationFrameMs = 200;
    private readonly StringBuilder _commandBuffer = new();
    private readonly List<string> _commandHistory = new();
    private int _historyIndex;
    private RaceView? _lastView;
    private PitWallScreenFocus _focus = PitWallScreenFocus.Map;
    private RaceCamera _camera = RaceCamera.Circuit;
    private readonly HelpOverlay? _help;
    private bool _pausedBeforeHelp;
    private readonly bool _tint;
    private readonly Func<TimeSpan, CancellationToken, Task> _frameDelay;
    private readonly RaceTutorial? _tutorial;
    private readonly Theme _theme;
    private int _ticks;
    private int _paceChanges;
    private int _pitCalls;
    private int _secondCarCalls;
    private int _speedOrders;
    private int _helpOpens;
    private int _menuOpens;
    private readonly OrderMenu _menu = new();

    public PitWallScreenHost(
        IAnsiConsole console,
        IRaceSession raceSession,
        Guid playerTeamId,
        Theme theme,
        RacePacer? pacer = null,
        IRaceKeyInput? keyInput = null,
        HelpContent? help = null,
        Func<TimeSpan, CancellationToken, Task>? frameDelay = null,
        RaceTutorial? tutorial = null)
    {
        _frameDelay = frameDelay ?? Task.Delay;
        _tutorial = tutorial;
        _theme = theme;
        _console = console;
        _raceSession = raceSession;
        _playerTeamId = playerTeamId;
        _renderer = new PitWallScreenRenderer(theme);
        _tint = !theme.NoColor;
        _pacer = pacer ?? new RacePacer();
        _keyInput = keyInput ?? new ConsoleInputPump(theme.Pixels);
        _commandController = new PitWallCommandController(raceSession);
        help ??= TryLoadDefaultHelp();
        _help = help is null ? null : new HelpOverlay(help, theme);
    }

    public bool IsHelpOpen => _help?.IsOpen == true;

    public HelpTopic? HelpTopic => _help?.Topic;

    public RaceTutorial? Tutorial => _tutorial;

    /// <summary>
    /// Whether the chequered flag stays on screen until a key once the race
    /// is over. On for a player at the keyboard; off when keys are scripted.
    /// </summary>
    public bool WaitAtFlag { get; init; } = !Console.IsInputRedirected;

    public void RenderOnce(int speedMultiplier = 1)
    {
        IRenderable renderable = BuildCurrentFrame(speedMultiplier);
        _console.Live(renderable).Start(context => context.Refresh());
    }

    public CommandProcessingResult SubmitCommand(string input)
    {
        CommandProcessingResult result = _commandController.Process(input);
        if (result.ParseResult.Command is ShowHelpCommand help)
        {
            OpenHelp(help.Topic);
        }

        CountOrder(result);
        return result;
    }

    /// <summary>Keeps the counts the tutorial judges its steps on.</summary>
    private void CountOrder(CommandProcessingResult result)
    {
        if (result.Succeeded)
        {
            // An answer to the engineer counts as the order it gave.
            switch (result.Submission?.Order ?? result.ParseResult.Command)
            {
                case SetPaceCommand:
                    Interlocked.Increment(ref _paceChanges);
                    break;
                case PitCallCommand pit:
                    Interlocked.Increment(ref _pitCalls);
                    if ((pit.CarNumber ?? _commandController.SelectedCar) == 2)
                    {
                        Interlocked.Increment(ref _secondCarCalls);
                    }

                    break;
                case SetRaceSpeedCommand:
                    Interlocked.Increment(ref _speedOrders);
                    break;
            }
        }
    }

    public PitWallScreenFocus Focus => _focus;

    /// <summary>Where the race view is seen from.</summary>
    public RaceCamera Camera => _camera;

    private bool IsFollowing => _camera == RaceCamera.Follow && _focus == PitWallScreenFocus.Map &&
        _commandController.SpeedMultiplier <= IsoRaceMap.FollowTopSpeed;

    public bool IsPaused => _commandController.IsPaused;

    public int SelectedCar => _commandController.SelectedCar;

    /// <summary>The player typed `quit` twice; the caller retires the cars.</summary>
    public bool QuitRequested => _commandController.QuitRequested;

    public bool HandleFocusHotkey(ConsoleKeyInfo key)
    {
        RaceHotkeyAction action = HotkeyMap.Map(key);
        if (action == RaceHotkeyAction.SwitchCamera)
        {
            // The camera belongs to the race view, so asking for it goes there.
            _camera = _focus == PitWallScreenFocus.Map && _camera == RaceCamera.Follow ? RaceCamera.Circuit : RaceCamera.Follow;
            _focus = PitWallScreenFocus.Map;
            return true;
        }

        PitWallScreenFocus? focus = action switch
        {
            RaceHotkeyAction.FocusMap => PitWallScreenFocus.Map,
            RaceHotkeyAction.FocusPitWall => PitWallScreenFocus.PitWall,
            RaceHotkeyAction.SwitchFocus => GetNextFocus(),
            _ => null
        };
        if (focus is null)
        {
            return false;
        }

        _focus = focus.Value;
        return true;
    }

    public Task RunAsync(
        int speedMultiplier = 1,
        CancellationToken cancellationToken = default)
    {
        _ = RacePacer.GetTickInterval(speedMultiplier);
        _commandController.SetInitialSpeed(speedMultiplier);
        StepTutorial();
        IRenderable initialFrame = BuildCurrentFrame(_commandController.SpeedMultiplier);
        return _console.Live(initialFrame).StartAsync(async context =>
        {
            // Show the grid at once instead of after the first key or race tick.
            context.Refresh();
            using var runCancellation =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Channel<ConsoleKeyInfo> input = Channel.CreateUnbounded<ConsoleKeyInfo>();
            Task inputTask = _keyInput.ReadKeysAsync(
                input.Writer,
                runCancellation.Token);
            int refreshRequested = 0;
            (int Width, int Height) size = (_console.Profile.Width, _console.Profile.Height);
            long lastAnimationFrame = 0;
            Task raceTask = _pacer.RunAsync(
                _raceSession,
                () => _commandController.SpeedMultiplier,
                () =>
                {
                    _raceSession.DrainEvents();
                    Interlocked.Increment(ref _ticks);
                    Interlocked.Exchange(ref refreshRequested, 1);
                },
                runCancellation.Token,
                () => _commandController.IsPaused ||
                    _tutorial?.HoldsAt(Volatile.Read(ref _ticks)) == true);

            try
            {
                while (!_raceSession.IsFinished)
                {
                    if (_commandController.QuitRequested)
                    {
                        return;
                    }

                    bool refresh = Interlocked.Exchange(ref refreshRequested, 0) != 0;
                    // Cars on the map and the telemetry move between ticks, a few times a second.
                    if (!_commandController.IsPaused &&
                        Environment.TickCount64 - lastAnimationFrame >= IsoRaceMap.Pace(_theme, IsFollowing, AnimationFrameMs).FrameMs)
                    {
                        lastAnimationFrame = Environment.TickCount64;
                        refresh = true;
                    }

                    while (input.Reader.TryRead(out ConsoleKeyInfo key))
                    {
                        HandleInput(key);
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

                    if (_commandController.QuitRequested)
                    {
                        return;
                    }

                    if (refresh)
                    {
                        context.UpdateTarget(BuildCurrentFrame(
                            _commandController.SpeedMultiplier));
                    }

                    if (raceTask.IsCompleted)
                    {
                        await raceTask.ConfigureAwait(false);
                        if (!_raceSession.IsFinished)
                        {
                            throw new InvalidOperationException(
                                "The race pacer stopped before the race finished.");
                        }

                        break;
                    }

                    await _frameDelay(
                        TimeSpan.FromMilliseconds(IsoRaceMap.Pace(_theme, IsFollowing, AnimationFrameMs).RestMs),
                        runCancellation.Token).ConfigureAwait(false);
                }

                await raceTask.ConfigureAwait(false);
                _raceSession.DrainEvents();
                // The last laps can run between two frames: let the tutorial
                // see them, so a step the race finished is closed.
                StepTutorial();
                context.UpdateTarget(BuildCurrentFrame(
                    _commandController.SpeedMultiplier));
                if (WaitAtFlag)
                {
                    // Leave the classification up until a fresh key, so the
                    // finish is seen here and not first on the results page.
                    while (input.Reader.TryRead(out _))
                    {
                    }

                    while (!input.Reader.TryRead(out _) && !input.Reader.Completion.IsCompleted)
                    {
                        await _frameDelay(
                            TimeSpan.FromMilliseconds(50),
                            runCancellation.Token).ConfigureAwait(false);
                    }
                }
            }
            finally
            {
                runCancellation.Cancel();
                try
                {
                    await inputTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (
                    runCancellation.IsCancellationRequested)
                {
                }

                if (!raceTask.IsCompleted)
                {
                    try
                    {
                        await raceTask.ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (
                        runCancellation.IsCancellationRequested)
                    {
                    }
                }
            }
        });
    }

    public async Task RunUntilInterruptedAsync(int speedMultiplier = 1)
    {
        if (_theme.Pixels is PixelScreen pixels)
        {
            PixelConsole.Ask(pixels);
        }

        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };
        Console.CancelKeyPress += cancelHandler;
        try
        {
            await RunAsync(speedMultiplier, cancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }

    private static readonly DecisionView QuitQuestion = new(
        "RACE",
        "QUIT? Both cars retire (DNF).",
        new[] { "Leave the race", "Stay" });

    private IRenderable BuildCurrentFrame(int speedMultiplier)
    {
        int selectedCar = _commandController.SelectedCar;
        RaceView currentView = _raceSession.GetView(_playerTeamId, selectedCar);
        _commandController.UpdateCurrentLap(currentView.CurrentLap);
        _commandController.ExpireFeedback(Volatile.Read(ref _ticks));
        if (currentView.Phase != RaceSessionPhase.Finished)
        {
            _commandController.SlowForFinalLap(currentView.CurrentLap, currentView.TotalLaps);
        }

        RaceView view = currentView with
        {
            // The question before quitting is in the decision bar, not on the order line.
            CommandStatus = _commandController.IsQuitArmed ? null : _commandController.Feedback,
            Decision = _commandController.IsQuitArmed ? QuitQuestion : null,
            PendingPitCall = _commandController.PendingPitIndicator,
            CommandInput = _commandBuffer.ToString(),
            IsPaused = _commandController.IsPaused,
            SelectedCar = selectedCar,
            SectorFraction = _pacer.SectorProgress,
            Camera = _camera
        };
        view = view with { Menu = _menu.View(MenuFor(view)) };
        _lastView = view;
        if (_help?.IsOpen == true)
        {
            return new AmberTint(
                _help.Build(_console.Profile.Width, _console.Profile.Height, "RACE PAUSED"),
                _tint);
        }

        TutorialStep? step = _tutorial?.Card;
        // The card keeps its rows between steps, so the screen above it never changes size.
        bool more = _tutorial is { IsFinished: false } && view.Phase != RaceSessionPhase.Finished;
        if ((step is not null || more) && PitWallLayoutSelector.Fits(_console.Profile.Width, _console.Profile.Height))
        {
            var screen = new Layout("Tutorial").SplitRows(
                new Layout("Wall"),
                new Layout("Card").Size(TutorialCard.Height));
            screen["Wall"].Update(_renderer.Build(
                view,
                _console.Profile.Width,
                _console.Profile.Height,
                speedMultiplier,
                _focus,
                TutorialCard.Height));
            screen["Card"].Update(step is null
                ? TutorialCard.BuildBetween(_theme, _tutorial!.StepNumber, _tutorial.Steps.Count, _console.Profile.Width)
                : TutorialCard.Build(
                    _theme,
                    step,
                    _tutorial!.StepNumber,
                    _tutorial.Steps.Count,
                    _commandController.IsPaused,
                    _console.Profile.Width));
            return new AmberTint(screen, _tint);
        }

        return new AmberTint(
            _renderer.Build(
                view,
                _console.Profile.Width,
                _console.Profile.Height,
                speedMultiplier,
                _focus),
            _tint);
    }

    /// <summary>
    /// Lets the tutorial show its next step or close the current one, pausing
    /// or resuming the race as it asks. Returns true when the card changed.
    /// </summary>
    private bool StepTutorial()
    {
        if (_tutorial is null || _tutorial.IsFinished)
        {
            return false;
        }

        TutorialStep? before = _tutorial.Current;
        TutorialRequest request = _tutorial.Update(new TutorialSignals(
            Volatile.Read(ref _ticks),
            _commandController.IsPaused,
            _commandController.SelectedCar,
            _focus,
            _help?.IsOpen == true,
            _commandController.SpeedMultiplier,
            Volatile.Read(ref _paceChanges),
            Volatile.Read(ref _pitCalls),
            Volatile.Read(ref _helpOpens),
            Volatile.Read(ref _speedOrders),
            Volatile.Read(ref _secondCarCalls),
            OpenPitCar: _commandController.CarWithOpenPitCall(Volatile.Read(ref _ticks)),
            StopCallCar: CarAskedToStop(_lastView),
            RaceDone: _lastView is { TotalLaps: > 0 } view ? view.CurrentLap / (double)view.TotalLaps : 0,
            RetiredCars: RetiredCars(_lastView),
            MenuOpens: Volatile.Read(ref _menuOpens)));
        if (request == TutorialRequest.Pause)
        {
            _commandController.SetPaused(true);
        }
        else if (request == TutorialRequest.Resume)
        {
            _commandController.SetPaused(false);
        }

        return !ReferenceEquals(before, _tutorial.Current);
    }

    /// <summary>The car the engineer is asking to bring in, if any.</summary>
    private static int? CarAskedToStop(RaceView? view) =>
        view is not null && PitWallScreenRenderer.PendingCall(view) is { AsksForStop: true } call
            ? view.OwnCars?.FirstOrDefault(car => car.DriverName == call.Recipient)?.CarNumber
            : null;

    private static int[] RetiredCars(RaceView? view) => view?.OwnCars?
        .Where(car => view.TimingRows?.Any(row => row.DriverName == car.DriverName && row.PitStatus == "Retired") == true)
        .Select(car => car.CarNumber ?? 0)
        .ToArray() ?? Array.Empty<int>();

    private void HandleInput(ConsoleKeyInfo key)
    {
        if (_help?.IsOpen == true)
        {
            if (!_help.HandleKey(key))
            {
                CloseHelp();
            }

            return;
        }

        if (_menu.IsOpen && HandleMenuKey(key))
        {
            return;
        }

        switch (key.Key)
        {
            case ConsoleKey.Enter when string.IsNullOrWhiteSpace(_commandBuffer.ToString()):
                _commandBuffer.Clear();
                _menu.Open();
                Interlocked.Increment(ref _menuOpens);
                return;
            case ConsoleKey.Enter:
                SubmitBuffer();
                return;
            case ConsoleKey.Backspace:
                if (_commandBuffer.Length > 0)
                {
                    _commandBuffer.Length--;
                }

                return;
            case ConsoleKey.Escape:
                _commandBuffer.Clear();
                _historyIndex = _commandHistory.Count;
                return;
            case ConsoleKey.UpArrow:
                RecallHistory(-1);
                return;
            case ConsoleKey.DownArrow:
                RecallHistory(1);
                return;
        }

        if (HandleFocusHotkey(key))
        {
            return;
        }

        RaceHotkeyAction action = HotkeyMap.Map(key);
        bool lineIsEmpty = _commandBuffer.Length == 0;
        if (action == RaceHotkeyAction.TogglePause &&
            (lineIsEmpty || !HotkeyMap.IsLineStartOnly(key)))
        {
            _commandController.TogglePause();
            return;
        }

        if (action == RaceHotkeyAction.ShowHelp && lineIsEmpty)
        {
            OpenHelp(null);
            return;
        }

        if (lineIsEmpty && HandleLineStartKey(action))
        {
            return;
        }

        if (!char.IsControl(key.KeyChar) && _commandBuffer.Length < 200)
        {
            _commandBuffer.Append(key.KeyChar);
        }
    }

    private Func<int, OrderMenuLevel> MenuFor(RaceView view)
    {
        int car = _commandController.SelectedCar;
        // A stop from the race plan never went through the command line, but can be cancelled too.
        bool stopPending = _commandController.HasPitCall(car) ||
            view.OwnCars?.Any(own => own.CarNumber == car && own.StopPending) == true;
        return OrderMenu.ForRace(view, car, stopPending);
    }

    /// <summary>
    /// A key while the order menu is open. Picking a car goes back to the first
    /// list, and starting to type closes the menu; both then act as usual.
    /// </summary>
    private bool HandleMenuKey(ConsoleKeyInfo key)
    {
        if (_lastView is not null && _menu.Handle(key, MenuFor(_lastView)) is OrderMenuResult picked)
        {
            if (picked.Order is not null)
            {
                SubmitLine(picked.Order);
            }
            else if (picked.Note is not null)
            {
                _commandController.SetFeedback(picked.Note);
            }

            return true;
        }

        if (HotkeyMap.Map(key) is RaceHotkeyAction.SelectCarOne or RaceHotkeyAction.SelectCarTwo)
        {
            _menu.Reset();
        }
        else if (!char.IsControl(key.KeyChar) &&
            HotkeyMap.Map(key) is RaceHotkeyAction.Unknown or RaceHotkeyAction.AnswerYes or RaceHotkeyAction.AnswerNo)
        {
            _menu.Close();
        }

        return false;
    }

    private bool HandleLineStartKey(RaceHotkeyAction action)
    {
        int availableCars = _lastView?.OwnCars?.Count ?? 0;
        switch (action)
        {
            case RaceHotkeyAction.SelectCarOne:
                _commandController.SelectCar(1, availableCars);
                return true;
            case RaceHotkeyAction.SelectCarTwo:
                _commandController.SelectCar(2, availableCars);
                return true;
            case RaceHotkeyAction.AnswerYes:
            case RaceHotkeyAction.AnswerNo:
                CountOrder(_commandController.Answer(action == RaceHotkeyAction.AnswerYes));
                return true;
            case RaceHotkeyAction.IncreasePace:
            case RaceHotkeyAction.DecreasePace:
                if (_commandController.StepPace(
                    action == RaceHotkeyAction.IncreasePace ? 1 : -1,
                    SelectedCarView()?.PaceMode).Succeeded)
                {
                    Interlocked.Increment(ref _paceChanges);
                }

                return true;
            default:
                return false;
        }
    }

    private OwnCarView? SelectedCarView()
    {
        IReadOnlyList<OwnCarView>? cars = _lastView?.OwnCars;
        if (cars is null || cars.Count == 0)
        {
            return null;
        }

        int selected = _commandController.SelectedCar;
        return cars.FirstOrDefault(car => car.CarNumber == selected) ??
            (selected <= cars.Count ? cars[selected - 1] : null);
    }

    private void SubmitBuffer()
    {
        string input = _commandBuffer.ToString();
        _commandBuffer.Clear();
        SubmitLine(input);
    }

    /// <summary>Sends an order, typed or picked from the menu, and remembers it for the Up key.</summary>
    private void SubmitLine(string input)
    {
        SubmitCommand(input);
        if (!string.IsNullOrWhiteSpace(input) &&
            (_commandHistory.Count == 0 || _commandHistory[^1] != input))
        {
            _commandHistory.Add(input);
            if (_commandHistory.Count > CommandHistoryLimit)
            {
                _commandHistory.RemoveAt(0);
            }
        }

        _historyIndex = _commandHistory.Count;
    }

    private void RecallHistory(int direction)
    {
        if (_commandHistory.Count == 0)
        {
            return;
        }

        _historyIndex = Math.Clamp(_historyIndex + direction, 0, _commandHistory.Count);
        _commandBuffer.Clear();
        if (_historyIndex < _commandHistory.Count)
        {
            _commandBuffer.Append(_commandHistory[_historyIndex]);
        }
    }

    private void OpenHelp(string? topic)
    {
        if (_help is null)
        {
            _commandController.SetFeedback("HELP UNAVAILABLE: content/help.json was not found.");
            return;
        }

        if (!_help.IsOpen)
        {
            _pausedBeforeHelp = _commandController.IsPaused;
            Interlocked.Increment(ref _helpOpens);
        }

        _commandController.SetPaused(true);
        _help.Open(topic);
    }

    private void CloseHelp()
    {
        _help?.Close();
        _commandController.SetPaused(_pausedBeforeHelp);
    }

    private static HelpContent? TryLoadDefaultHelp()
    {
        try
        {
            return File.Exists(HelpContent.DefaultPath)
                ? HelpContent.Load(HelpContent.DefaultPath)
                : null;
        }
        catch (Exception exception) when (
            exception is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private PitWallScreenFocus GetNextFocus()
    {
        int nextFocus = ((int)_focus + 1) %
            Enum.GetValues<PitWallScreenFocus>().Length;
        return (PitWallScreenFocus)nextFocus;
    }
}
