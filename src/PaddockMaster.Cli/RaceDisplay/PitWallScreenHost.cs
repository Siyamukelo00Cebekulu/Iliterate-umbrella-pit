using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay;

public sealed class PitWallScreenHost
{
    private readonly IAnsiConsole _console;
    private readonly IRaceSession _raceSession;
    private readonly Guid _playerTeamId;
    private readonly PitWallScreenRenderer _renderer;
    private readonly RacePacer _pacer;
    private readonly PitWallCommandController _commandController;
    private PitWallScreenFocus _focus = PitWallScreenFocus.PitWall;

    public PitWallScreenHost(
        IAnsiConsole console,
        IRaceSession raceSession,
        Guid playerTeamId,
        Theme theme,
        RacePacer? pacer = null)
    {
        _console = console;
        _raceSession = raceSession;
        _playerTeamId = playerTeamId;
        _renderer = new PitWallScreenRenderer(theme);
        _pacer = pacer ?? new RacePacer();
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
            await _pacer.RunAsync(
                _raceSession,
                () => _commandController.SpeedMultiplier,
                () => context.UpdateTarget(
                    BuildCurrentFrame(_commandController.SpeedMultiplier)),
                cancellationToken);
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
        RaceView view = _raceSession.GetView(_playerTeamId) with
        {
            CommandStatus = _commandController.Feedback,
            PendingPitCall = _commandController.PendingPitIndicator
        };
        return _renderer.Build(
            view,
            _console.Profile.Width,
            _console.Profile.Height,
            speedMultiplier,
            _focus);
    }

    private PitWallScreenFocus GetNextFocus()
    {
        int nextFocus = ((int)_focus + 1) %
            Enum.GetValues<PitWallScreenFocus>().Length;
        return (PitWallScreenFocus)nextFocus;
    }
}
