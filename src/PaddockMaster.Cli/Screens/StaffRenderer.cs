using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The staff screen (roster by department with a card for the chosen seat)
/// and the staff market: every role with its best upgrade, then the
/// candidates for one role.
/// </summary>
public sealed class StaffRenderer
{
    private const int RosterWidth = 41;

    /// <summary>With the inner width of a 100-column window, the roster shows contracts and wages too.</summary>
    private const int WideWidth = 96;
    private const int WideRosterWidth = 59;
    private const int MarketRows = 8;
    private readonly Theme _theme;

    public StaffRenderer(Theme theme)
    {
        _theme = theme;
    }

    public static int SeatCount => StaffRules.Seats.Count;

    public const string RosterHints = "UP/DOWN  ENTER options  C contracts  J jobs  M market  F release  ESC back";

    public const string OverviewHints = "UP/DOWN role  ENTER candidates  ESC back";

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

    /// <param name="height">Rows the screen has for the body; a taller one lists the best upgrades under the roster.</param>
    public IReadOnlyList<string> Roster(GameSnapshot snapshot, int selected, int width, int height = 0)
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

        bool wide = width >= WideWidth;
        int rosterWidth = wide ? WideRosterWidth : RosterWidth;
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

            left.Add(RosterRow(snapshot, team, index, index == selected, wide));
        }

        int cardWidth = width - rosterWidth - 2;
        lines.AddRange(Side(left, Card(snapshot, team, selected, cardWidth), rosterWidth));
        lines.AddRange(BestUpgrades(snapshot, width, height - lines.Count));
        return lines;
    }

    /// <summary>The biggest steps up on the market, for the rows a taller window has over.</summary>
    private IReadOnlyList<string> BestUpgrades(GameSnapshot snapshot, int width, int rows)
    {
        const int Smallest = 6;
        TeamSnapshot team = snapshot.Team!;
        var upgrades = Enumerable.Range(0, StaffRules.Roles.Count)
            .Select(index => (Role: StaffRules.Roles[index], Best: BestUpgrade(snapshot, index), Now: Weakest(team, StaffRules.Roles[index].Name)))
            .Where(item => item.Best is not null)
            .OrderByDescending(item => item.Best!.ShownRating - (item.Now?.Rating ?? StaffRules.VacantRating))
            .Take(rows - 3)
            .ToArray();
        if (rows < Smallest || upgrades.Length == 0)
        {
            return Array.Empty<string>();
        }

        var body = new List<string> { _theme.Muted(Pad("ROLE", 21) + Pad("NOW", 8) + Pad("COULD BE", 26) + "WANTS / RACE") };
        body.AddRange(upgrades.Select(item =>
        {
            StaffCandidateSnapshot best = item.Best!;
            return Markup.Escape(Pad(item.Role.Short, 21) + Pad(item.Now?.Rating.ToString() ?? "vacant", 8)) +
                PadMarkup(Markup.Escape(Fit(_theme, best.Name, 16) + " ") + _theme.Header(Rating(best)) + " " + Step(best, item.Now), 26) +
                Markup.Escape(CarPartsRenderer.Money(best.AskingSalary));
        }));
        return Box(_theme, _theme.Header("BEST UPGRADES ON THE MARKET"), body, width - 1).Select(line => " " + line).ToArray();
    }

    private string RosterRow(GameSnapshot snapshot, TeamSnapshot team, int index, bool selected, bool wide)
    {
        (string role, int seat) = StaffRules.Seats[index];
        StaffSnapshot? member = Holder(team, index);
        bool offered = member is not null && snapshot.StaffOffer?.StaffId == member.Id;
        string label = Pad(Fit(_theme, SeatLabel(role, seat), 20), 21);
        int nameWidth = wide ? 16 : 14;
        string name = Pad(member is null ? "vacant" : Fit(_theme, member.Name, nameWidth - 1), nameWidth);
        string rating = member is null ? " --" : member.Rating.ToString().PadLeft(3);
        string flag = (offered ? " !" : "  ") + (wide ? " " : string.Empty);
        string terms = !wide || member is null
            ? string.Empty
            : Pad(member.RacesRemaining == 1 ? "1 race" : $"{member.RacesRemaining} races", 9) + CarPartsRenderer.Money(member.SalaryPerRace);
        string plain = " " + label + name + rating + flag + terms;
        if (selected)
        {
            return _theme.Selected(Pad(plain, wide ? WideRosterWidth : RosterWidth));
        }

        string ratingMarkup = member is null
            ? _theme.Muted(rating)
            : member.Rating >= 80 ? _theme.Good(rating) : member.Rating < 55 ? _theme.Warning(rating) : _theme.Header(rating);
        return Markup.Escape(" " + label) +
            (member is null ? _theme.Warning(name) : Markup.Escape(name)) +
            ratingMarkup +
            (offered ? _theme.Warning(flag) : flag) +
            _theme.Muted(terms);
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
            .OrderByDescending(candidate => candidate.ShownRating)
            .ToArray();
    }

    /// <summary>The member of staff a signing would replace: the lower rated of the two race engineers.</summary>
    private static StaffSnapshot? Weakest(TeamSnapshot team, string role)
    {
        StaffSnapshot[] holders = team.Staff.Where(member => member.Role == role).OrderBy(member => member.Rating).ToArray();
        return holders.Length < StaffRules.Seats.Count(seat => seat.Role == role) ? null : holders.FirstOrDefault();
    }

    /// <summary>The highest rated candidate for a role who would talk and beats the person there now, or null.</summary>
    public static StaffCandidateSnapshot? BestUpgrade(GameSnapshot snapshot, int roleIndex)
    {
        int now = snapshot.Team is null
            ? 0
            : Weakest(snapshot.Team, StaffRules.Roles[roleIndex].Name)?.Rating ?? StaffRules.VacantRating;
        return Candidates(snapshot, roleIndex).FirstOrDefault(candidate => candidate.CanTalk && candidate.ShownRating > now);
    }

    private static string Rating(StaffCandidateSnapshot candidate) =>
        (candidate.Estimated ? "~" : string.Empty) + candidate.ShownRating;

    private string Step(StaffCandidateSnapshot candidate, StaffSnapshot? now) =>
        Delta(candidate.ShownRating - (now?.Rating ?? StaffRules.VacantRating));

    /// <summary>The market's front page: every role, who holds it now and the best upgrade on offer.</summary>
    /// <param name="height">Rows the screen has for the body: a taller one lists the chosen role's candidates.</param>
    public IReadOnlyList<string> Overview(GameSnapshot snapshot, int selected, int width, int height = 0)
    {
        TeamSnapshot? team = snapshot.Team;
        if (team is null)
        {
            return new[] { " " + _theme.Muted("Create a team first.") };
        }

        const int RoleWidth = 21;
        const int YouWidth = 8;
        const int RatingWidth = 9;
        const int WantsWidth = 10;
        const int PayWidth = 10;
        int nameWidth = Math.Clamp(width - 1 - RoleWidth - YouWidth - RatingWidth - WantsWidth - PayWidth, 12, 28);
        var lines = new List<string>
        {
            " " + Spread(
                _theme.Header("WHO COULD MAKE THE TEAM BETTER"),
                _theme.Muted("BUDGET ") + _theme.Header(CarPartsRenderer.Money(team.Budget)),
                width - 2),
            _theme.Muted(new string(_theme.Ascii ? '-' : '─', width)),
            " " + _theme.Muted(Pad("ROLE", RoleWidth) + Pad("YOURS", YouWidth) + Pad("BEST UPGRADE", nameWidth) +
                Pad("RATING", RatingWidth) + Pad("WANTS", WantsWidth) + "PAY NOW")
        };
        for (int index = 0; index < StaffRules.Roles.Count; index++)
        {
            StaffRoleInfo role = StaffRules.Roles[index];
            StaffSnapshot[] holders = team.Staff.Where(member => member.Role == role.Name).OrderBy(member => member.Seat).ToArray();
            StaffSnapshot? weakest = Weakest(team, role.Name);
            string yours = weakest is null ? "vacant" : string.Join("/", holders.Select(member => member.Rating));
            StaffCandidateSnapshot? best = BestUpgrade(snapshot, index);
            string name = best is null ? "none better" : Fit(_theme, best.Name, nameWidth - 1);
            (int fee, int severance) = best is null ? (0, 0) : CostOf(team, best);
            string pay = best is null ? string.Empty : CarPartsRenderer.Money(fee + severance);
            string wants = best is null ? string.Empty : CarPartsRenderer.Money(best.AskingSalary);
            if (index == selected)
            {
                string step = best is null ? string.Empty
                    : $"{Rating(best)} {best.ShownRating - (weakest?.Rating ?? StaffRules.VacantRating):+0;-0;=}";
                lines.Add(" " + _theme.Selected(Pad(
                    Pad(role.Short, RoleWidth) + Pad(yours, YouWidth) + Pad(name, nameWidth) + Pad(step, RatingWidth) + Pad(wants, WantsWidth) + pay,
                    width - 2)));
                continue;
            }

            lines.Add(" " + Markup.Escape(Pad(role.Short, RoleWidth)) +
                (weakest is null ? _theme.Warning(Pad(yours, YouWidth)) : _theme.Header(Pad(yours, YouWidth))) +
                (best is null
                    ? _theme.Muted(name)
                    : Markup.Escape(Pad(name, nameWidth)) +
                        PadMarkup(_theme.Header(Rating(best)) + " " + Step(best, weakest), RatingWidth) +
                        Markup.Escape(Pad(wants, WantsWidth)) +
                        (fee + severance > team.Budget ? _theme.Bad(pay) : Markup.Escape(pay))));
        }

        lines.Add(string.Empty);
        lines.Add(" " + _theme.Muted(Fit(_theme, "Wants is per race. Pay now is release fee plus your person's severance.", width - 2)));
        lines.Add(" " + _theme.Muted(Fit(_theme, "A rating with ~ is a scouted guess: a better HR manager makes it exact.", width - 2)));
        IReadOnlyList<StaffCandidateSnapshot> chosen = Candidates(snapshot, selected);
        int spare = height - lines.Count - 4;
        if (chosen.Count > 0 && spare >= 3)
        {
            string role = StaffRules.Roles[selected].Name;
            var body = new List<string>
            {
                _theme.Muted(Pad("NAME", 19) + Pad("AGE", 4) + Pad("NOW AT", 16) + Pad("RATING", 10) + Pad("WANTS/RACE", 12) + "FEE")
            };
            body.AddRange(chosen.Take(spare).Select(candidate => MarketRow(candidate, Weakest(team, role), false, width - 5)));
            lines.Add(string.Empty);
            lines.AddRange(Box(_theme, _theme.Header(role.ToUpperInvariant()) + _theme.Muted("  ENTER to choose"), body, width - 1)
                .Select(line => " " + line));
        }

        return lines;

        static (int Fee, int Severance) CostOf(TeamSnapshot team, StaffCandidateSnapshot candidate)
        {
            (int fee, int severance, _) = SigningCost(team, candidate, 0);
            return (fee, severance);
        }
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
                    ? Weakest(team, candidate.Role)
                    : null
            : team.Staff.FirstOrDefault(member => member.Role == candidate.Role);
        return (candidate.ReleaseFee, outgoing?.Severance ?? 0, outgoing);
    }

    /// <param name="height">Rows the screen has for the body: a taller one lists more candidates.</param>
    public IReadOnlyList<string> Market(GameSnapshot snapshot, int roleIndex, int selected, int seat, int width, int height = 0)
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
            " " + _theme.Muted(Pad("NAME", 19) + Pad("AGE", 4) + Pad("NOW AT", 16) + Pad("RATING", 10) + Pad("WANTS/RACE", 12) + "RELEASE FEE")
        };

        if (candidates.Count == 0)
        {
            lines.Add(" " + _theme.Muted("Nobody is available for this role right now."));
            return lines;
        }

        selected = Math.Clamp(selected, 0, candidates.Count - 1);
        StaffCandidateSnapshot chosen = candidates[selected];
        (int fee, int severance, StaffSnapshot? outgoing) = SigningCost(team, chosen, seat);
        // The gap and the box under the list take seven rows.
        int room = Math.Max(MarketRows, height - lines.Count - 7);
        lines.AddRange(Scrolled(
            _theme,
            candidates.Select((candidate, index) => MarketRow(candidate, outgoing, index == selected, width - 1)).ToArray(),
            selected,
            room).Select(line => " " + line));
        lines.Add(string.Empty);
        int inner = width - 5;
        string dot = _theme.Ascii ? " / " : " · ";
        var detail = new List<string>
        {
            // A race engineer's effect names the car: that of the engineer they would replace.
            Markup.Escape(Fit(
                _theme,
                string.Join(dot, outgoing is { Seat: > 0 }
                    ? StaffRules.Describe(chosen.Role, chosen.ShownRating, outgoing.Seat)
                    : chosen.Effects),
                inner)),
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
        lines.AddRange(Box(_theme, title, detail, width - 1).Select(line => " " + line));
        if (outgoing is not null && height - lines.Count >= 6)
        {
            // Room to set the person you have beside the one you could have.
            lines.Add(string.Empty);
            lines.AddRange(Box(
                _theme,
                _theme.Header(outgoing.Name.ToUpperInvariant()) + _theme.Muted($" {SeatLabel(outgoing.Role, outgoing.Seat).ToUpperInvariant()} NOW"),
                new[]
                {
                    Markup.Escape(Fit(_theme, string.Join(dot, outgoing.Effects ?? Array.Empty<string>()), inner)),
                    Markup.Escape(Fit(_theme, $"Rating {outgoing.Rating}, {CarPartsRenderer.Money(outgoing.SalaryPerRace)} / race", inner)),
                    Markup.Escape(Fit(_theme, $"{outgoing.RacesRemaining} race{(outgoing.RacesRemaining == 1 ? string.Empty : "s")} left on the contract", inner))
                },
                width - 1).Select(line => " " + line));
        }

        return lines;
    }

    private static string Wants(StaffCandidateSnapshot candidate) =>
        candidate.CanTalk ? CarPartsRenderer.Money(candidate.AskingSalary) : TalksText.NoTalks;

    private string Delta(int delta) => delta > 0
        ? _theme.Good($"+{delta}")
        : delta < 0 ? _theme.Bad(delta.ToString()) : _theme.Muted("=");

    private string MarketRow(StaffCandidateSnapshot candidate, StaffSnapshot? now, bool selected, int width)
    {
        int delta = candidate.ShownRating - (now?.Rating ?? StaffRules.VacantRating);
        string plain = Pad(Fit(_theme, candidate.Name, 18), 19) +
            Pad(candidate.Age > 0 ? candidate.Age.ToString() : "-", 4) +
            Pad(Fit(_theme, candidate.TeamName ?? "free agent", 15), 16) +
            Pad($"{Rating(candidate)} {delta:+0;-0;=}", 10) +
            Pad(Wants(candidate), 12) +
            (candidate.TeamName is null ? "-" : CarPartsRenderer.Money(candidate.ReleaseFee));
        if (selected)
        {
            return _theme.Selected(Pad(plain, width));
        }

        return Markup.Escape(Pad(Fit(_theme, candidate.Name, 18), 19) + Pad(candidate.Age > 0 ? candidate.Age.ToString() : "-", 4)) +
            (candidate.TeamName is null
                ? _theme.Muted(Pad("free agent", 16))
                : Markup.Escape(Pad(Fit(_theme, candidate.TeamName, 15), 16))) +
            PadMarkup(_theme.Header(Rating(candidate)) + " " + Delta(delta), 10) +
            (candidate.CanTalk ? Markup.Escape(Pad(Wants(candidate), 12)) : _theme.Warning(Pad(Wants(candidate), 12))) +
            (candidate.TeamName is null ? _theme.Muted("-") : _theme.Warning(CarPartsRenderer.Money(candidate.ReleaseFee)));
    }
}
