using PaddockMaster.Core;

namespace PaddockMaster.AcceptanceTests;

public sealed class NewCareerTests
{
    private const string TeamName = "Acceptance GP";

    [Fact]
    public void ANewCareerPlaysItsFirstWeekendAndIsThereAgainAfterQuitting()
    {
        using var career = new CareerFolder();

        // The smallest terminal the game supports.
        using (var game = new GamePlayer(career.Saves, 80, 24))
        {
            game.PlayInASmallWindow();
            game.See("START", "EXIT");
            game.Choose("START");
            game.See("NAME YOUR TEAM");
            game.Type(TeamName);
            // The start-up sequence plays by itself, then the tutorial is offered.
            game.See("WELCOME", "S skip");
            game.Press("S");
            game.See("TEAM HQ", "Tutorial skipped", "Inbox (2)");

            // Two emails wait; opening them reads them.
            game.Press("i");
            game.See("INBOX", $"Welcome to {TeamName}", "1 UNREAD");
            game.Press(GamePlayer.Down);
            game.See("ALL READ");
            game.Press(GamePlayer.Escape);
            game.See("TEAM HQ", "SET UP YOUR TEAM");

            game.Choose("SET UP YOUR TEAM");
            game.See("START SEASON");
            game.Choose("Rival teams");
            game.See("RIVAL TEAMS", "CONSTRUCTORS");
            game.Press(GamePlayer.Escape);
            game.Choose("START SEASON");
            game.See("Season 1 started");

            // Practice live, handed to the team part-way; qualifying simulated.
            game.Choose("PRACTICE");
            game.Choose("8x");
            game.See("YOUR CARS", "CAR 1 >");
            // The order menu opens on Enter; its last list ends the session.
            game.PickLast("Team runs both cars to the end");
            game.See("CHEQUERED FLAG");
            // Thick frames and arrows, not the question marks of an old code page.
            Assert.DoesNotContain("??", game.Screen);
            game.Press(GamePlayer.Enter);
            game.See("PRACTICE · ", "ESC back");
            game.Press(GamePlayer.Escape);
            game.See("QUALIFYING · ", "Sim qualifying");
            game.Choose("Sim qualifying");
            game.See("QUALIFYING · ", "ESC back");
            game.Press(GamePlayer.Escape);

            // Leaving a race retires both cars; the game asks twice.
            game.See("START THE RACE");
            game.Choose("START THE RACE");
            game.See("RACE STRATEGY", "Lock in and go to the grid");
            game.Press(GamePlayer.Enter);
            game.Choose("8x");
            game.See("TIMING", "YOUR CARS");
            game.PickLast("Leave the race");
            game.See("QUIT? Both cars retire");
            game.Press("y");
            game.See("RACE SUMMARY");
            game.Press(GamePlayer.Escape);
            game.See("NEXT ROUND");

            // The race saved itself; this change is not saved until the game asks.
            game.Choose("NEXT ROUND");
            game.See("ROUND 2 OF 10", "PRACTICE · ");
            game.Choose("Exit");
            game.See("Save and quit");
            game.Choose("Save and quit");
            game.See("CONTINUE");
            game.Choose("EXIT");
            game.SeeItClose();
        }

        GameState saved = career.Load(TeamName);
        SeasonEvent first = saved.Season!.Calendar[0];
        Assert.Equal(1, saved.Season.CurrentEventIndex);
        Assert.True(first.RaceCompleted);
        Assert.Equal(2, first.Results!.Count(result => result.TeamName == TeamName && result.Status == "Retired"));

        using (var game = new GamePlayer(career.Saves, 80, 24))
        {
            game.PlayInASmallWindow();
            game.See("CONTINUE");
            game.Choose("CONTINUE");
            game.See("TEAM HQ", TeamName, "ROUND 2 OF 10", "PRACTICE · ");
            game.Choose("Exit");
            game.See("CONTINUE");
            game.Choose("EXIT");
            game.SeeItClose();
        }

        career.AssertNoCrash();
    }
}
