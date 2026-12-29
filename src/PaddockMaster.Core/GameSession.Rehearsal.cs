namespace PaddockMaster.Core;

public sealed partial class GameSession
{
    /// <summary>
    /// A throwaway copy of this career for the tutorial weekend: the same team,
    /// car and drivers at a race weekend, so the player can try practice,
    /// qualifying and a race before any of it counts. The weekend gets its own
    /// seed, so the rehearsal never previews the real sessions. Nothing done in
    /// the copy reaches this career; the copy is never saved.
    /// </summary>
    /// <exception cref="InvalidOperationException">The career cannot reach a race weekend yet.</exception>
    public GameSession CreateRehearsal()
    {
        GameSession copy = Restore(State, _namePools);
        if (copy.State.Phase == GamePhase.TeamCreation)
        {
            Require(copy.Execute(new AdvancePhaseCommand(GamePhase.Management)));
        }

        if (copy.State.Season is null)
        {
            Require(copy.Execute(new StartSeasonCommand(8, 6)));
        }

        // The current round, or the next one once its race is run.
        Season season = copy.State.Season!;
        int last = season.Calendar.Count - 1;
        int index = Math.Min(season.CurrentEventIndex, last);
        if (season.Calendar[index].RaceCompleted)
        {
            index = Math.Min(index + 1, last);
        }

        SeasonEvent round = season.Calendar[index];
        SeasonEvent fresh = round with
        {
            // Half distance: the shortest race where a dry stop pays, so the
            // tutorial can teach one the engineer really asks for.
            LapCount = SeasonCalendar.Find(round.Name).LapsFor(RaceLength.Half),
            Length = RaceLength.Half,
            Seed = RehearsalSeed(round.Seed),
            RaceCompleted = false,
            Results = null,
            CommandHistory = null,
            Practice = null,
            Weekend = null,
            Report = null
        };
        SeasonEvent[] calendar = season.Calendar.ToArray();
        calendar[index] = fresh;
        GameState state = copy.State with
        {
            Phase = GamePhase.RaceWeekend,
            Season = season with
            {
                Calendar = calendar,
                CurrentEventIndex = index,
                Outcome = SeasonOutcome.InProgress
            }
        };
        return Restore(state, _namePools);
    }

    /// <summary>A different, fixed seed for a rehearsed weekend.</summary>
    internal static int RehearsalSeed(int seed) => unchecked(seed * 486187739 + 0x5EED);

    private static void Require(CommandResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(result.Error ?? "The tutorial weekend could not be set up.");
        }
    }
}
