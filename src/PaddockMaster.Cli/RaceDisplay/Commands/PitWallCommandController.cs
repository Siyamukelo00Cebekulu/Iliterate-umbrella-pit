using PaddockMaster.Cli.RaceDisplay.Session;

namespace PaddockMaster.Cli.RaceDisplay.Commands;

/// <summary>
/// Turns typed pit-wall input into session submissions. Holds the client-side
/// state of the pit wall: race speed, pause, the selected car, and pending pit
/// calls per car. Typed car commands never name a car; they are sent for the
/// car selected with 1 or 2.
/// </summary>
public sealed class PitWallCommandController
{
    private const string PausedFeedback = "PAUSED · Space or `resume` to continue";

    /// <summary>Sectors an answer stays on the command line: a lap, then it is old news.</summary>
    public const int FeedbackTicks = 3;

    /// <summary>The fastest the last lap runs, so the finish can be followed.</summary>
    public const int FinalLapSpeed = 2;
    private static readonly PitWallPaceMode[] PaceLadder =
    {
        PitWallPaceMode.Conserve,
        PitWallPaceMode.Standard,
        PitWallPaceMode.Push
    };

    private readonly IRaceSession _session;
    private readonly object _sync = new();
    private readonly SortedDictionary<int, (PitCallCommand Call, int? BoxLap, int? CommitTick)> _pendingPits = new();
    private int _speedMultiplier = 1;
    private bool _isPaused;
    private int _selectedCar = 1;
    private string? _feedback;
    private string? _shownFeedback;
    private int _shownSinceTick;
    private bool _quitArmed;
    private bool _quitRequested;
    private bool _finalLapSlowed;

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

    public int SelectedCar
    {
        get
        {
            lock (_sync)
            {
                return _selectedCar;
            }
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

    /// <summary>The player confirmed leaving the race.</summary>
    public bool QuitRequested
    {
        get
        {
            lock (_sync)
            {
                return _quitRequested;
            }
        }
    }

    public string? PendingPitIndicator
    {
        get
        {
            lock (_sync)
            {
                if (_pendingPits.Count == 0)
                {
                    return null;
                }

                return string.Join(
                    "  ",
                    _pendingPits.Select(pending =>
                        $"CAR {pending.Key} {CommandFeedback.PendingPit(pending.Value.Call)}"));
            }
        }
    }

    public void TogglePause()
    {
        lock (_sync)
        {
            _isPaused = !_isPaused;
            _feedback = _isPaused ? PausedFeedback : "RESUMED";
        }
    }

    public void SetFeedback(string feedback)
    {
        lock (_sync)
        {
            _feedback = feedback;
        }
    }

    /// <summary>Sets the pause state without changing the feedback line.</summary>
    public void SetPaused(bool paused)
    {
        lock (_sync)
        {
            _isPaused = paused;
        }
    }

    /// <summary>Selects car 1 or 2 if the player team has that many cars.</summary>
    public bool SelectCar(int carNumber, int availableCars)
    {
        lock (_sync)
        {
            if (carNumber < 1 || carNumber > Math.Max(1, availableCars))
            {
                _feedback = $"REJECTED: Car {carNumber} is not in this race.";
                return false;
            }

            _selectedCar = carNumber;
            _feedback = $"CAR {carNumber} SELECTED";
            return true;
        }
    }

    /// <summary>
    /// Moves the selected car one step along conserve, standard, push.
    /// <paramref name="currentPaceMode"/> is the car's pace as shown on screen.
    /// </summary>
    public CommandProcessingResult StepPace(int direction, string? currentPaceMode)
    {
        int current = Array.IndexOf(PaceLadder, ParsePaceMode(currentPaceMode));
        if (current < 0)
        {
            current = Array.IndexOf(PaceLadder, PitWallPaceMode.Standard);
        }

        int next = Math.Clamp(current + Math.Sign(direction), 0, PaceLadder.Length - 1);
        if (next == current)
        {
            string limit = $"Car {SelectedCar} is already on " +
                $"{PaceLadder[current].ToString().ToLowerInvariant()} pace.";
            lock (_sync)
            {
                _feedback = $"REJECTED: {limit}";
            }

            return new CommandProcessingResult(
                new CommandParseResult(null, limit, null),
                null,
                $"REJECTED: {limit}");
        }

        var command = new SetPaceCommand(SelectedCar, PaceLadder[next]);
        return Execute(new CommandParseResult(command, null, null), command);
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

        return Execute(parsed, WithSelectedCar(command));
    }

    /// <summary>
    /// Yes or no from the player: to leaving the race while that is being
    /// asked, otherwise to the engineer, for whichever car the question is about.
    /// </summary>
    public CommandProcessingResult Answer(bool yes)
    {
        lock (_sync)
        {
            if (_quitArmed && !yes)
            {
                _quitArmed = false;
                _feedback = "STAYING IN THE RACE";
                return new CommandProcessingResult(new CommandParseResult(null, null, null), null, _feedback);
            }
        }

        PitWallCommand command = IsQuitArmed ? new QuitRaceCommand() : new AnswerRadioCommand(SelectedCar, yes);
        return Execute(new CommandParseResult(command, null, null), command);
    }

    /// <summary>True while the player is being asked whether to leave the race.</summary>
    public bool IsQuitArmed
    {
        get
        {
            lock (_sync)
            {
                return _quitArmed;
            }
        }
    }

    /// <summary>True while a pit call for the car is waiting to be served.</summary>
    public bool HasPitCall(int carNumber)
    {
        lock (_sync)
        {
            return _pendingPits.ContainsKey(carNumber);
        }
    }

    public void SetInitialSpeed(int speedMultiplier)
    {
        _ = RacePacer.GetTickInterval(speedMultiplier);
        lock (_sync)
        {
            _speedMultiplier = speedMultiplier;
        }
    }

    /// <summary>Clears pit calls whose box lap has been completed.</summary>
    public void UpdateCurrentLap(int currentLap)
    {
        lock (_sync)
        {
            foreach (int car in _pendingPits
                .Where(pending => pending.Value.BoxLap is int lap && currentLap >= lap)
                .Select(pending => pending.Key)
                .ToArray())
            {
                _pendingPits.Remove(car);
            }
        }
    }

    /// <summary>
    /// Clears an answer that has been up for <see cref="FeedbackTicks"/>
    /// sectors, so an order from laps ago never reads as the latest. The
    /// question before quitting stays until it is answered.
    /// </summary>
    public void ExpireFeedback(int tick)
    {
        lock (_sync)
        {
            if (!ReferenceEquals(_feedback, _shownFeedback))
            {
                _shownFeedback = _feedback;
                _shownSinceTick = tick;
            }
            else if (_feedback is not null && !_quitArmed && !_isPaused && tick - _shownSinceTick >= FeedbackTicks)
            {
                _feedback = null;
                _shownFeedback = null;
            }
        }
    }

    /// <summary>The car whose pit call can still be cancelled at <paramref name="tick"/>, if any.</summary>
    public int? CarWithOpenPitCall(int tick)
    {
        lock (_sync)
        {
            return _pendingPits
                .Where(pending => pending.Value.CommitTick is int commit && commit > tick)
                .Select(pending => (int?)pending.Key)
                .FirstOrDefault();
        }
    }

    /// <summary>
    /// Once the leader starts the last lap, a race running faster than
    /// <see cref="FinalLapSpeed"/> drops to it, once, so the run to the flag
    /// can be watched rather than missed; `speed 8` hurries it again.
    /// <paramref name="completedLaps"/> is the laps the leader has finished.
    /// Returns true when it slowed the race.
    /// </summary>
    public bool SlowForFinalLap(int completedLaps, int totalLaps)
    {
        lock (_sync)
        {
            if (_finalLapSlowed || totalLaps < 1 || completedLaps != totalLaps - 1)
            {
                return false;
            }

            _finalLapSlowed = true;
            if (_speedMultiplier <= FinalLapSpeed)
            {
                return false;
            }

            _speedMultiplier = FinalLapSpeed;
            _feedback = $"LAST LAP · {FinalLapSpeed}x to watch the finish · `speed 8` hurries it";
            return true;
        }
    }

    private CommandProcessingResult Execute(CommandParseResult parsed, PitWallCommand command)
    {
        RaceCommandSubmission submission;
        string? status = null;
        bool armQuit = false;
        if (command is QuitRaceCommand)
        {
            lock (_sync)
            {
                if (_quitArmed)
                {
                    _quitRequested = true;
                    status = "LEAVING THE RACE · both cars retire";
                }
                else
                {
                    armQuit = true;
                    status = "QUIT? Both cars retire (DNF). Press Y to leave, N to stay.";
                }
            }

            submission = new RaceCommandSubmission(RaceCommandSubmissionStatus.Accepted);
        }
        else if (command is SetRaceSpeedCommand speed)
        {
            _ = RacePacer.GetTickInterval(speed.Multiplier);
            lock (_sync)
            {
                _speedMultiplier = speed.Multiplier;
            }

            submission = new RaceCommandSubmission(RaceCommandSubmissionStatus.Accepted);
        }
        else if (command is ShowHelpCommand)
        {
            submission = new RaceCommandSubmission(RaceCommandSubmissionStatus.Accepted);
            status = "HELP";
        }
        else if (command is SetPausedCommand pause)
        {
            lock (_sync)
            {
                _isPaused = pause.Paused;
            }

            submission = new RaceCommandSubmission(RaceCommandSubmissionStatus.Accepted);
            status = pause.Paused ? PausedFeedback : "RESUMED";
        }
        else
        {
            submission = _session.Submit(command);
        }

        status ??= CommandFeedback.Format(command, submission);
        // A radio reply can be a pit call too.
        PitWallCommand order = submission.Order ?? command;
        lock (_sync)
        {
            _quitArmed = armQuit;
            _feedback = status;
            if (submission.Status is RaceCommandSubmissionStatus.Accepted or
                RaceCommandSubmissionStatus.Queued)
            {
                if (order is PitCallCommand pitCall)
                {
                    _pendingPits[pitCall.CarNumber ?? _selectedCar] = (
                        pitCall,
                        submission.AppliesOnLap ?? submission.AppliesAtTick,
                        submission.AppliesAtTick);
                }
                else if (order is CancelPitCallCommand cancel)
                {
                    _pendingPits.Remove(cancel.CarNumber ?? _selectedCar);
                }
            }
        }

        return new CommandProcessingResult(parsed, submission, status);
    }

    private PitWallCommand WithSelectedCar(PitWallCommand command)
    {
        int car = SelectedCar;
        return command switch
        {
            PitCallCommand { CarNumber: null } pit => pit with { CarNumber = car },
            CancelPitCallCommand { CarNumber: null } cancel => cancel with { CarNumber = car },
            SetPaceCommand { CarNumber: null } pace => pace with { CarNumber = car },
            SetBatteryCommand { CarNumber: null } battery => battery with { CarNumber = car },
            SetFuelMixCommand { CarNumber: null } fuel => fuel with { CarNumber = car },
            BattleCommand { CarNumber: null } battle => battle with { CarNumber = car },
            ReplyToRadioCommand { CarNumber: null } reply => reply with { CarNumber = car },
            AnswerRadioCommand { CarNumber: null } answer => answer with { CarNumber = car },
            _ => command
        };
    }

    private static PitWallPaceMode? ParsePaceMode(string? paceMode)
    {
        return paceMode?.ToLowerInvariant() switch
        {
            "push" => PitWallPaceMode.Push,
            "neutral" or "standard" => PitWallPaceMode.Standard,
            "conserve" => PitWallPaceMode.Conserve,
            _ => null
        };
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
