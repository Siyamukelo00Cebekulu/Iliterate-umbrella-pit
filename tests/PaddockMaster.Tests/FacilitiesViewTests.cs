using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Tests;

/// <summary>The Facilities tab (design boards 37 to 39): the rules it shows, the picture and every window size.</summary>
public sealed class FacilitiesViewTests
{
    // ---- Rules -----------------------------------------------------------

    [Fact]
    public void TheSnapshotTellsWhatTheRulesDoAtEveryLevel()
    {
        Team team = CreateSeason().State.PlayerTeam!;
        CarPart[] parts = { CarPart.Gearbox, CarPart.Floor };
        for (int level = 1; level <= FacilityRules.TopLevel; level++)
        {
            foreach ((string name, CarPart part) in new[] { (FacilityRules.Factory, parts[0]), (FacilityRules.WindTunnel, parts[1]) })
            {
                Team first = With(team, name, 1);
                Team now = With(team, name, level);
                FacilityLevelSnapshot shown = View(now, name).Levels[level - 1];
                PartSpec spec = CarDevelopment.Spec(part, "v2a");

                Assert.Equal(level, shown.Level);
                Assert.Equal(Rating(now, name) - Rating(first, name), shown.RatingBonus);
                Assert.Equal(CarDevelopment.BuildRaces(first, spec) - CarDevelopment.BuildRaces(now, spec), shown.RacesSaved);
                Assert.Equal(CarDevelopment.SuccessChance(now, spec), Math.Min(95, CarDevelopment.SuccessChance(first, spec) + shown.DevSuccess));
                Assert.Equal(name == FacilityRules.Factory ? CarDevelopment.Slots(now) : null, shown.ProjectSlots);
            }
        }
    }

    [Fact]
    public void ThePricesAreWhatTheUpgradesTake()
    {
        GameSession session = CreateSeason();
        FacilitySnapshot start = Factory(session);
        int spent = 0;
        while (Factory(session).NextUpgradeCost is > 0 and int cost && session.State.PlayerTeam!.Budget >= cost)
        {
            FacilitySnapshot before = Factory(session);
            int balance = session.State.PlayerTeam.Budget;
            Assert.Equal(cost, before.Levels[before.Level].Cost);
            Run(session, new UpgradeFacilityCommand(FacilityRules.Factory));
            Assert.Equal(cost, balance - session.State.PlayerTeam!.Budget);
            spent += cost;
            Assert.Equal(start.CostToTop - spent, Factory(session).CostToTop);
        }

        Assert.Equal(FacilityRules.TopLevel, Factory(session).Level);
        Assert.Equal((0, 0, 0), (Factory(session).NextUpgradeCost, Factory(session).CostToTop, Factory(session).NextCostInRaces));
    }

    [Fact]
    public void TheCostOfARaceIsWhatARaceTakes()
    {
        GameSession session = CreateSeason();
        int expected = session.GetSnapshot().Team!.RacingCost;
        // Drivers are paid at the flag, staff and race operations when the weekend is over.
        Run(session, new CompleteCurrentSeasonRaceCommand());
        Run(session, new AdvanceToNextSeasonEventCommand());

        string[] running = { "Staff", "Race operations", "Driver salary" };
        int taken = session.State.PlayerTeam!.Finances!.Transactions
            .Where(item => item.Kind == TransactionKind.Expense && running.Contains(item.Category))
            .Sum(item => item.Amount);
        Assert.Equal(taken, expected);
    }

    [Fact]
    public void EveryPartIsHelpedByOneFacilityAndShowsItsNextStep()
    {
        GameSession session = CreateSeason();
        Run(session, new StartPartProjectCommand(CarPart.PowerUnit, "v2a"));
        IReadOnlyList<FacilitySnapshot> facilities = session.GetSnapshot().Team!.Facilities;

        Assert.Equal(CarDevelopment.AllParts.Count, facilities.Sum(facility => facility.Parts.Count));
        FacilityPartSnapshot building = facilities[0].Parts.Single(part => part.Name == "Power unit");
        Assert.Equal(("v1", "v2a", 3), (building.Spec, building.BuildingSpec, building.BuildRacesLeft));
        FacilityPartSnapshot floor = facilities[1].Parts.Single(part => part.Name == "Floor");
        Assert.Null(floor.BuildingSpec);
        Assert.Equal(CarDevelopment.Spec(CarPart.Floor, "v2a").Cost, floor.NextVersionCost);
    }

    // ---- The picture -----------------------------------------------------

    [Theory]
    [InlineData(FacilityRules.Factory)]
    [InlineData(FacilityRules.WindTunnel)]
    public void ThePictureNamesEveryLevelAndChangesWithEachOne(string facility)
    {
        var pictures = new List<string>();
        for (int level = 1; level <= FacilityRules.TopLevel; level++)
        {
            IReadOnlyList<string> lines = FacilityPicture.Draw(facility, level, FacilityPicture.Width, FacilityPicture.Height, new Theme());
            Assert.Equal(FacilityPicture.Height, lines.Count);
            Assert.All(lines, line => Assert.Equal(FacilityPicture.Width, Visible(line)));
            string text = string.Join('\n', lines);
            Assert.All(Enumerable.Range(1, 5), number => Assert.Contains($"L{number}", text));
            // Green is the next level, so the last picture has none.
            Assert.Equal(level < FacilityRules.TopLevel, text.Contains("[green]"));
            pictures.Add(text);
        }

        Assert.Equal(FacilityRules.TopLevel, pictures.Distinct().Count());
    }

    [Theory]
    [InlineData(74, 23)]
    [InlineData(40, 13)]
    [InlineData(100, 12)]
    public void ASmallerPictureKeepsItsShapeAndDropsTheNames(int columns, int rows)
    {
        for (int level = 1; level <= FacilityRules.TopLevel; level++)
        {
            IReadOnlyList<string> lines = FacilityPicture.Draw(FacilityRules.Factory, level, columns, rows, new Theme());

            Assert.InRange(lines.Count, rows - 1, rows);
            int width = Visible(lines[0]);
            Assert.InRange(width, 1, columns);
            Assert.All(lines, line => Assert.Equal(width, Visible(line)));
            Assert.DoesNotContain("SHOP", string.Join('\n', lines));
        }
    }

    [Fact]
    public void WithoutUnicodeOrColourThePictureStillTellsTheLevelsApart()
    {
        string plain = string.Join('\n', FacilityPicture.Draw(
            FacilityRules.Factory, 2, FacilityPicture.Width, FacilityPicture.Height, new Theme(noColor: true, ascii: true)));

        Assert.All(plain, character => Assert.InRange(character, '\n', '~'));
        Assert.Contains("ooo", plain);
        Assert.Contains("###", plain);
        Assert.Contains("...", plain);
    }

    // ---- The screen ------------------------------------------------------

    [Fact]
    public void AWindowTheSizeOfTheBoardShowsAllOfIt()
    {
        TeamSnapshot team = CreateSeason().GetSnapshot().Team!;
        string text = Text(team, 0, 156, 43);

        Assert.All(
            new[]
            {
                "FACILITIES", "FACTORY NOW AND NEXT", "PARTS IT HELPS", "CAN YOU AFFORD IT", "FACTORY level 1 of 5",
                "Projects at once", "All to level 5", "3rd project slot", "builds -1 race", "THIRD BUILD BAY  L3",
                "Bright is built.", "✓ built", $"{CarPartsRenderer.Money(1_000_000)}  ENTER"
            },
            expected => Assert.Contains(expected, text));
        string tunnel = Text(team, 1, 156, 43);
        Assert.Contains("WIND TUNNEL level 1 of 5", tunnel);
        Assert.Contains("Parts it helps", tunnel);
        Assert.Contains("FLOW SCREENS  L2", tunnel);
        Assert.DoesNotContain("project slot", tunnel);
    }

    public static TheoryData<int, int> Sizes => new()
    {
        { 76, 17 }, { 76, 43 }, { 96, 24 }, { 100, 20 }, { 104, 24 }, { 122, 36 }, { 140, 30 }, { 155, 43 }, { 156, 24 }, { 156, 32 }, { 156, 42 }, { 156, 43 }, { 156, 53 }
    };

    [Theory]
    [MemberData(nameof(Sizes))]
    public void EveryLevelFitsEveryWindow(int width, int height)
    {
        Team team = CreateSeason().State.PlayerTeam!;
        TeamSnapshot snapshot = CreateSeason().GetSnapshot().Team!;
        foreach (Theme theme in new[] { new Theme(), new Theme(noColor: true, ascii: true) })
        {
            for (int level = 1; level <= FacilityRules.TopLevel; level++)
            {
                Team levelled = With(With(team, FacilityRules.Factory, level), FacilityRules.WindTunnel, level);
                foreach (int balance in new[] { 0, 1_200_000, 98_700_000 })
                {
                    TeamSnapshot shown = snapshot with
                    {
                        Budget = balance,
                        Facilities = levelled.Facilities.Select(facility => FacilityRules.View(levelled, facility)).ToArray()
                    };
                    for (int selected = 0; selected < 2; selected++)
                    {
                        IReadOnlyList<string> lines = new FacilitiesView(theme).Body(shown, selected, width, height);
                        Assert.InRange(lines.Count, 1, height);
                        Assert.All(lines, line => Assert.InRange(Visible(line), 0, width));
                        // Boxes side by side end on the same column on every line.
                        Assert.True(width < 100 || lines.Where(line => line.EndsWith('│') || line.EndsWith('|'))
                            .All(line => Visible(line) == width));
                        Assert.InRange(FacilitiesView.Advice(shown, selected)!.Length, 1, 76);
                    }
                }
            }
        }
    }

    [Fact]
    public void ALevelTheTeamCannotPayForSaysHowMuchIsMissing()
    {
        TeamSnapshot team = CreateSeason().GetSnapshot().Team! with { Budget = 600_000 };

        Assert.Equal(
            $"Factory level 2 costs {CarPartsRenderer.Money(1_000_000)}. You are {CarPartsRenderer.Money(400_000)} short.",
            FacilitiesView.Advice(team, 0));
        Assert.Contains("Still short", Text(team, 0, 156, 43));
        Assert.Contains(
            $"You keep {CarPartsRenderer.Money(2_000_000)}.",
            FacilitiesView.Advice(team with { Budget = 3_000_000 }, 0));
    }

    private static string Text(TeamSnapshot team, int selected, int width, int height) =>
        string.Join('\n', new FacilitiesView(new Theme()).Body(team, selected, width, height)
            .Select(line => string.IsNullOrWhiteSpace(line) ? line : Markup.Remove(line)));

    private static int Visible(string line) => string.IsNullOrWhiteSpace(line) ? line.Length : Markup.Remove(line).Length;

    private static Team With(Team team, string facility, int level) => team with
    {
        Facilities = team.Facilities.Select(item => item.Name == facility ? item with { Level = level } : item).ToArray()
    };

    private static FacilitySnapshot View(Team team, string name) =>
        FacilityRules.View(team, team.Facilities.Single(facility => facility.Name == name));

    private static int Rating(Team team, string facility)
    {
        ResolvedCarRatings ratings = new CarRatingResolver().Resolve(team);
        return (facility == FacilityRules.Factory ? ratings.Reliability : ratings.Aero).Modifiers.Sum(modifier => modifier.Value);
    }

    private static FacilitySnapshot Factory(GameSession session) => session.GetSnapshot().Team!.Facilities[0];

    private static void Run(GameSession session, GameCommand command)
    {
        CommandResult result = session.Execute(command);
        Assert.True(result.Succeeded, result.Error);
    }

    private static GameSession CreateSeason()
    {
        GameSession session = GameSession.Create(2026, new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 30).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray()));
        Run(session, new CreateTeamCommand("Northstar"));
        Run(session, new AdvancePhaseCommand(GamePhase.Management));
        Run(session, new StartSeasonCommand(8, 8));
        return session;
    }
}
