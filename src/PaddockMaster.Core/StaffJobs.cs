namespace PaddockMaster.Core;

/// <summary>What happens when a member of your staff reaches the end of a contract.</summary>
public enum DealEnd
{
    /// <summary>Ten more races at the going rate, without asking.</summary>
    Renews,

    /// <summary>They write three races before the end, and leave if nobody answers.</summary>
    Asks,

    /// <summary>You have decided to let the deal run out.</summary>
    Leaves
}

/// <summary>A job for the races until you choose another: the first three for race engineers, the rest for HR.</summary>
public enum StaffJob
{
    None,
    Setup,
    Coach,
    Rest,
    Interviews,
    Scout,
    Contracts
}

/// <summary>What jobs and working together are worth.</summary>
public static class JobRules
{
    /// <summary>The setup a car starts practice with when its engineer prepared it.</summary>
    public const int PreparedSetup = 20;

    /// <summary>Points the scouts' range closes in by after a race of scouting one driver.</summary>
    public const int ScoutedPoints = 2;

    /// <summary>What HR takes off a renewed deal while working on contracts.</summary>
    public const double ContractDiscount = 0.05;

    /// <summary>Staff can be talked to about a new deal with this many races left.</summary>
    public const int RenewalRaces = 3;

    /// <summary>The longer renewal, and what it costs on top.</summary>
    public const int LongRenewal = 20;

    public const double LongRenewalPremium = 0.08;

    public static IReadOnlyList<StaffJob> JobsFor(string role) => role switch
    {
        StaffRules.RaceEngineer => new[] { StaffJob.Setup, StaffJob.Coach, StaffJob.Rest },
        StaffRules.HrRecruitment => new[] { StaffJob.Interviews, StaffJob.Scout, StaffJob.Contracts },
        _ => Array.Empty<StaffJob>()
    };

    /// <summary>Pace from knowing each other: 1 after six races together, 2 after twelve.</summary>
    public static int TogetherBonus(int races) => races >= 12 ? 2 : races >= 6 ? 1 : 0;

    /// <summary>The races car <paramref name="car"/>'s driver and engineer have done together.</summary>
    public static int RacesTogether(Team team, int car) =>
        team.Drivers.ElementAtOrDefault(car - 1) is Driver driver &&
        StaffRules.Holder(team, StaffRules.RaceEngineer, car) is { } engineer &&
        engineer.PartnerId == driver.Id
            ? engineer.RacesTogether
            : 0;

    /// <summary>After a race, each engineer knows the driver in their car a race better; a new pair starts at one.</summary>
    internal static Team AfterRace(Team team) => team with
    {
        Staff = team.Staff
            .Select(member => member.Role == StaffRules.RaceEngineer && team.Drivers.ElementAtOrDefault(member.Seat - 1) is Driver driver
                ? member with
                {
                    PartnerId = driver.Id,
                    RacesTogether = member.PartnerId == driver.Id ? member.RacesTogether + 1 : 1
                }
                : member)
            .ToArray()
    };

    /// <summary>Someone who no longer works for you: no seat, contract, job or partner.</summary>
    internal static Staff Freed(Staff member) => member with
    {
        Seat = 0,
        RacesRemaining = 0,
        DealEnd = DealEnd.Renews,
        Job = StaffJob.None,
        JobBusy = false,
        PartnerId = null,
        RacesTogether = 0
    };
}
