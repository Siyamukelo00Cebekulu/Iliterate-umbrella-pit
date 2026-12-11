using PaddockMaster.Cli.RaceDisplay.Session;

namespace PaddockMaster.Cli.RaceDisplay.Commands;

public sealed class PitWallCommandController
{
    private readonly IRaceSession _session;
    private readonly object _sync = new();
    private int _speedMultiplier = 1;
    private bool _isPaused;
    private string? _feedback;
    private PitCallCommand? _pendingPitCall;
    private int? _pendingPitLap;

    public PitWallCommandController(IRaceSession session)
    {
        _session = session;
    }

    public int SpeedMultiplier
    {
        get
        {
            lock (_sync)
            {
                return _speedMultiplier;
            }
        }
    }

    public bool IsPaused
    {
        get
        {
            lock (_sync)
            {
                return _isPaused;
            }
        }
    }

    public void TogglePause()
    {
        lock (_sync)
        {
            _isPaused = !_isPaused;
            _feedback = _isPaused ? "PAUSED · Space or `resume` to continue" : "RESUMED";
        }
    }

    public string? Feedback
    {
        get
        {
            lock (_sync)
            {
                return _feedback;
            }
        }
    }

    public string? PendingPitIndicator
    {
        get
        {
            lock (_sync)
            {
                string indicator = CommandFeedback.PendingPit(_pendingPitCall);
                return string.IsNullOrEmpty(indicator) ? null : indicator;
            }
        }
    }

    public CommandProcessingResult Process(string input)
    {
        CommandParseResult parsed = CommandParser.Parse(input);
        if (parsed.Command is not PitWallCommand command)
        {
            string feedback = CommandFeedback.Format(parsed);
            lock (_sync)
            {
                _feedback = feedback;
            }

            return new CommandProcessingResult(parsed, null, feedback);
        }

        RaceCommandSubmission submission;
        if (command is SetRaceSpeedCommand speed)
        {
            _ = RacePacer.GetTickInterval(speed.Multiplier);
            lock (_sync)
            {
                _speedMultiplier = speed.Multiplier;
            }

            submission = new RaceCommandSubmission(RaceCommandSubmissionStatus.Accepted);
        }
        else if (command is SetPausedCommand pause)
        {
            lock (_sync)
            {
                _isPaused = pause.Paused;
            }

            submission = new RaceCommandSubmission(RaceCommandSubmissionStatus.Accepted);
        }
        else
        {
            submission = _session.Submit(command);
        }

        string status = command is SetPausedCommand paused
            ? paused.Paused ? "PAUSED · Space or `resume` to continue" : "RESUMED"
            : CommandFeedback.Format(submission);
        lock (_sync)
        {
            _feedback = status;
            if (submission.Status is RaceCommandSubmissionStatus.Accepted or
                RaceCommandSubmissionStatus.Queued)
            {
                if (command is PitCallCommand pitCall)
                {
                    _pendingPitCall = pitCall;
                    _pendingPitLap =
                        submission.AppliesOnLap ?? submission.AppliesAtTick;
                }
                else if (command is CancelPitCallCommand)
                {
                    _pendingPitCall = null;
                    _pendingPitLap = null;
                }
            }
        }

        return new CommandProcessingResult(parsed, submission, status);
    }

    public void SetInitialSpeed(int speedMultiplier)
    {
        _ = RacePacer.GetTickInterval(speedMultiplier);
        lock (_sync)
        {
            _speedMultiplier = speedMultiplier;
        }
    }

    public void UpdateCurrentLap(int currentLap)
    {
        lock (_sync)
        {
            if (_pendingPitLap is int applyAtTick &&
                currentLap >= applyAtTick)
            {
                _pendingPitCall = null;
                _pendingPitLap = null;
            }
        }
    }
}

public sealed record CommandProcessingResult(
    CommandParseResult ParseResult,
    RaceCommandSubmission? Submission,
    string Feedback)
{
    public bool Succeeded =>
        ParseResult.Succeeded &&
        (Submission is null ||
         Submission.Status is RaceCommandSubmissionStatus.Accepted or
             RaceCommandSubmissionStatus.Queued);
}
