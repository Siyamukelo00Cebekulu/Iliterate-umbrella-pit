using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The staff screen (roster by department with a card for the chosen seat)
/// and the staff market (candidates for one role at a time).
/// </summary>
public sealed class StaffRenderer
{
    public const int RosterWidth = 41;
    private const int MarketRows = 8;
    private readonly Theme _theme;

    public StaffRenderer(Theme theme)
    {
        _theme = theme;
    }

    public static int SeatCount => StaffRules.Seats.Count;

    public const string RosterHints = "UP/DOWN seat  ENTER options  M market  F release  ESC back";

    public const string MarketHints = "LEFT/RIGHT role  UP/DOWN candidate  ENTER offer  ESC back";

    public static StaffSnapshot? Holder(TeamSnapshot team, int seatIndex)
    {
        (string role, int seat) = StaffRules.Seats[Math.Clamp(seatIndex, 0, SeatCount - 1)];
        return team.Staff.FirstOrDefault(member => member.Role == role && member.Seat == seat);
    }

    public static string SeatLabel(string role, int seat) =>
        StaffRules.Role(role).Short + (seat > 0 ? $" {seat}" : string.Empty);

    /// <summary>The status line: a rival's offer first, then empty seats, then contracts running out.</summary>
    public static string? Advice(GameSnapshot snapshot)
    {
        if (snapshot.StaffOffer is StaffOfferSnapshot offer)
        {
            return $"{offer.RivalTeam} want {offer.StaffName} ({StaffRules.Role(offer.Role).Short.ToLowerInvariant()}): " +
                "match or let go before the next race.";
        }

        TeamSnapshot? team = snapshot.Team;
        if (team is null)
        {
            return null;
        }

        int empty = Enumerable.Range(0, SeatCount).Count(index => Holder(team, index) is null);
        if (empty > 0)
        {
            return empty == 1
                ? "One seat is empty: the team works as if it had a 30-rated stand-in."
                : $"{empty} seats are empty: the team works as if it had 30-rated stand-ins.";
        }

        return null;
    }

    // ---- Roster ----------------------------------------------------------

    public IReadOnlyList<string> Roster(GameSnapshot snapshot, int selected, int width)
    {
        TeamSnapshot? team = snapshot.Team;
        if (team is null)
        {
            return new[] { " " + _theme.Muted("Create a team first.") };
        }

        string dot = _theme.Ascii ? "-" : "·";
        int filled = Enumerable.Range(0, SeatCount).Count(index => Holder(team, index) is not null);
        int wages = team.Staff.Sum(member => member.SalaryPerRace);
        var lines = new List<string>
        {
            " " + Spread(
                _theme.Header($"STAFF {dot} {filled} OF {SeatCount} SEATS FILLED"),
                _theme.Muted("WAGES ") + _theme.Header(CarPartsRenderer.Money(wages)) + _theme.Muted(" / race"),
                width - 2)
        };

        var left = new List<string>();
        string? department = null;
        for (int index = 0; index < SeatCount; index++)
        {
            (string role, int seat) = StaffRules.Seats[index];
            StaffRoleInfo info = StaffRules.Role(role);
            if (info.Department != department)
            {
                department = info.Department;
                left.Add(_theme.Muted(department));
            }

            left.Add(RosterRow(snapshot, team, index, index == selected));
        }

        int cardWidth = width - RosterWidth - 2;
        lines.AddRange(Side(left, Card(snapshot, team, selected, cardWidth), RosterWidth));
        return lines;
    }

    private string RosterRow(GameSnapshot snapshot, TeamSnapshot team, int index, bool selected)
    {
        (string role, int seat) = StaffRules.Seats[index];
        StaffSnapshot? member = Holder(team, index);
        bool offered = member is not null && snapshot.StaffOffer?.StaffId == member.Id;
        string label = Pad(Fit(_theme, SeatLabel(role, seat), 20), 21);
        string name = member is null ? Pad("vacant", 14) : Pad(Fit(_theme, member.Name, 13), 14);
        string rating = member is null ? " --" : member.Rating.ToString().PadLeft(3);
        string flag = offered ? " !" : "  ";
        string plain = " " + label + name + rating + flag;
        if (selected)
        {
            return _theme.Selected(Pad(plain, RosterWidth));
        }

        string ratingMarkup = member is null
            ? _theme.Muted(rating)
            : member.Rating >= 80 ? _theme.Good(rating) : member.Rating < 55 ? _theme.Warning(rating) : _theme.Header(rating);
        return Markup.Escape(" " + label) +
            (member is null ? _theme.Warning(name) : Markup.Escape(name)) +
            ratingMarkup +
            (offered ? _theme.Warning(flag) : flag);
    }

    private IReadOnlyList<string> Card(GameSnapshot snapshot, TeamSnapshot team, int selected, int width)
    {
        (string role, int seat) = StaffRules.Seats[Math.Clamp(selected, 0, SeatCount - 1)];
        StaffSnapshot? member = Holder(team, selected);
        int inner = width - 4;
        var body = new List<string>();
        if (member is null)
        {
            body.Add(_theme.Warning("Seat empty"));
            body.Add(Markup.Escape(Fit(_theme, "Until someone is hired the team", inner)));
            body.Add(Markup.Escape(Fit(_theme, "works as if this were a 30:", inner)));
            body.Add(string.Empty);
            body.AddRange(StaffRules.Describe(role, StaffRules.VacantRating, seat)
                .Select(effect => _theme.Warning(Fit(_theme, effect, inner))));
            body.Add(string.Empty);
            body.Add(_theme.Muted(Fit(_theme, "ENTER or M: hire from the market", inner)));
            return Box(_theme, _theme.Header(SeatLabel(role, seat).ToUpperInvariant()), body, width);
        }

        // The pixel portrait needs colour and block characters; plain
        // terminals keep the small text face.
        (IReadOnlyList<string> portrait, int portraitWidth) = Faces.Block(_theme, member.Name, member.Age);
        bool pixels = portraitWidth == Faces.Size;
        int infoWidth = inner - portraitWidth - 1;
        int split = member.Name.IndexOf(' ');
        string age = member.Age > 0 ? $"Age {member.Age}" : string.Empty;
        string rating = Markup.Escape("Rating ") + _theme.Header(member.Rating.ToString());
        string races = Markup.Escape(member.RacesRemaining == 1 ? "1 race left" : $"{member.RacesRemaining} races left");
        string salary = Markup.Escape(Fit(_theme, $"{CarPartsRenderer.Money(member.SalaryPerRace)} / race", infoWidth));
        string[] info = pixels && split > 0
            ? new[]
            {
                _theme.Header(Fit(_theme, member.Name[..split], infoWidth)),
                _theme.Header(Fit(_theme, member.Name[(split + 1)..], infoWidth)),
                string.Empty,
                Markup.Escape(age),
                rating,
                races,
                salary,
                string.Empty
            }
            : new[]
            {
                _theme.Header(Fit(_theme, member.Name, infoWidth)),
                Markup.Escape(age),
                rating,
                races,
                salary,
                string.Empty,
                string.Empty,
                string.Empty
            };
        for (int row = 0; row < portrait.Count; row++)
        {
            body.Add(portrait[row] + " " + info[row]);
        }

        IReadOnlyList<string> effects = member.Effects ?? Array.Empty<string>();
        bool offered = snapshot.StaffOffer is StaffOfferSnapshot pending && pending.StaffId == member.Id;
        if (!offered)
        {
            body.Add(string.Empty);
            body.Add(_theme.Muted("EFFECTS"));
        }

        body.AddRange(effects.Select(effect => Markup.Escape(Fit(_theme, effect, inner))));
        if (offered && snapshot.StaffOffer is StaffOfferSnapshot offer)
        {
            body.Add(string.Empty);
            body.Add(_theme.Warning(Fit(_theme, $"{offer.RivalTeam.ToUpperInvariant()} OFFER {CarPartsRenderer.Money(offer.OfferedSalary)}/race", inner)));
            body.Add(Markup.Escape(Fit(_theme, $"Now {CarPartsRenderer.Money(offer.CurrentSalary)}. Let go: +{CarPartsRenderer.Money(offer.ReleaseFee)}", inner)));
            body.Add(_theme.Muted(Fit(_theme, "ENTER: match or let go", inner)));
        }

        return Box(_theme, _theme.Header(SeatLabel(role, seat).ToUpperInvariant()), body, width);
    }

    // ---- Market ----------------------------------------------------------

    public static IReadOnlyList<StaffCandidateSnapshot> Candidates(GameSnapshot snapshot, int roleIndex)
    {
        string role = StaffRules.Roles[Math.Clamp(roleIndex, 0, StaffRules.Roles.Count - 1)].Name;
        return (snapshot.StaffMarket ?? Array.Empty<StaffCandidateSnapshot>())
            .Where(candidate => candidate.Role == role)
            .ToArray();
    }

    public static int StepRole(int roleIndex, int delta) =>
        (roleIndex + delta + StaffRules.Roles.Count) % StaffRules.Roles.Count;

    /// <summary>What signing costs today: release fee, the outgoing holder's severance and the first race's wage.</summary>
    public static (int Fee, int Severance, StaffSnapshot? Outgoing) SigningCost(TeamSnapshot team, StaffCandidateSnapshot candidate, int seat)
    {
        StaffSnapshot? outgoing = candidate.Role == StaffRules.RaceEngineer
            ? seat is 1 or 2
                ? team.Staff.FirstOrDefault(member => member.Role == candidate.Role && member.Seat == seat)
                : team.Staff.Count(member => member.Role == candidate.Role) >= 2
                    ? team.Staff.First(member => member.Role == candidate.Role && member.Seat == 2)
                    : null
            : team.Staff.FirstOrDefault(member => member.Role == candidate.Role);
        return (candidate.ReleaseFee, outgoing?.Severance ?? 0, outgoing);
    }

    public IReadOnlyList<string> Market(GameSnapshot snapshot, int roleIndex, int selected, int seat, int width)
    {
        TeamSnapshot? team = snapshot.Team;
        if (team is null)
        {
            return new[] { " " + _theme.Muted("Create a team first.") };
        }

        StaffRoleInfo role = StaffRules.Roles[Math.Clamp(roleIndex, 0, StaffRules.Roles.Count - 1)];
        IReadOnlyList<StaffCandidateSnapshot> candidates = Candidates(snapshot, roleIndex);
        string left = _theme.Ascii ? "<" : "◄";
        string right = _theme.Ascii ? ">" : "►";
        string now = string.Join(
            _theme.Ascii ? " / " : " · ",
            team.Staff.Where(member => member.Role == role.Name).Select(member => $"{member.Name} {member.Rating}"));
        var lines = new List<string>
        {
            " " + Spread(
                _theme.Selected($" {left} {role.Name.ToUpperInvariant()} {right} ") +
                    _theme.Muted($"  {roleIndex + 1}/{StaffRules.Roles.Count}"),
                _theme.Muted("NOW ") + Markup.Escape(Fit(_theme, now.Length == 0 ? "vacant" : now, 30)),
                width - 2),
            _theme.Muted(new string(_theme.Ascii ? '-' : '─', width)),
            " " + _theme.Muted(Pad("NAME", 19) + Pad("AGE", 5) + Pad("NOW AT", 16) + Pad("RATING", 8) + Pad("WANTS/RACE", 12) + "RELEASE FEE")
        };

        if (candidates.Count == 0)
        {
            lines.Add(" " + _theme.Muted("Nobody is available for this role right now."));
            return lines;
        }

        int first = Math.Clamp(selected - MarketRows / 2, 0, Math.Max(0, candidates.Count - MarketRows));
        for (int index = first; index < Math.Min(candidates.Count, first + MarketRows); index++)
        {
            lines.Add(" " + MarketRow(candidates[index], index == selected, width - 1));
        }

        lines.Add(string.Empty);
        StaffCandidateSnapshot chosen = candidates[Math.Clamp(selected, 0, candidates.Count - 1)];
        (int fee, int severance, StaffSnapshot? outgoing) = SigningCost(team, chosen, seat);
        int inner = width - 5;
        string dot = _theme.Ascii ? " / " : " · ";
        var detail = new List<string>
        {
            Markup.Escape(Fit(_theme, string.Join(dot, chosen.Effects), inner)),
            outgoing is null
                ? _theme.Good(Fit(_theme, "Fills an empty seat", inner))
                : Markup.Escape($"Replaces {Fit(_theme, outgoing.Name, 18)} {outgoing.Rating} ") + Delta(chosen.ShownRating - outgoing.Rating) +
                    (chosen.Estimated ? _theme.Muted(" (scouted)") : string.Empty),
            Markup.Escape(Fit(
                _theme,
                $"Pay now: {CarPartsRenderer.Money(fee + severance)}" + (fee + severance == 0
                    ? string.Empty
                    : " (" + string.Join(", ", new[]
                    {
                        fee > 0 ? $"release fee {CarPartsRenderer.Money(fee)}" : null,
                        severance > 0 ? $"severance {CarPartsRenderer.Money(severance)}" : null
                    }.Where(item => item is not null)) + ")"),
                inner)),
            TalksText.Closed(chosen.ClosedReason, chosen.ClosedRaces) is string closed
                ? _theme.Warning(Fit(_theme, closed, inner))
                : Markup.Escape(Fit(
                    _theme,
                    $"Then {CarPartsRenderer.Money(chosen.AskingSalary)} / race for {StaffRules.ContractRaces} races" +
                        (chosen.OffersLeft < NegotiationRules.Patience ? $" ({chosen.OffersLeft} offers left)" : string.Empty),
                    inner))
        };
        string title = _theme.Header(chosen.Name.ToUpperInvariant()) + (chosen.TeamName is null ? string.Empty : _theme.Warning(" POACH"));
        foreach (string line in Box(_theme, title, detail, width - 1))
        {
            lines.Add(" " + line);
        }

        return lines;
    }

    private static string Wants(StaffCandidateSnapshot candidate) =>
        candidate.CanTalk ? CarPartsRenderer.Money(candidate.AskingSalary) : TalksText.NoTalks;

    private string Delta(int delta) => delta > 0
        ? _theme.Good($"+{delta}")
        : delta < 0 ? _theme.Bad(delta.ToString()) : _theme.Muted("=");

    private string MarketRow(StaffCandidateSnapshot candidate, bool selected, int width)
    {
        string rating = (candidate.Estimated ? "~" : string.Empty) + candidate.ShownRating;
        string plain = Pad(Fit(_theme, candidate.Name, 18), 19) +
            Pad(candidate.Age > 0 ? candidate.Age.ToString() : "-", 5) +
            Pad(Fit(_theme, candidate.TeamName ?? "free agent", 15), 16) +
            Pad(rating, 8) +
            Pad(Wants(candidate), 12) +
            (candidate.TeamName is null ? "-" : CarPartsRenderer.Money(candidate.ReleaseFee));
        if (selected)
        {
            return _theme.Selected(Pad(plain, width));
        }

        return Markup.Escape(Pad(Fit(_theme, candidate.Name, 18), 19) + Pad(candidate.Age > 0 ? candidate.Age.ToString() : "-", 5)) +
            (candidate.TeamName is null
                ? _theme.Muted(Pad("free agent", 16))
                : Markup.Escape(Pad(Fit(_theme, candidate.TeamName, 15), 16))) +
            _theme.Header(Pad(rating, 8)) +
            (candidate.CanTalk ? Markup.Escape(Pad(Wants(candidate), 12)) : _theme.Warning(Pad(Wants(candidate), 12))) +
            (candidate.TeamName is null ? _theme.Muted("-") : _theme.Warning(CarPartsRenderer.Money(candidate.ReleaseFee)));
    }
}
