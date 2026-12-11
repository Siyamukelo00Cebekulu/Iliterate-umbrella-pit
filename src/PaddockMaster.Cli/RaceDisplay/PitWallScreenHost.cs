using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Layouts;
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
    private readonly StringBuilder _commandBuffer = new();
    private PitWallScreenFocus _focus = PitWallScreenFocus.PitWall;

    public PitWallScreenHost(
        IAnsiConsole console,
        IRaceSession raceSession,
        Guid playerTeamId,
        Theme theme,
        RacePacer? pacer = null,
        IRaceKeyInput? keyInput = null)
    {
        _console = console;
        _raceSession = raceSession;
        _playerTeamId = playerTeamId;
        _renderer = new PitWallScreenRenderer(theme);
        _pacer = pacer ?? new RacePacer();
        _keyInput = keyInput ?? new ConsoleInputPump();
        _commandController = new PitWallCommandController(raceSession);
    }

    public void RenderOnce(int speedMultiplier = 1)
    {
        IRenderable renderable = BuildCurrentFrame(speedMultiplier);
        _console.Live(renderable).Start(context => context.Refresh());
    }

    public CommandProcessingResult SubmitCommand(string input)
    {
        return _commandController.Process(input);
    }

    public PitWallScreenFocus Focus => _focus;

    public bool IsPaused => _commandController.IsPaused;

    public bool HandleFocusHotkey(ConsoleKeyInfo key)
    {
        RaceHotkeyAction action = HotkeyMap.Map(key);
        PitWallScreenFocus? focus = action switch
        {
            RaceHotkeyAction.FocusPitWall => PitWallScreenFocus.PitWall,
            RaceHotkeyAction.FocusTiming => PitWallScreenFocus.Timing,
            RaceHotkeyAction.FocusTelemetry => PitWallScreenFocus.Telemetry,
            RaceHotkeyAction.FocusStrategy => PitWallScreenFocus.Strategy,
            RaceHotkeyAction.FocusWeather => PitWallScreenFocus.Weather,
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
        IRenderable initialFrame = BuildCurrentFrame(_commandController.SpeedMultiplier);
        return _console.Live(initialFrame).StartAsync(async context =>
        {
            using var runCancellation =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Channel<ConsoleKeyInfo> input = Channel.CreateUnbounded<ConsoleKeyInfo>();
            Task inputTask = _keyInput.ReadKeysAsync(
                input.Writer,
                runCancellation.Token);
            int refreshRequested = 0;
            Task raceTask = _pacer.RunAsync(
                _raceSession,
                () => _commandController.SpeedMultiplier,
                () =>
                {
                    _raceSession.DrainEvents();
                    Interlocked.Exchange(ref refreshRequested, 1);
                },
                runCancellation.Token,
                () => _commandController.IsPaused);

            try
            {
                while (!_raceSession.IsFinished)
                {
                    bool refresh = Interlocked.Exchange(ref refreshRequested, 0) != 0;
                    while (input.Reader.TryRead(out ConsoleKeyInfo key))
                    {
                        HandleInput(key);
                        refresh = true;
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

                    await Task.Delay(
                        TimeSpan.FromMilliseconds(50),
                        runCancellation.Token).ConfigureAwait(false);
                }

                await raceTask.ConfigureAwait(false);
                _raceSession.DrainEvents();
                context.UpdateTarget(BuildCurrentFrame(
                    _commandController.SpeedMultiplier));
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

    private IRenderable BuildCurrentFrame(int speedMultiplier)
    {
        RaceView currentView = _raceSession.GetView(_playerTeamId);
        _commandController.UpdateCurrentLap(currentView.CurrentLap);
        RaceView view = currentView with
        {
            CommandStatus = _commandController.Feedback,
            PendingPitCall = _commandController.PendingPitIndicator,
            CommandInput = _commandBuffer.ToString(),
            IsPaused = _commandController.IsPaused
        };
        return _renderer.Build(
            view,
            _console.Profile.Width,
            _console.Profile.Height,
            speedMultiplier,
            _focus);
    }

    private void HandleInput(ConsoleKeyInfo key)
    {
        if (key.Key == ConsoleKey.Enter)
        {
            _commandController.Process(_commandBuffer.ToString());
            _commandBuffer.Clear();
            return;
        }

        if (key.Key == ConsoleKey.Backspace)
        {
            if (_commandBuffer.Length > 0)
            {
                _commandBuffer.Length--;
            }

            return;
        }

        if (key.Key == ConsoleKey.Escape)
        {
            _commandBuffer.Clear();
            return;
        }

        if (HandleFocusHotkey(key))
        {
            return;
        }

        bool spaceOnEmptyLine = key.Key == ConsoleKey.Spacebar && _commandBuffer.Length == 0;
        if (spaceOnEmptyLine || HotkeyMap.Map(key) == RaceHotkeyAction.TogglePause)
        {
            _commandController.TogglePause();
            return;
        }

        if (!char.IsControl(key.KeyChar) && _commandBuffer.Length < 200)
        {
            _commandBuffer.Append(key.KeyChar);
        }
    }

    private PitWallScreenFocus GetNextFocus()
    {
        int nextFocus = ((int)_focus + 1) %
            Enum.GetValues<PitWallScreenFocus>().Length;
        return (PitWallScreenFocus)nextFocus;
    }
}
