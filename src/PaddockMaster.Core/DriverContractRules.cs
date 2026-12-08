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
}
