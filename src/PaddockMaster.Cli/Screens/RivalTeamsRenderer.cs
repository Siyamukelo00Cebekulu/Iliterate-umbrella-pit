using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The people at one rival team at a time: its drivers, then its staff by
/// seat, with a card for the chosen one.
/// </summary>
public sealed class RivalTeamsRenderer
{
    public const string MenuLabel = "Rival teams";
    public const string Hints = "LEFT/RIGHT team  UP/DOWN person  ENTER offer (staff)  ESC back";
    private const int ListWidth = 41;
    private readonly Theme _theme;

    public RivalTeamsRenderer(Theme theme)
    {
        _theme = theme;
    }

    public static IReadOnlyList<RivalTeamSnapshot> Teams(GameSnapshot snapshot) =>
        snapshot.Rivals ?? Array.Empty<RivalTeamSnapshot>();

    public static int Step(GameSnapshot snapshot, int team, int delta)
    {
        int count = Math.Max(1, Teams(snapshot).Count);
        return (team + delta + count) % count;
    }

    /// <summary>Rows to pick from: the team's drivers, then every staff seat.</summary>
    public static int Count(GameSnapshot snapshot, int team) =>
        Team(snapshot, team) is RivalTeamSnapshot rival ? rival.Drivers.Count + StaffRules.Seats.Count : 0;

    /// <summary>The member of staff on this row; null for a driver or an empty seat.</summary>
    public static StaffCandidateSnapshot? StaffAt(GameSnapshot snapshot, int team, int row)
    {
        if (Team(snapshot, team) is not RivalTeamSnapshot rival)
        {
            return null;
        }

        int index = row - rival.Drivers.Count;
        return index < 0 || index >= StaffRules.Seats.Count ? null : Holder(rival, index);
    }

    public IReadOnlyList<string> Body(GameSnapshot snapshot, int team, int selected, int width)
    {
        if (Team(snapshot, team) is not RivalTeamSnapshot rival)
        {
            return new[] { " " + _theme.Muted("There are no rival teams yet.") };
        }

        selected = Math.Clamp(selected, 0, Count(snapshot, team) - 1);
        string left = _theme.Ascii ? "<" : "◄";
        string right = _theme.Ascii ? ">" : "►";
        string dot = _theme.Ascii ? "-" : "·";
        string standing = rival.Position is int place ? $"P{place} {dot} {rival.Points} PTS" : "NO SEASON YET";
        var lines = new List<string>
        {
            " " + Spread(
                _theme.Selected($" {left} {Fit(_theme, rival.Name.ToUpperInvariant(), 30)} {right} ") +
                    _theme.Muted($"  {team + 1}/{Teams(snapshot).Count}"),
                _theme.Muted("CONSTRUCTORS ") + _theme.Header(standing),
                width - 2)
        };

        var list = new List<string> { _theme.Muted(Pad("DRIVERS", 35) + "PACE") };
        for (int index = 0; index < rival.Drivers.Count; index++)
        {
            RivalDriverSnapshot driver = rival.Drivers[index];
            list.Add(Row($"Car {index + 1}", driver.Name, driver.Pace.ToString(), driver.Pace, index == selected));
        }

        list.Add(_theme.Muted(Pad("STAFF", 33) + "RATING"));
        for (int index = 0; index < StaffRules.Seats.Count; index++)
        {
            (string role, int seat) = StaffRules.Seats[index];
            StaffCandidateSnapshot? member = Holder(rival, index);
            list.Add(Row(
                StaffRenderer.SeatLabel(role, seat),
                member?.Name,
                member is null ? "--" : Rating(member),
                member?.ShownRating ?? 0,
                rival.Drivers.Count + index == selected));
        }

        int cardWidth = width - ListWidth - 2;
        IReadOnlyList<string> card = selected < rival.Drivers.Count
            ? DriverCard(snapshot, rival.Drivers[selected], cardWidth)
            : StaffCard(snapshot, rival, selected - rival.Drivers.Count, cardWidth);
        lines.AddRange(Side(list, card, ListWidth));
        return lines;
    }

    private static RivalTeamSnapshot? Team(GameSnapshot snapshot, int team) => Teams(snapshot).ElementAtOrDefault(team);

    private static StaffCandidateSnapshot? Holder(RivalTeamSnapshot rival, int seatIndex)
    {
        (string role, int seat) = StaffRules.Seats[seatIndex];
        return rival.Staff.FirstOrDefault(member => member.Role == role && member.Seat == seat);
    }

    private static string Rating(StaffCandidateSnapshot member) =>
        (member.Estimated ? "~" : string.Empty) + member.ShownRating;

    private string Row(string seat, string? name, string rating, int value, bool selected)
    {
        string label = " " + Pad(Fit(_theme, seat, 20), 21);
        string who = Pad(Fit(_theme, name ?? "vacant", 14), 15);
        string number = rating.PadLeft(4);
        if (selected)
        {
            return _theme.Selected(Pad(label + who + number, ListWidth));
        }

        return Markup.Escape(label) +
            (name is null ? _theme.Muted(who) : Markup.Escape(who)) +
            (name is null ? _theme.Muted(number) : value >= 80 ? _theme.Good(number) : _theme.Header(number));
    }

    private IReadOnlyList<string> DriverCard(GameSnapshot snapshot, RivalDriverSnapshot driver, int width)
    {
        int inner = width - 4;
        List<string> body = Portrait(driver.Name, 0, Outfit.RaceSuit, inner, new[]
        {
            _theme.Muted("PACE ") + _theme.Header(driver.Pace.ToString()),
            _theme.Muted(inner >= 34 ? "POTENTIAL " : "POT ") + _theme.Header($"{driver.Potential.Minimum}-{driver.Potential.Maximum}")
        });
        string dot = _theme.Ascii ? "-" : "·";
        body.Add(string.Empty);
        body.Add(_theme.Muted(Pad("SEASON", 9)) + Markup.Escape(Fit(
            _theme,
            driver.Position is int place ? $"P{place} {dot} {driver.Points} pts {dot} {driver.Wins} won" : "not started",
            inner - 9)));
        if (driver.SalaryPerRace > 0)
        {
            body.Add(_theme.Muted(Pad("PAY", 9)) + Markup.Escape(Fit(_theme, $"{CarPartsRenderer.Money(driver.SalaryPerRace)} / race", inner - 9)));
        }

        if (driver.SeasonsRemaining > 0)
        {
            body.Add(_theme.Muted(Pad("CONTRACT", 9)) + Markup.Escape(Fit(
                _theme,
                driver.SeasonsRemaining == 1 ? "ends this season" : $"{driver.SeasonsRemaining} seasons",
                inner - 9)));
        }

        body.Add(string.Empty);
        foreach (DriverSnapshot own in snapshot.Team?.Drivers ?? Array.Empty<DriverSnapshot>())
        {
            body.Add(Markup.Escape($"vs {Fit(_theme, own.Name, inner - 13)}: ") + Delta(driver.Pace - own.Pace) + Markup.Escape(" pace"));
        }

        return Box(_theme, _theme.Header("RIVAL DRIVER"), body, width);
    }

    private IReadOnlyList<string> StaffCard(GameSnapshot snapshot, RivalTeamSnapshot rival, int seatIndex, int width)
    {
        int inner = width - 4;
        (string role, int seat) = StaffRules.Seats[seatIndex];
        string title = _theme.Header(SeatTitle(role, seat));
        if (Holder(rival, seatIndex) is not StaffCandidateSnapshot member)
        {
            return Box(_theme, title, new[] { _theme.Warning("Seat empty") }, width);
        }

        List<string> body = Portrait(member.Name, member.Age, Outfit.Shirt, inner, new[]
        {
            Markup.Escape($"Age {member.Age}"),
            Markup.Escape("Rating ") + _theme.Header(Rating(member))
        });
        body.Add(string.Empty);
        body.AddRange(member.Effects.Take(3).Select(effect => Markup.Escape(Fit(_theme, effect, inner))));
        StaffSnapshot? own = snapshot.Team?.Staff.FirstOrDefault(item => item.Role == role && item.Seat == seat);
        body.Add(own is null
            ? _theme.Warning(Fit(_theme, "Your seat is empty", inner))
            : Markup.Escape($"vs {Fit(_theme, own.Name, inner - 10)}: ") + Delta(member.ShownRating - own.Rating));
        body.Add(Markup.Escape(Fit(
            _theme,
            $"Wants {CarPartsRenderer.Money(member.AskingSalary)}, fee {CarPartsRenderer.Money(member.ReleaseFee)}",
            inner)));
        body.Add(TalksText.Closed(member.ClosedReason, member.ClosedRaces) is string closed
            ? _theme.Warning(Fit(_theme, closed, inner))
            : _theme.Good(Fit(_theme, "ENTER: make an offer", inner)));
        return Box(_theme, title, body, width);
    }

    private static string SeatTitle(string role, int seat) => StaffRenderer.SeatLabel(role, seat).ToUpperInvariant();

    /// <summary>The face with the name and <paramref name="facts"/> beside it.</summary>
    private List<string> Portrait(string name, int age, Outfit outfit, int inner, IReadOnlyList<string> facts)
    {
        (IReadOnlyList<string> face, int faceWidth) = Faces.Block(_theme, name, age, outfit);
        int infoWidth = Math.Max(6, inner - faceWidth - 1);
        int split = name.IndexOf(' ');
        var info = new List<string>
        {
            _theme.Header(Fit(_theme, split > 0 ? name[..split] : name, infoWidth)),
            _theme.Header(Fit(_theme, split > 0 ? name[(split + 1)..] : string.Empty, infoWidth)),
            string.Empty
        };
        info.AddRange(facts);
        return face.Select((line, row) => line + " " + (row < info.Count ? info[row] : string.Empty)).ToList();
    }

    private string Delta(int delta) => delta > 0
        ? _theme.Warning($"+{delta}")
        : delta < 0 ? _theme.Good(delta.ToString()) : _theme.Muted("=");
}
