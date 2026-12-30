namespace PaddockMaster.Core;

/// <summary>
/// The sponsor money of one final place: next season's funding, the board's
/// target bonus and the sponsor's own payment.
/// </summary>
public sealed record PlaceMoneySnapshot(int Position, int Funding, int Bonus, int Sponsor)
{
    public int Total => Funding + Bonus + Sponsor;
}

/// <summary>
/// The Sponsors screen: the deal, when its money comes and what each final
/// place is worth. <see cref="Place"/> and <see cref="DriverPlace"/> are null
/// before the first race; <see cref="LastChance"/> is set when missing the
/// target again ends the job.
/// </summary>
public sealed record SponsorOutlookSnapshot(
    SponsorIncomeSnapshot Sponsor,
    int RacesRun,
    int Races,
    int Target,
    int DriverTarget,
    int? Place,
    int? DriverPlace,
    int Drivers,
    int TargetBonus,
    int BonusPerPlace,
    IReadOnlyList<PlaceMoneySnapshot> Places,
    bool LastChance,
    SeasonReview? Review)
{
    /// <summary>What finishing just outside the target costs against just meeting it.</summary>
    public int CostOfMissing =>
        Target < Places.Count ? Places[Target - 1].Total - Places[Target].Total : 0;
}

/// <summary>Puts the sponsor's deal beside the season money that depends on the final place.</summary>
public static class SponsorOutlook
{
    /// <summary>Null when the team has no sponsor.</summary>
    public static SponsorOutlookSnapshot? Build(
        IncomeToComeSnapshot income,
        string teamName,
        Season? season,
        int races,
        int teams,
        int drivers,
        int driverTarget,
        bool missedLastSeason)
    {
        if (income.Sponsors.Count == 0)
        {
            return null;
        }

        SponsorIncomeSnapshot sponsor = income.Sponsors[0];
        int run = season?.Calendar.Count(item => item.RaceCompleted) ?? 0;
        int? PlaceIn(IReadOnlyList<ChampionshipStanding>? table)
        {
            int index = table?.ToList().FindIndex(standing => standing.TeamName == teamName) ?? -1;
            return run == 0 || index < 0 ? null : index + 1;
        }

        // Once paid the sponsor's money is safe; after the last race it can no longer come.
        bool Pays(int position) => sponsor.Paid || (run < races && position <= sponsor.MinimumPosition);
        return new SponsorOutlookSnapshot(
            sponsor,
            run,
            races,
            income.Target,
            driverTarget,
            PlaceIn(season?.ConstructorStandings),
            PlaceIn(season?.DriverStandings),
            drivers,
            income.TargetBonus,
            income.BonusPerPlace,
            Enumerable.Range(1, teams)
                .Select(position => new PlaceMoneySnapshot(
                    position,
                    CareerRules.SeasonFunding(position),
                    CareerRules.SponsorBonus(position, income.Target),
                    Pays(position) ? sponsor.Amount : 0))
                .ToArray(),
            missedLastSeason,
            season?.Review);
    }
}
