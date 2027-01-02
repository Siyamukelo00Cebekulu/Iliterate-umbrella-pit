namespace PaddockMaster.Core;

/// <summary>
/// A driver signed for next season while this one still runs. They race for
/// their present team until it ends and arrive in the winter. <paramref name="Seat"/> is the car, 1 or 2.
/// </summary>
public sealed record NextSeasonDeal(
    Guid DriverId,
    string DriverName,
    Guid TeamId,
    string TeamName,
    int Seat,
    int SalaryPerRace,
    int Seasons);

/// <summary>How far an interview round has come. It moves on a step after each race.</summary>
public enum InterviewStep
{
    Call,
    Interview,
    TestDay,
    Offer
}

public enum InterviewQuestion
{
    WhatWouldMakeYouSign,
    LowestPay,
    HowLong,
    Engineer
}

public sealed record InterviewCandidate(
    Guid DriverId,
    string Name,
    IReadOnlyList<InterviewQuestion> Asked,
    bool TestBooked = false,
    bool Tested = false);

/// <summary>The drivers being interviewed for a seat next season, three at most.</summary>
public sealed record InterviewRound(InterviewStep Step, IReadOnlyList<InterviewCandidate> Candidates);

/// <summary>The rules for signing drivers for next season, and for interviewing them first.</summary>
public static class NextSeasonRules
{
    /// <summary>Drivers in the last season of a deal may sign elsewhere once this round has been run.</summary>
    public const int OpensAfterRound = 6;

    /// <summary>Interviews may start a round earlier: the first step is only a call.</summary>
    public const int InterviewsAfterRound = 5;

    /// <summary>Your own drivers wait until this round has been run before they sign for a rival.</summary>
    public const int YourDriversLeaveAfterRound = 8;

    public const int MaximumCandidates = 3;

    public const int RoundCost = 60_000;

    public const int TestDayCost = 150_000;

    /// <summary>The HR rating from which each driver answers three questions, not two.</summary>
    public const int ThirdQuestionRating = 75;

    /// <summary>A test day closes the scouts' range to this.</summary>
    public const int TestedRange = 5;

    public static int Questions(int hrRating) => hrRating >= ThirdQuestionRating ? 3 : 2;

    /// <summary>What a driver asks for next season; someone with a team wants a little more to move.</summary>
    public static int OpeningAsk(Driver driver, bool hasTeam)
    {
        int rate = DriverContractRules.SuggestedSalaryPerRace(driver.Pace);
        return hasTeam ? (int)Math.Round(rate * 1.05 / 1_000, MidpointRounding.AwayFromZero) * 1_000 : rate;
    }

    /// <summary>The championship place a driver wants their next team to have, or null for any team.</summary>
    public static int? WantedPlace(Driver driver) => driver.Pace switch
    {
        >= 84 => 3,
        >= 81 => 6,
        >= 77 => 8,
        _ => null
    };

    /// <summary>How much a rival wants a driver: pace today, and for the young some of what may come.</summary>
    internal static double Value(Driver driver) => driver.Pace +
        (driver.Age is > 0 and <= 24 ? ((driver.Potential.Minimum + driver.Potential.Maximum) / 2d - driver.Pace) * 0.3 : 0) -
        (driver.Age >= DriverGrowthRules.DeclineAge ? 2 : 0);

    /// <summary>Seats a team has to fill for next season: two, less the deals that run on and the drivers signed.</summary>
    internal static int OpenSeats(Team team, IReadOnlyList<NextSeasonDeal>? deals) => Math.Max(0, 2 -
        DriverContractRules.GetContracts(team).Count(contract => contract.SeasonsRemaining > 1) -
        (deals?.Count(deal => deal.TeamId == team.Id) ?? 0));
}
