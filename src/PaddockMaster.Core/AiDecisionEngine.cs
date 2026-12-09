namespace PaddockMaster.Core;

public static class AiDecisionEngine
{
    private const int MinimumReserve = 2_000_000;
    private const int RdAllocationCost = 500_000;
    private const int DevelopmentCost = 750_000;

    public static IReadOnlyList<GameCommand> Decide(
        Team team,
        IReadOnlyList<Driver> availableDrivers,
        int maximumContractRaces)
    {
        var commands = new List<GameCommand>();
        FinancialState finances = team.Finances ??
            new FinancialState(team.Budget, Array.Empty<FinancialTransaction>());
        var projectedContracts = (team.DriverContracts ??
                team.Drivers.Select(driver => new DriverContract(
                    driver.Id,
                    DriverContractRules.SuggestedSalaryPerRace(driver.Pace),
                    SeasonEngine.EventCount)).ToArray())
            .ToList();
        long projectedBalance = finances.Balance;

        if (maximumContractRaces > 0)
        {
            PlanDriverChanges(
                team,
                availableDrivers,
                maximumContractRaces,
                commands,
                projectedContracts,
                ref projectedBalance);
        }

        long uncommittedBalance = projectedBalance -
            projectedContracts.Sum(contract =>
                (long)contract.SalaryPerRace * contract.RacesRemaining);
        VehicleComponent weakestComponent = FindWeakestComponent(team);

        if (team.RdAllocation is null &&
            uncommittedBalance >= MinimumReserve + RdAllocationCost)
        {
            commands.Add(weakestComponent switch
            {
                VehicleComponent.Engine => new AllocateRdCommand(100, 0, 0),
                VehicleComponent.Aerodynamics => new AllocateRdCommand(0, 100, 0),
                _ => new AllocateRdCommand(0, 0, 100)
            });
            uncommittedBalance -= RdAllocationCost;
        }

        if (team.DevelopmentProject is not null)
        {
            commands.Add(new AdvanceDevelopmentCommand());
        }
        else if (uncommittedBalance >= MinimumReserve + DevelopmentCost)
        {
            commands.Add(new StartDevelopmentCommand(weakestComponent));
        }

        return commands;
    }

    private static void PlanDriverChanges(
        Team team,
        IReadOnlyList<Driver> availableDrivers,
        int maximumContractRaces,
        List<GameCommand> commands,
        List<DriverContract> projectedContracts,
        ref long projectedBalance)
    {
        if (team.Drivers.Count == 2)
        {
            Driver? weakestDriver = team.Drivers
                .OrderBy(driver => driver.Pace)
                .ThenBy(driver => driver.Name, StringComparer.Ordinal)
                .FirstOrDefault();
            DriverContract? weakestContract = weakestDriver is null
                ? null
                : projectedContracts.FirstOrDefault(
                    contract => contract.DriverId == weakestDriver.Id);
            Driver? replacement = availableDrivers
                .Where(driver => weakestDriver is not null &&
                    driver.Pace >= weakestDriver.Pace + 6)
                .OrderByDescending(driver => driver.Pace)
                .ThenBy(driver => driver.Name, StringComparer.Ordinal)
                .FirstOrDefault();

            if (weakestDriver is not null &&
                weakestContract is not null &&
                replacement is not null)
            {
                int releaseFee = DriverContractRules.GetReleaseFee(weakestContract);
                commands.Add(new ReleaseDriverCommand(weakestDriver.Id));
                projectedBalance -= releaseFee;
                projectedContracts.Remove(weakestContract);
                if (!TrySignDriver(
                    replacement,
                    maximumContractRaces,
                    commands,
                    projectedContracts,
                    projectedBalance))
                {
                    commands.RemoveAt(commands.Count - 1);
                    projectedBalance += releaseFee;
                    projectedContracts.Add(weakestContract);
                }
            }

            return;
        }

        foreach (Driver candidate in availableDrivers
                     .OrderByDescending(driver => driver.Pace)
                     .ThenBy(driver => driver.Name, StringComparer.Ordinal))
        {
            if (team.Drivers.Count + commands.OfType<SignDriverCommand>().Count() -
                    commands.OfType<ReleaseDriverCommand>().Count() >= 2)
            {
                break;
            }

            if (!TrySignDriver(
                    candidate,
                    maximumContractRaces,
                    commands,
                    projectedContracts,
                    projectedBalance))
            {
                continue;
            }
        }
    }

    private static bool TrySignDriver(
        Driver driver,
        int maximumContractRaces,
        List<GameCommand> commands,
        List<DriverContract> projectedContracts,
        long projectedBalance)
    {
        int salary = DriverContractRules.SuggestedSalaryPerRace(driver.Pace);
        long committedWages = projectedContracts.Sum(contract =>
            (long)contract.SalaryPerRace * contract.RacesRemaining);
        long affordableWages = projectedBalance - committedWages - MinimumReserve;
        int affordableRaces = (int)Math.Min(
            maximumContractRaces,
            Math.Max(0, affordableWages / salary));
        if (affordableRaces < 1)
        {
            return false;
        }

        commands.Add(new SignDriverCommand(
            driver.Id,
            salary,
            affordableRaces));
        projectedContracts.Add(new DriverContract(
            driver.Id,
            salary,
            affordableRaces));
        return true;
    }

    private static VehicleComponent FindWeakestComponent(Team team)
    {
        ResolvedCarRatings ratings = new CarRatingResolver().Resolve(team);
        return new[]
            {
                (Component: VehicleComponent.Engine, Rating: ratings.Power.Value),
                (Component: VehicleComponent.Aerodynamics, Rating: ratings.Aero.Value),
                (Component: VehicleComponent.Reliability, Rating: ratings.Reliability.Value)
            }
            .OrderBy(item => item.Rating)
            .ThenBy(item => item.Component)
            .First()
            .Component;
    }
}
