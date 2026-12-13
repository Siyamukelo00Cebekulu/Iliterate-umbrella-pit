using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Core;
using Spectre.Console.Testing;
using System.Threading.Channels;

namespace PaddockMaster.Tests.RaceDisplay;

/// <summary>
/// Plays a whole season race through the real race screen: real simulation,
/// real session, real host, scripted keys, and a fake clock in place of time.
/// </summary>
public sealed class FullRaceTests
{
    private const string Team = "Northstar";

    [Fact]
    public async Task ScriptedSeasonRaceRunsToTheFlagAndIsRecorded()
    {
        PlayedRace played = await PlayScriptedRaceAsync();

        Assert.Equal(RaceStatus.Finished, played.Race.Status);
        Assert.Contains("CHEQUERED FLAG", played.Output);
        Assert.False(played.Host.IsPaused);
        Assert.False(played.Host.IsHelpOpen);

        // Car 2 was switched to push on the opening sector.
        Assert.Contains(played.CommandHistory, scheduled =>
            scheduled.Command is SetPaceModeCommand { PaceMode: PaceMode.Push } pace &&
            pace.DriverName == played.DriverNames[1]);

        // Car 1 was called in for softs and made exactly one stop.
        Assert.Contains(played.CommandHistory, scheduled =>
            scheduled.Command is PitCommand { Tyre: TyreCompound.Soft } pit &&
            pit.DriverName == played.DriverNames[0]);
        RaceCarSnapshot car1 = played.Race.GetSnapshot().Cars!
            .Single(car => car.DriverName == played.DriverNames[0]);
        Assert.Equal(1, car1.PitStops);
        Assert.Equal(TyreCompound.Soft, car1.Tyre);

        // Replaying the command history in Core records the same classification.
        CommandResult completed = played.Session.Execute(
            new CompleteCurrentSeasonRaceCommand(ScheduledCommands: played.CommandHistory));
        Assert.True(completed.Succeeded, completed.Error);
        SeasonRaceCompletedEvent recorded = completed.Events
            .OfType<SeasonRaceCompletedEvent>()
            .Single();
        Assert.Equal(played.Race.GetResults(), recorded.Results);
    }

    [Fact]
    public async Task TheSameScriptPlaysTheSameRace()
    {
        PlayedRace first = await PlayScriptedRaceAsync();
        PlayedRace second = await PlayScriptedRaceAsync();

        Assert.Equal(first.Race.GetResults(), second.Race.GetResults());
        Assert.Equal(
            first.CommandHistory.Select(command => (command.ApplyAtTick, command.Command)),
            second.CommandHistory.Select(command => (command.ApplyAtTick, command.Command)));
    }

    [Fact]
    public async Task QuittingMidRaceRetiresBothCarsAndTheResultIsRecorded()
    {
        PlayedRace played = await PlayScriptedRaceAsync(new Dictionary<int, string>
        {
            [4] = "quit\r",
            [5] = "quit\r"
        });

        Assert.True(played.Host.QuitRequested);
        Assert.NotEqual(RaceStatus.Finished, played.Race.Status);

        played.RaceSession.RetirePlayerCarsAndFinish();
        Assert.Equal(RaceStatus.Finished, played.Race.Status);
        CommandResult completed = played.Session.Execute(
            new CompleteCurrentSeasonRaceCommand(ScheduledCommands: played.RaceSession.CommandHistory));
        Assert.True(completed.Succeeded, completed.Error);
        IReadOnlyList<RaceResult> recorded = completed.Events
            .OfType<SeasonRaceCompletedEvent>()
            .Single()
            .Results;
        Assert.Equal(played.Race.GetResults(), recorded);
        Assert.All(
            recorded.Where(result => result.TeamName == Team),
            result => Assert.Equal("Retired", result.Status));
    }

    [Fact]
    public void EachCarUsesItsOwnDriversPace()
    {
        GameSession session = CreateSeasonSession();
        Team original = session.State.PlayerTeam!;
        Team team = original with
        {
            Drivers = new[]
            {
                original.Drivers[0] with { Pace = 61 },
                original.Drivers[1] with { Pace = 83 }
            }
        };
        IReadOnlyList<RaceEntry> grid = SeasonEngine.BuildGrid(
            team,
            session.State.League!,
            new SeededRandom(1),
            aiTeams: session.State.AiTeams);

        // Each car's race engineer adds their own bonus to that driver.
        for (int car = 1; car <= 2; car++)
        {
            Driver driver = team.Drivers[car - 1];
            Assert.Equal(
                driver.Pace + StaffRules.PaceBonus(team, car),
                grid.Single(entry => entry.DriverName == driver.Name).DriverPace);
        }
    }

    private static async Task<PlayedRace> PlayScriptedRaceAsync(
        IDictionary<int, string>? script = null)
    {
        GameSession session = CreateSeasonSession();
        Team team = session.State.PlayerTeam!;
        string[] drivers = team.Drivers.Take(2).Select(driver => driver.Name).ToArray();
        RaceSimulation race = session.CreateCurrentSeasonRaceSimulation();
        var raceSession = new RaceSimulationSession(race, team.Id, team.Name, drivers);

        var clock = new LockstepRaceClock(
            () => race.CurrentTick,
            () => raceSession.IsFinished,
            script ?? new Dictionary<int, string>
            {
                [0] = "2pace push\r",
                [7] = "pit 1 now soft\r",
                [12] = "?\u001b",
                [20] = "  "
            });
        var console = new TestConsole().Width(120).Height(40);
        var host = new PitWallScreenHost(
            console,
            raceSession,
            team.Id,
            new Theme(noColor: true),
            new RacePacer(clock.PacerDelay),
            clock,
            frameDelay: clock.HostDelay);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await host.RunAsync(8, timeout.Token);

        return new PlayedRace(
            session,
            race,
            raceSession,
            host,
            raceSession.CommandHistory.ToArray(),
            drivers,
            console.Output);
    }

    private static GameSession CreateSeasonSession()
    {
        var pools = new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
        GameSession session = GameSession.Create(2026, pools);
        Assert.True(session.Execute(new CreateTeamCommand(Team)).Succeeded);
        Assert.True(session.Execute(new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        Assert.True(session.Execute(new StartSeasonCommand(12, 20)).Succeeded);
        return session;
    }

    private sealed record PlayedRace(
        GameSession Session,
        RaceSimulation Race,
        RaceSimulationSession RaceSession,
        PitWallScreenHost Host,
        IReadOnlyList<ScheduledRaceCommand> CommandHistory,
        IReadOnlyList<string> DriverNames,
        string Output);

    /// <summary>
    /// A fake clock that makes the pacer and the screen take strict turns:
    /// one frame slice of race time, then one pass of the screen loop. Keys
    /// scripted for a sector tick are queued just before the screen's turn, so
    /// every run sees the same keys at the same race moment.
    /// </summary>
    private sealed class LockstepRaceClock : IRaceKeyInput
    {
        private readonly SemaphoreSlim _pacerTurn = new(0);
        private readonly SemaphoreSlim _hostTurn = new(0);
        private readonly Func<int> _currentTick;
        private readonly Func<bool> _finished;
        private readonly SortedDictionary<int, string> _script;
        private ChannelWriter<ConsoleKeyInfo>? _writer;
        private bool _pacerStarted;

        public LockstepRaceClock(
            Func<int> currentTick,
            Func<bool> finished,
            IDictionary<int, string> script)
        {
            _currentTick = currentTick;
            _finished = finished;
            _script = new SortedDictionary<int, string>(script);
        }

        public Task ReadKeysAsync(ChannelWriter<ConsoleKeyInfo> writer, CancellationToken cancellationToken)
        {
            _writer = writer;
            EnqueueDueKeys();
            return Task.Delay(Timeout.Infinite, cancellationToken);
        }

        public async Task PacerDelay(TimeSpan slice, CancellationToken cancellationToken)
        {
            if (_pacerStarted)
            {
                _hostTurn.Release();
            }

            _pacerStarted = true;
            await _pacerTurn.WaitAsync(cancellationToken);
        }

        public async Task HostDelay(TimeSpan frame, CancellationToken cancellationToken)
        {
            _pacerTurn.Release();
            while (!await _hostTurn.WaitAsync(TimeSpan.FromMilliseconds(20), cancellationToken))
            {
                if (_finished())
                {
                    return;
                }
            }

            EnqueueDueKeys();
        }

        private void EnqueueDueKeys()
        {
            int tick = _currentTick();
            foreach (int due in _script.Keys.Where(due => due <= tick).ToArray())
            {
                foreach (char character in _script[due])
                {
                    _writer!.TryWrite(ToKey(character));
                }

                _script.Remove(due);
            }
        }

        private static ConsoleKeyInfo ToKey(char character)
        {
            ConsoleKey key = character switch
            {
                '\r' => ConsoleKey.Enter,
                '\u001b' => ConsoleKey.Escape,
                ' ' => ConsoleKey.Spacebar,
                '?' => ConsoleKey.Oem2,
                >= '0' and <= '9' => ConsoleKey.D0 + (character - '0'),
                _ => (ConsoleKey)char.ToUpperInvariant(character)
            };
            return new ConsoleKeyInfo(character, key, false, false, false);
        }
    }
}
