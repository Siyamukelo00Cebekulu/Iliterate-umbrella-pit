namespace PaddockMaster.Core;

public static class DriverContractRules
{
    public static int SuggestedSalaryPerRace(int driverPace)
    {
        return Math.Max(1, 50_000 + (driverPace * 500));
    }

    public static int GetReleaseFee(DriverContract contract)
    {
        long remainingWages = (long)contract.SalaryPerRace * contract.RacesRemaining;
        return checked((int)((remainingWages + 1) / 2));
    }

    public static IReadOnlyList<DriverContract> GetContracts(Team team)
    {
        return team.DriverContracts ??
            team.Drivers
                .Select(driver => new DriverContract(
                    driver.Id,
                    SuggestedSalaryPerRace(driver.Pace),
                    SeasonEngine.EventCount))
                .ToArray();
    }

    public static bool HasValidLineup(Team? team)
    {
        if (team is null || team.Drivers.Count != 2)
        {
            return false;
        }

        IReadOnlyList<DriverContract> contracts = GetContracts(team);
        Guid[] driverIds = team.Drivers.Select(driver => driver.Id).ToArray();
        return contracts.Count == 2 &&
            contracts.All(contract =>
                contract.RacesRemaining > 0 &&
                driverIds.Contains(contract.DriverId)) &&
            contracts.Select(contract => contract.DriverId).Distinct().Count() == 2;
    }
}
