namespace PaddockMaster.Core;

public static class AiDecisionEngine
{
    private const int MinimumReserve = 2_000_000;

    /// <summary>Money kept back for new parts before any development is started.</summary>
    private const int PartsReserve = 1_500_000;

    /// <summary>
    /// A rival's turn. <paramref name="maximumContractSeasons"/> is the
    /// longest deal it may sign (0: no signing now); <paramref name="racesLeft"/>
    /// is how many races of this season are still to be paid.
    /// </summary>
    public static IReadOnlyList<GameCommand> Decide(
        Team team,
        IReadOnlyList<Driver> availableDrivers,
        int maximumContractSeasons,
        int racesLeft)
    {
        var commands = new List<GameCommand>();
        FinancialState finances = team.Finances ??
            new FinancialState(team.Budget, Array.Empty<FinancialTransaction>());
        var projectedContracts = DriverContractRules.GetContracts(team).ToList();
        long projectedBalance = finances.Balance;

        if (maximumContractSeasons > 0 && racesLeft > 0)
        {
            PlanDriverChanges(
                team,
                availableDrivers,
                maximumContractSeasons,
                racesLeft,
                commands,
                projectedContracts,
                ref projectedBalance);
        }

        long uncommittedBalance = projectedBalance -
            projectedContracts.Sum(contract =>
                (long)contract.SalaryPerRace * racesLeft);
        // Worn parts first: a failure costs more than a new part.
        foreach (FittedPart part in CarDevelopment.PartsOf(team)
                     .Where(part => part.Condition < CarDevelopment.WornThreshold)
                     .OrderBy(part => part.Condition)
                     .ThenBy(part => part.Part))
        {
            int cost = CarDevelopment.ReplaceCost(part.Part);
            if (uncommittedBalance >= MinimumReserve / 2 + cost)
            {
                commands.Add(new ReplacePartCommand(part.Part));
                uncommittedBalance -= cost;
            }
        }

        // Then development: one new project a turn, the best lap time per rand.
        CarAttributes car = new CarRatingResolver().Resolve(team).Attributes;
        PartSpec? project = CarDevelopment.BestAiProject(
            team,
            car,
            uncommittedBalance - MinimumReserve - PartsReserve);
        // A part that arrives after the last race is wasted money.
        if (project is not null && project.BuildRaces < racesLeft)
        {
            commands.Add(new StartPartProjectCommand(project.Part, project.Id));
        }

        return commands;
    }

    private static void PlanDriverChanges(
        Team team,
        IReadOnlyList<Driver> availableDrivers,
        int maximumContractSeasons,
        int racesLeft,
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
                int releaseFee = DriverContractRules.GetReleaseFee(weakestContract, racesLeft);
                commands.Add(new ReleaseDriverCommand(weakestDriver.Id));
                projectedBalance -= releaseFee;
                projectedContracts.Remove(weakestContract);
                if (!TrySignDriver(
                    replacement,
                    maximumContractSeasons,
                    racesLeft,
                    commands,
                    projectedContracts,
                    projectedBalance,
                    MinimumReserve))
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

            // An empty seat is filled even if it eats into the reserve.
            if (!TrySignDriver(
                    candidate,
                    maximumContractSeasons,
                    racesLeft,
                    commands,
                    projectedContracts,
                    projectedBalance,
                    0))
            {
                continue;
            }
        }
    }

    /// <summary>
    /// Signs a driver if this season's wages leave <paramref name="reserve"/>
    /// in the bank: two seasons for a quick driver (pace 70 or more),
    /// otherwise one.
    /// </summary>
    private static bool TrySignDriver(
        Driver driver,
        int maximumContractSeasons,
        int racesLeft,
        List<GameCommand> commands,
        List<DriverContract> projectedContracts,
        long projectedBalance,
        long reserve)
    {
        int salary = DriverContractRules.SuggestedSalaryPerRace(driver.Pace);
        long committedWages = projectedContracts.Sum(contract =>
            (long)contract.SalaryPerRace * racesLeft);
        long affordableWages = projectedBalance - committedWages - reserve;
        if ((long)salary * racesLeft > affordableWages)
        {
            return false;
        }

        int seasons = Math.Min(maximumContractSeasons, driver.Pace >= 70 ? 2 : 1);
        commands.Add(new SignDriverCommand(
            driver.Id,
            salary,
            seasons));
        projectedContracts.Add(new DriverContract(
            driver.Id,
            salary,
            seasons));
        return true;
    }
}
