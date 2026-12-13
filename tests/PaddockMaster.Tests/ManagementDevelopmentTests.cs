using PaddockMaster.Core;

namespace PaddockMaster.Tests;

public sealed class ManagementDevelopmentTests
{
    [Fact]
    public void ThePowertrainEngineerMovesThePowerAttributes()
    {
        Team team = CreateTeam();
        Team strong = team with
        {
            Staff = new[] { new Staff(Guid.NewGuid(), "Engineer", StaffRules.Powertrain, 90) }
        };
        Team weak = team with
        {
            Staff = new[] { new Staff(Guid.NewGuid(), "Engineer", StaffRules.Powertrain, 40) }
        };

        CarAttributes good = new CarRatingResolver().Resolve(strong).Attributes;
        CarAttributes poor = new CarRatingResolver().Resolve(weak).Attributes;

        // 90 is +3 on each powertrain attribute, 40 is -2.
        Assert.Equal(poor.EnginePower + 5, good.EnginePower);
        Assert.Equal(poor.EnergyRecovery + 5, good.EnergyRecovery);
        Assert.Equal(poor.Downforce, good.Downforce);
        Assert.Contains(new CarRatingResolver().Resolve(strong).Power.Modifiers, modifier => modifier.Source == "Staff");
    }

    [Fact]
    public void HeadOfStrategyFlowsIntoRaceEntry()
    {
        Team team = CreateTeam() with
        {
            Staff = new[] { new Staff(Guid.NewGuid(), "Strategist", StaffRules.HeadOfStrategy, 80) }
        };

        RaceEntry entry = PlayerRaceEntryBuilder.Build(team);

        Assert.Equal(80, entry.StrategyRating);
    }

    [Fact]
    public void FacilityUpgradeCostsMoneyAndImprovesRating()
    {
        GameSession session = CreateManagementSession();
        int originalAero = session.ExplainCarRatings().Aero.Value;

        CommandResult result = session.Execute(
            new UpgradeFacilityCommand("Wind Tunnel"));

        Assert.True(result.Succeeded);
        Assert.Equal(9_000_000, session.State.PlayerTeam!.Budget);
        Assert.Equal(2, session.State.PlayerTeam.Facilities
            .Single(facility => facility.Name == "Wind Tunnel").Level);
        Assert.Equal(originalAero + 2, session.ExplainCarRatings().Aero.Value);
        Assert.Contains(session.Events, gameEvent => gameEvent is FacilityUpgradedEvent);
    }

    [Fact]
    public void FacilityUpgradeRejectsUnknownOrUnaffordableFacility()
    {
        GameSession session = CreateManagementSession();
        Assert.False(session.Execute(
            new UpgradeFacilityCommand("Unknown")).Succeeded);

        Team team = session.State.PlayerTeam! with
        {
            Budget = 0,
            Finances = new FinancialState(0, Array.Empty<FinancialTransaction>())
        };
        session = RestoreWithTeam(session, team);

        Assert.False(session.Execute(
            new UpgradeFacilityCommand("Factory")).Succeeded);
    }

    [Fact]
    public void DevelopmentProgressCompletesAndAddsAttributedCarUpgrade()
    {
        GameSession session = CreateManagementSession();
        int originalPower = session.ExplainCarRatings().Power.Value;

        Assert.True(session.Execute(
            new StartDevelopmentCommand(VehicleComponent.Engine)).Succeeded);
        Assert.Equal(9_250_000, session.State.PlayerTeam!.Budget);

        for (int attempt = 0; attempt < 5 &&
             session.State.PlayerTeam!.DevelopmentProject is not null; attempt++)
        {
            Assert.True(session.Execute(new AdvanceDevelopmentCommand()).Succeeded);
        }

        Assert.Null(session.State.PlayerTeam!.DevelopmentProject);
        Assert.Equal(originalPower + 2, session.ExplainCarRatings().Power.Value);
        Assert.Contains(
            session.ExplainCarRatings().Power.Modifiers,
            modifier => modifier.Source == "R&D: Engine development");
        Assert.Contains(session.Events, gameEvent => gameEvent is DevelopmentCompletedEvent);
    }

    [Fact]
    public void DevelopmentCannotStartWhenAnotherProjectIsActive()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(
            new StartDevelopmentCommand(VehicleComponent.Engine)).Succeeded);
        int balance = session.State.PlayerTeam!.Budget;

        CommandResult second = session.Execute(
            new StartDevelopmentCommand(VehicleComponent.Aerodynamics));

        Assert.False(second.Succeeded);
        Assert.Equal(balance, session.State.PlayerTeam.Budget);
    }

    [Fact]
    public void SnapshotShowsFacilityUpgradeCostAndDevelopmentProgress()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(
            new StartDevelopmentCommand(VehicleComponent.Aerodynamics)).Succeeded);
        Assert.True(session.Execute(new AdvanceDevelopmentCommand()).Succeeded);

        TeamSnapshot snapshot = session.GetSnapshot().Team!;

        Assert.All(snapshot.Facilities, facility => Assert.True(facility.NextUpgradeCost > 0));
        Assert.Equal("Aerodynamics", snapshot.DevelopmentProject!.Component);
        Assert.True(snapshot.DevelopmentProject.Progress > 0);
    }

    [Fact]
    public void DevelopmentProjectPersistsAcrossSaveAndLoad()
    {
        GameSession session = CreateManagementSession();
        Assert.True(session.Execute(
            new StartDevelopmentCommand(VehicleComponent.Reliability)).Succeeded);
        Assert.True(session.Execute(new AdvanceDevelopmentCommand()).Succeeded);
        string path = Path.Combine(
            Path.GetTempPath(),
            $"paddock-rd-{Guid.NewGuid():N}.json");

        try
        {
            GameStore.Save(path, session.State);
            var pools = new NamePools(
                Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
                Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
                Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
            GameSession restored = GameStore.Restore(path, pools);

            Assert.Equal(
                session.State.PlayerTeam!.DevelopmentProject,
                restored.State.PlayerTeam!.DevelopmentProject);
            Assert.Equal(
                session.State.PlayerTeam.ComponentUpgrades,
                restored.State.PlayerTeam.ComponentUpgrades);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static GameSession CreateManagementSession()
    {
        var pools = new NamePools(
            Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
            Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
            Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
        GameSession session = GameSession.Create(2026, pools);
        Assert.True(session.Execute(
            new CreateTeamCommand("Northstar")).Succeeded);
        Assert.True(session.Execute(
            new AdvancePhaseCommand(GamePhase.Management)).Succeeded);
        return session;
    }

    private static Team CreateTeam()
    {
        return new Team(
            Guid.NewGuid(),
            "Test Team",
            1_000_000,
            Array.Empty<Driver>(),
            Array.Empty<Staff>(),
            Car.FromLegacy(60, 60, 60),
            Array.Empty<Facility>());
    }

    private static GameSession RestoreWithTeam(GameSession session, Team team)
    {
        string path = Path.Combine(
            Path.GetTempPath(),
            $"paddock-management-{Guid.NewGuid():N}.json");
        try
        {
            GameStore.Save(path, session.State with { PlayerTeam = team });
            var pools = new NamePools(
                Enumerable.Range(1, 12).Select(index => $"Team {index}").ToArray(),
                Enumerable.Range(1, 20).Select(index => $"Driver {index}").ToArray(),
                Enumerable.Range(1, 4).Select(index => $"Staff {index}").ToArray());
            return GameStore.Restore(path, pools);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
