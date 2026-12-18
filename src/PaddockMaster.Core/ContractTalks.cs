namespace PaddockMaster.Core;

/// <summary>Why a driver or member of staff will not talk to the player about a deal.</summary>
public enum TalksClosedReason
{
    /// <summary>The player's offers fell short too often, or one was far too low.</summary>
    WalkedOut,

    /// <summary>The player released them, or replaced them with someone else.</summary>
    Released,

    /// <summary>They left the player's team for a rival.</summary>
    LeftForRival
}

/// <summary>
/// The player's dealings with one driver or member of staff. While talks are
/// open, <paramref name="Offers"/> counts the offers they have turned down
/// this season. <paramref name="ClosedRaces"/> above zero means they refuse to
/// talk for that many more races, because of <paramref name="ClosedReason"/>.
/// </summary>
public sealed record ContractTalks(
    Guid PersonId,
    int Offers = 0,
    int ClosedRaces = 0,
    TalksClosedReason? ClosedReason = null)
{
    public bool IsClosed => ClosedRaces > 0;
}

public enum OfferOutcome
{
    Accepted,
    Countered,
    WalkedOut
}

/// <summary>
/// How a driver or member of staff answers an offer. After a counter,
/// <paramref name="AskingSalary"/> is their new demand and
/// <paramref name="OffersLeft"/> how many more offers they will hear.
/// </summary>
public sealed record OfferAnswer(OfferOutcome Outcome, int AskingSalary, int OffersLeft);

/// <summary>
/// Contract talks. Everyone opens at their asking salary and has a lowest
/// salary they will sign for, hidden from the player: 80-100% of the asking
/// salary, fixed for each person and season. An offer at or above it is
/// signed. An offer below it gets a counter that halves the gap between their
/// demand and that lowest salary. A third offer below it, or any offer under
/// 70% of the asking salary, ends talks until after the next race.
/// Someone the player released, or who left for a rival, will not sign for
/// the player again for five races.
/// </summary>
public static class NegotiationRules
{
    /// <summary>Offers someone hears before they walk out.</summary>
    public const int Patience = 3;

    /// <summary>Races a walk-out lasts: talks open again after the next race.</summary>
    public const int WalkOutRaces = 1;

    /// <summary>Races before someone released or lost to a rival will sign for the player again.</summary>
    public const int ReturnBanRaces = 5;

    /// <summary>Offers under this share of the asking salary end talks at once.</summary>
    public const double InsultShare = 0.7;

    /// <summary>The lowest share of the asking salary anyone accepts, in percent.</summary>
    public const int LowestSharePercent = 80;

    /// <summary>
    /// The least someone will sign for: between 80% and 100% of
    /// <paramref name="openingAsk"/>, fixed for the person and season by a hash so
    /// the career's random draws are not disturbed.
    /// </summary>
    public static int LowestSalary(int openingAsk, int seed, Guid personId, int season)
    {
        int percent = LowestSharePercent +
            StaffRules.StableHash($"talks:{seed}:{personId}:{season}") % (100 - LowestSharePercent + 1);
        return (int)Math.Ceiling(openingAsk * (percent / 100d));
    }

    /// <summary>
    /// What someone asks for after turning down <paramref name="offers"/>
    /// offers: the gap between their opening ask and their lowest salary halves
    /// with each one, rounded up to the next thousand.
    /// </summary>
    public static int Asking(int openingAsk, int lowest, int offers)
    {
        if (offers <= 0 || lowest >= openingAsk)
        {
            return openingAsk;
        }

        long gap = ((long)openingAsk - lowest) >> Math.Min(offers, 30);
        long asking = (lowest + gap + 999) / 1_000 * 1_000;
        return (int)Math.Min(openingAsk, asking);
    }

    /// <summary>The answer to <paramref name="salary"/> after <paramref name="offersSoFar"/> turned-down offers.</summary>
    public static OfferAnswer Answer(int salary, int openingAsk, int lowest, int offersSoFar)
    {
        if (salary >= lowest)
        {
            return new OfferAnswer(OfferOutcome.Accepted, salary, Patience - offersSoFar);
        }

        int offers = offersSoFar + 1;
        if (salary < openingAsk * InsultShare || offers >= Patience)
        {
            return new OfferAnswer(OfferOutcome.WalkedOut, openingAsk, 0);
        }

        return new OfferAnswer(OfferOutcome.Countered, Asking(openingAsk, lowest, offers), Patience - offers);
    }

    /// <summary>"1 race", "5 races".</summary>
    public static string Races(int count) => count == 1 ? "1 race" : $"{count} races";

    /// <summary>Why someone will not talk, in a sentence, or null when they will.</summary>
    public static string? ClosedMessage(string name, TalksClosedReason? reason, int closedRaces)
    {
        if (closedRaces <= 0)
        {
            return null;
        }

        string when = closedRaces == 1 ? "after the next race" : $"in {Races(closedRaces)}";
        return reason switch
        {
            TalksClosedReason.Released => $"{name} will not sign for you again so soon after being let go: ask again {when}.",
            TalksClosedReason.LeftForRival => $"{name} has just left you for a rival: ask again {when}.",
            _ => $"{name} walked out of talks: ask again {when}."
        };
    }
}
