using PaddockMaster.Core;

namespace PaddockMaster.Cli.Screens;

/// <summary>Wording for contract talks, shared by the driver and staff markets.</summary>
public static class TalksText
{
    /// <summary>The market column for someone who will not talk.</summary>
    public const string NoTalks = "NO TALKS";

    /// <summary>"Let go: no talks for 5 races", or null when they will talk.</summary>
    public static string? Closed(TalksClosedReason? reason, int closedRaces)
    {
        if (closedRaces <= 0)
        {
            return null;
        }

        string why = reason switch
        {
            TalksClosedReason.Released => "Let go",
            TalksClosedReason.LeftForRival => "Left you",
            _ => "Walked out"
        };
        return $"{why}: no talks for {NegotiationRules.Races(closedRaces)}";
    }

    /// <summary>What an offer screen says about the person's demand and patience.</summary>
    public static string OfferDetail(int asking, int offersLeft)
    {
        string patience = offersLeft <= 1
            ? "one more offer under their price and they walk out"
            : $"{offersLeft} offers under their price and they walk out";
        return $"Asks {CarPartsRenderer.Money(asking)} a race; ENTER offers that. " +
            $"Offer less and they may come down, but {patience}, and an offer far too low ends talks at once.";
    }

    /// <summary>After a counter: what they turned down and what they ask now.</summary>
    public static string Countered(ContractOfferRefusedEvent refused) =>
        $"{refused.Name} turned down {CarPartsRenderer.Money(refused.OfferedSalary)} and now asks {CarPartsRenderer.Money(refused.AskingSalary)}.";

    /// <summary>After a walk-out.</summary>
    public static string WalkedOut(string name) =>
        $"{name} walked out of talks. Ask again after the next race.";
}
