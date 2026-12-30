using PaddockMaster.Core;

namespace PaddockMaster.AcceptanceTests;

public sealed class SeasonEndTests
{
    private const string TeamName = "Last Round GP";

    /// <summary>Laps in the race played here, so that it reaches the flag in seconds.</summary>
    private const int Laps = 3;

    [Fact]
    public void TheLastRaceIsPlayedToTheFlagAndTheNextSeasonIsSetUp()
    {
        using var career = new CareerFolder();
        career.Slots.Save(TeamName, BeforeTheLastRound());

        using (var game = new GamePlayer(career.Saves, 120, 30))
        {
            game.PlayInASmallWindow();
            game.See("CONTINUE");
            game.Choose("CONTINUE");
            game.See("ROUND 10 OF 10");
            game.Choose("Sim practice");
            game.See("PRACTICE · ", "ESC back");
            game.Press(GamePlayer.Escape);
            game.See("Sim qualifying");
            game.Choose("Sim qualifying");
            game.See("QUALIFYING · ", "ESC back");
            game.Press(GamePlayer.Escape);
            game.See("START THE RACE");
            game.Choose("START THE RACE");
            game.Choose("8x"); // Three laps are too few for the race strategy screen.
            game.See("TIMING", "YOUR CARS");
            game.SeeWithin(TimeSpan.FromMinutes(3), "CHEQUERED FLAG");
            game.Press(GamePlayer.Enter);
            game.See("RACE SUMMARY");
            game.Press(GamePlayer.Escape);

            game.See("SEASON REVIEW");
            game.Choose("SEASON REVIEW");
            game.See("THE BOARD'S VERDICT");
            game.Press(GamePlayer.Escape);
            game.See("Next season");
            game.Choose("Next season");
            game.Choose("Set up season 2");
            game.See("Season 2 is set up and saved");
            game.Choose("Exit");
            game.See("CONTINUE");
            game.Choose("EXIT");
            game.SeeItClose();
        }

        GameState saved = career.Load(TeamName);
        Assert.Equal(2, saved.SeasonNumber);
        Season finished = Assert.Single(saved.CareerHistory!);
        Assert.All(finished.Calendar, round => Assert.True(round.RaceCompleted));
        Assert.Contains(finished.Calendar[^1].Results!, result => result.TeamName == TeamName);
        career.AssertNoCrash();
    }

    /// <summary>A career whose season has only its last weekend left.</summary>
    private static GameState BeforeTheLastRound()
    {
        GameSession session = GameSession.Create(2026, CareerFolder.Pools);
        void Do(GameCommand command)
        {
            CommandResult result = session.Execute(command);
            Assert.True(result.Succeeded, result.Error);
        }

        Do(new CreateTeamCommand(TeamName));
        Do(new AdvancePhaseCommand(GamePhase.Management));
        Do(new StartSeasonCommand(12, 20));
        for (int round = 1; round < session.State.Season!.Calendar.Count; round++)
        {
            Do(new CompleteCurrentSeasonRaceCommand());
            Do(new AdvanceToNextSeasonEventCommand());
        }

        Season season = session.State.Season;
        return session.State with
        {
            Season = season with
            {
                Calendar = season.Calendar.SkipLast(1).Append(season.Calendar[^1] with { LapCount = Laps }).ToArray()
            }
        };
    }
}
