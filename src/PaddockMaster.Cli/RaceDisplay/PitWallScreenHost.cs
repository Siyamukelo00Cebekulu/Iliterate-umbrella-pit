using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.RaceDisplay.Commands;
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
            speedMultiplier);
    }
}
