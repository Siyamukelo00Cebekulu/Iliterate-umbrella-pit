namespace PaddockMaster.Core;

public static class DriverContractRules
{
    public static int SuggestedSalaryPerRace(int driverPace)
    {
        return Math.Max(1, 50_000 + (driverPace * 500));
    }

    /// <summary>
    /// Races still to be paid on a deal: what is left of this season, then a
    /// full season for each further season.
    /// </summary>
    public static int RacesLeft(DriverContract contract, int racesLeftThisSeason)
    {
        return Math.Max(0, racesLeftThisSeason) +
            Math.Max(0, contract.SeasonsRemaining - 1) * SeasonEngine.EventCount;
    }

    /// <summary>Releasing a driver costs half the wages left on the deal.</summary>
    public static int GetReleaseFee(DriverContract contract, int racesLeftThisSeason)
    {
        long remainingWages = (long)contract.SalaryPerRace * RacesLeft(contract, racesLeftThisSeason);
        return checked((int)((remainingWages + 1) / 2));
    }

    public static IReadOnlyList<DriverContract> GetContracts(Team team)
    {
        return team.DriverContracts ??
            team.Drivers
                .Select(driver => new DriverContract(
                    driver.Id,
                    SuggestedSalaryPerRace(driver.Pace),
                    1))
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
                contract.SeasonsRemaining > 0 &&
                driverIds.Contains(contract.DriverId)) &&
            contracts.Select(contract => contract.DriverId).Distinct().Count() == 2;
    }
}
