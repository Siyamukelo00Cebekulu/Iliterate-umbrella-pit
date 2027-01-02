namespace PaddockMaster.Core;

/// <summary>A to-do item put off until a later round.</summary>
public sealed record LaterItem(string Key, int Season, int UntilRound);

/// <summary>The screen where a to-do item is dealt with.</summary>
public enum TodoPlace
{
    StaffOffer,
    Contracts,
    Interviews,
    Jobs,
    Parts,
    DriverMarket
}

/// <summary>
/// Something that waits for the player. <paramref name="RacesLeft"/> is how
/// many races there are to do it in: 1 means before the next one.
/// <paramref name="CanWait"/>: it may be put off until after the next race.
/// </summary>
public sealed record TodoSnapshot(
    string Key,
    TodoPlace Place,
    string Subject,
    string Detail,
    string Body,
    int RacesLeft,
    Guid? PersonId = null)
{
    public bool CanWait => RacesLeft > 1;
}

/// <summary>One deal on the contracts screen. <paramref name="RacesLeft"/> counts this season's and later ones.</summary>
/// <param name="CanTalk">A new deal can be agreed now.</param>
/// <param name="Renewal">What ten more races, or for a driver another season, cost a race. 0 when there is nothing to offer.</param>
/// <param name="LongRenewal">What twenty more races cost a race; 0 for drivers.</param>
/// <param name="Note">What stands in the way, or null.</param>
public sealed record DealSnapshot(
    Guid PersonId,
    string Name,
    string Role,
    int Seat,
    bool IsDriver,
    int Rating,
    int Age,
    int SalaryPerRace,
    int RacesLeft,
    DealEnd AtTheEnd,
    bool CanTalk,
    int Renewal,
    int LongRenewal,
    string? Note = null);

/// <summary>Every deal on the team: the drivers, then the staff in roster order.</summary>
/// <param name="RacesThisSeason">Races of this season still to run.</param>
public sealed record ContractBoardSnapshot(
    IReadOnlyList<DealSnapshot> Deals,
    int RacesThisSeason,
    int SeasonRaces,
    int SeasonNumber);

/// <summary>How one of your drivers grows. Every forecast uses the middle of the scouts' range, never the real limit.</summary>
/// <param name="PerRace">What the next race should add, with the engineer's job as it is now.</param>
/// <param name="CoachingWorth">What coaching adds, or would add, to one race.</param>
/// <param name="WithoutSeat">What one race would add without a seat.</param>
/// <param name="LastYear">Pace gained last season; null when the driver was not here for it.</param>
public sealed record DriverGrowthSnapshot(
    Guid Id,
    string Name,
    int Car,
    int Age,
    double Pace,
    PotentialRange Potential,
    double ThisYear,
    double? LastYear,
    string? EngineerName,
    int EngineerRating,
    StaffJob EngineerJob,
    int ContractEndsSeason,
    int SalaryPerRace,
    GrowthStep PerRace,
    double CoachingWorth,
    double WithoutSeat,
    IReadOnlyList<PacePoint> Raced,
    IReadOnlyList<PacePoint> Forecast);

/// <summary>A driver who could be signed for next season.</summary>
/// <param name="WontJoin">Why they would not come, or null.</param>
/// <param name="SignedFor">The team they have signed for, or null.</param>
/// <param name="WantsFirstSeat">Known only once they have been asked what would make them sign.</param>
/// <param name="LowestPay">Known only once they have been asked.</param>
/// <param name="LongestDeal">Known once they have been asked; 0 before.</param>
/// <param name="Forecast">The pace expected at the start of each of the next four seasons in your car 1.</param>
public sealed record NextSeasonDriverSnapshot(
    Guid Id,
    string Name,
    int Age,
    string? TeamName,
    int Pace,
    PotentialRange Potential,
    int Direction,
    int AskingSalary,
    int OffersLeft,
    string? WontJoin,
    string? SignedFor,
    string? ClosedMessage,
    bool Interviewing,
    bool? WantsFirstSeat,
    int? LowestPay,
    int LongestDeal,
    IReadOnlyList<int> Forecast)
{
    public bool CanSign => WontJoin is null && SignedFor is null && ClosedMessage is null;
}

/// <summary>One of your seats next season.</summary>
/// <param name="EndsSeason">The last season of the deal that fills it; 0 when it is open.</param>
/// <param name="Leaving">Who races in it now, when their deal ends with this season.</param>
public sealed record NextSeatSnapshot(int Car, string? DriverName, int EndsSeason, string? Leaving);

/// <param name="Closed">Why nobody can sign for next season yet, or null.</param>
/// <param name="InterviewsClosed">Why no interview round can start now, or null.</param>
/// <param name="RivalSeatsOpen">Seats at other teams still to be filled.</param>
public sealed record NextSeasonSnapshot(
    int Season,
    IReadOnlyList<NextSeasonDriverSnapshot> Drivers,
    IReadOnlyList<NextSeatSnapshot> Seats,
    string? Closed,
    string? InterviewsClosed,
    int RivalSeatsOpen);

public sealed record InterviewAnswer(InterviewQuestion Question, string Text);

public sealed record InterviewCandidateSnapshot(
    NextSeasonDriverSnapshot Driver,
    IReadOnlyList<InterviewAnswer> Answers,
    bool TestBooked,
    bool Tested);

/// <param name="Moving">HR is on the interviews, so the round moves on after the next race.</param>
public sealed record InterviewsSnapshot(
    InterviewStep Step,
    IReadOnlyList<InterviewCandidateSnapshot> Candidates,
    int QuestionsEach,
    string? RunBy,
    int RunByRating,
    bool Moving);

/// <summary>A car's driver and race engineer.</summary>
/// <param name="Room">Points between the driver's pace and the best the scouts think possible.</param>
/// <param name="Adds">Pace from the engineer alone; <paramref name="Together"/> comes on top.</param>
/// <param name="GrowthPercent">What the engineer adds to the driver's growth.</param>
public sealed record WorkCarSnapshot(
    int Car,
    string? DriverName,
    int DriverAge,
    int Pace,
    int Room,
    string? EngineerName,
    int EngineerRating,
    int Adds,
    int RacesTogether,
    int Together,
    int GrowthPercent,
    int RacesLike,
    int RacesLikeSwapped,
    int GrowthPercentSwapped);

/// <param name="Worth">What the job they have now does, in a sentence.</param>
public sealed record WorkJobSnapshot(
    Guid StaffId,
    string Name,
    string Role,
    int Seat,
    StaffJob Job,
    StaffJob Suggested,
    bool Busy,
    string Worth,
    IReadOnlyList<StaffJob> Jobs);

public sealed record WorkBoardSnapshot(
    IReadOnlyList<WorkCarSnapshot> Cars,
    IReadOnlyList<WorkJobSnapshot> Jobs,
    string? NextCircuit,
    string? ScoutTarget);
