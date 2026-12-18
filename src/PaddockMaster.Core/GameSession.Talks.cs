namespace PaddockMaster.Core;

/// <summary>
/// Contract talks with drivers and staff: offers, counters, walk-outs, and
/// people who will not sign for the player again so soon after leaving.
/// </summary>
public sealed partial class GameSession
{
    private ContractTalks? TalksWith(Guid personId) =>
        State.ContractTalks?.FirstOrDefault(talks => talks.PersonId == personId);

    /// <summary>Why the player cannot make <paramref name="name"/> an offer now, or null.</summary>
    private string? TalksClosed(Guid personId, string name) =>
        TalksWith(personId) is { IsClosed: true } closed
            ? NegotiationRules.ClosedMessage(name, closed.ClosedReason, closed.ClosedRaces)
            : null;

    private int LowestSalary(Guid personId, int openingAsk) =>
        NegotiationRules.LowestSalary(openingAsk, State.Seed, personId, State.SeasonNumber);

    /// <summary>What someone asks now: their opening ask, lowered by any counters this season.</summary>
    private int CurrentAsk(Guid personId, int openingAsk)
    {
        int offers = TalksWith(personId) is { IsClosed: false } talks ? talks.Offers : 0;
        return NegotiationRules.Asking(openingAsk, LowestSalary(personId, openingAsk), offers);
    }

    private int OffersLeft(Guid personId) =>
        NegotiationRules.Patience - (TalksWith(personId) is { IsClosed: false } talks ? talks.Offers : 0);

    /// <summary>
    /// Puts <paramref name="salary"/> to someone and records how talks went.
    /// A refusal is returned as its event, with a news line for a walk-out;
    /// null means they accept.
    /// </summary>
    private ContractOfferRefusedEvent? Negotiate(Guid personId, string name, int openingAsk, int salary)
    {
        int offers = TalksWith(personId) is { IsClosed: false } talks ? talks.Offers : 0;
        OfferAnswer answer = NegotiationRules.Answer(salary, openingAsk, LowestSalary(personId, openingAsk), offers);
        switch (answer.Outcome)
        {
            case OfferOutcome.Accepted:
                SetTalks(personId, null);
                return null;
            case OfferOutcome.Countered:
                SetTalks(personId, new ContractTalks(personId, offers + 1));
                break;
            default:
                SetTalks(personId, new ContractTalks(
                    personId,
                    ClosedRaces: NegotiationRules.WalkOutRaces,
                    ClosedReason: TalksClosedReason.WalkedOut));
                AddNews(NewsKind.Team, $"{name} walks out of contract talks with {State.PlayerTeam!.Name}");
                break;
        }

        var refused = new ContractOfferRefusedEvent(
            DateTimeOffset.UtcNow,
            State.PlayerTeam!.Id,
            personId,
            name,
            salary,
            answer.AskingSalary,
            answer.OffersLeft,
            answer.Outcome == OfferOutcome.WalkedOut);
        _events.Add(refused);
        return refused;
    }

    /// <summary>Someone leaves the player's team and will not sign for it again for a while.</summary>
    private void CloseTalks(Guid personId, TalksClosedReason reason) =>
        SetTalks(personId, new ContractTalks(personId, ClosedRaces: NegotiationRules.ReturnBanRaces, ClosedReason: reason));

    private void SetTalks(Guid personId, ContractTalks? talks)
    {
        IEnumerable<ContractTalks> others = (State.ContractTalks ?? Array.Empty<ContractTalks>())
            .Where(item => item.PersonId != personId);
        ContractTalks[] updated = (talks is null ? others : others.Append(talks)).ToArray();
        State = State with { ContractTalks = updated.Length == 0 ? null : updated };
    }

    /// <summary>After a race, everyone who refuses to talk is a race nearer to talking again.</summary>
    private void TickTalks()
    {
        if (State.ContractTalks is null)
        {
            return;
        }

        ContractTalks[] updated = State.ContractTalks
            .Select(talks => talks.IsClosed ? talks with { ClosedRaces = talks.ClosedRaces - 1 } : talks)
            .Where(talks => talks.IsClosed || talks.Offers > 0)
            .ToArray();
        State = State with { ContractTalks = updated.Length == 0 ? null : updated };
    }

    /// <summary>A new season starts talks afresh; anyone who refuses to talk still does.</summary>
    private void ResetOpenTalks()
    {
        ContractTalks[] closed = (State.ContractTalks ?? Array.Empty<ContractTalks>())
            .Where(talks => talks.IsClosed)
            .ToArray();
        State = State with { ContractTalks = closed.Length == 0 ? null : closed };
    }
}
