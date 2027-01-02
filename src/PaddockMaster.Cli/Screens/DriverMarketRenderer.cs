using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The driver market: every free agent in a list on the left, quickest first,
/// and the chosen driver's face and numbers in a card on the right, compared
/// with the drivers you have.
/// WANTS is what each driver asks now; ENTER opens talks.
/// </summary>
public sealed class DriverMarketRenderer
{
    private const int ListWidth = 43;

    /// <summary>With the inner width of a 100-column window, the list has a column that compares with your drivers.</summary>
    private const int WideWidth = 96;
    private const int WideListWidth = 62;
    public const string Hints = "LEFT/RIGHT list  UP/DOWN driver  ENTER make an offer  ESC back";
    private readonly Theme _theme;

    public DriverMarketRenderer(Theme theme)
    {
        _theme = theme;
    }

    /// <summary>The free agents in the order the list shows them: by pace, then by how good they could get.</summary>
    public static IReadOnlyList<DriverMarketSnapshot> Drivers(GameSnapshot snapshot) =>
        (snapshot.DriverMarket ?? Array.Empty<DriverMarketSnapshot>())
            .OrderByDescending(driver => driver.Pace)
            .ThenByDescending(driver => driver.Potential.Maximum)
            .ThenBy(driver => driver.Name, StringComparer.Ordinal)
            .ToArray();

    public static bool SeatsFull(GameSnapshot snapshot) => (snapshot.Team?.Drivers.Count ?? 0) >= 2;

    /// <summary>What the driver asks now: the market rate until a counter lowers it.</summary>
    public static int Asking(DriverMarketSnapshot driver) =>
        driver.AskingSalaryPerRace > 0 ? driver.AskingSalaryPerRace : driver.SuggestedSalaryPerRace;

    public static string? Advice(GameSnapshot snapshot)
    {
        if (Drivers(snapshot).Count == 0)
        {
            return "There are no free agents right now.";
        }

        return SeatsFull(snapshot)
            ? "Your seats are full: release a driver first (Team view, then ENTER)."
            : null;
    }

    /// <param name="height">Rows the screen has for the body; 0 means those of an 80x24 terminal.</param>
    public IReadOnlyList<string> Body(GameSnapshot snapshot, int selected, int width, int height = 0)
    {
        IReadOnlyList<DriverMarketSnapshot> drivers = Drivers(snapshot);
        int seats = snapshot.Team?.Drivers.Count ?? 0;
        string dot = _theme.Ascii ? "-" : "·";
        var lines = new List<string>
        {
            " " + Spread(
                _theme.Header($"DRIVER MARKET {dot} {drivers.Count} FREE AGENT{(drivers.Count == 1 ? string.Empty : "S")}"),
                _theme.Muted("SEATS ") + (seats >= 2 ? _theme.Warning($"{seats}/2") : _theme.Good($"{seats}/2")),
                width - 2),
            _theme.Muted(new string(_theme.Ascii ? '-' : '─', width))
        };

        if (drivers.Count == 0)
        {
            lines.Add(" " + _theme.Muted("Nobody is available right now. New drivers appear between seasons."));
            return lines;
        }

        selected = Math.Clamp(selected, 0, drivers.Count - 1);
        int room = (height > 0 ? height : 18) - lines.Count;
        bool wide = width >= WideWidth;
        int listWidth = wide ? WideListWidth : ListWidth;
        int? slowest = Slower(snapshot)?.Pace;
        var list = new List<string>
        {
            _theme.Muted(wide
                ? Pad("NAME", 21) + Pad("AGE", 4) + Pad("PACE", 5) + Pad("VS YOURS", 9) + Pad("POTENTIAL", 10) + "WANTS / RACE"
                : Pad("NAME", 17) + Pad("PACE", 5) + Pad("POTENTIAL", 10) + "WANTS")
        };
        list.AddRange(Scrolled(
            _theme,
            drivers.Select((driver, index) => Row(driver, index == selected, wide, listWidth, slowest)).ToArray(),
            selected,
            room - 1));

        int cardWidth = width - listWidth - 2;
        List<string> right = Card(snapshot, drivers[selected], cardWidth).ToList();
        if (Seats(snapshot, cardWidth) is { Count: > 0 } mine && right.Count + mine.Count <= room)
        {
            right.AddRange(mine);
        }

        lines.AddRange(Side(list, right, listWidth));
        return lines;
    }

    /// <summary>Your slower driver: the one a signing would replace.</summary>
    private static DriverSnapshot? Slower(GameSnapshot snapshot) =>
        snapshot.Team?.Drivers.OrderBy(own => own.Pace).FirstOrDefault();

    private string Row(DriverMarketSnapshot driver, bool selected, bool wide, int width, int? slowest)
    {
        string name = wide ? Pad(Fit(_theme, driver.Name, 20), 21) : Pad(Fit(_theme, driver.Name, 16), 17);
        string age = wide ? Pad(PeopleLayout.Age(driver.Age), 4) : string.Empty;
        string pace = Pad(driver.Pace.ToString(), 5);
        int delta = driver.Pace - (slowest ?? driver.Pace);
        string versus = wide ? Pad(slowest is null ? "-" : delta.ToString("+0;-0;="), 9) : string.Empty;
        string potential = Pad($"{driver.Potential.Minimum}-{driver.Potential.Maximum}", 10);
        string wants = driver.CanTalk ? CarPartsRenderer.Money(Asking(driver)) : TalksText.NoTalks;
        if (selected)
        {
            return _theme.Selected(Pad(name + age + pace + versus + potential + wants, width));
        }

        return Markup.Escape(name + age) + _theme.Header(pace) +
            (delta > 0 ? _theme.Good(versus) : delta < 0 ? _theme.Bad(versus) : _theme.Muted(versus)) +
            Markup.Escape(potential) + (driver.CanTalk ? Markup.Escape(wants) : _theme.Warning(wants));
    }

    /// <summary>Your own drivers in the same figures, for a window tall enough to hold them under the card.</summary>
    private IReadOnlyList<string> Seats(GameSnapshot snapshot, int width)
    {
        if (snapshot.Team is not { Drivers.Count: > 0 } team)
        {
            return Array.Empty<string>();
        }

        var body = new List<string>();
        foreach (DriverSnapshot driver in team.Drivers)
        {
            DriverContractSnapshot? contract = team.DriverContracts?.FirstOrDefault(item => item.DriverName == driver.Name);
            body.Add(_theme.Header(Fit(_theme, driver.Name, width - 4)));
            body.Add(Markup.Escape(Fit(_theme, $"Pace {driver.Pace}, potential {driver.Potential.Minimum}-{driver.Potential.Maximum}", width - 4)));
            if (contract is not null)
            {
                body.Add(Markup.Escape(Fit(
                    _theme,
                    $"{CarPartsRenderer.Money(contract.SalaryPerRace)} / race, {TeamViewRenderer.Deal(contract)}",
                    width - 4)));
            }
        }

        return Box(_theme, _theme.Header("YOUR DRIVERS"), body, width);
    }

    private IReadOnlyList<string> Card(GameSnapshot snapshot, DriverMarketSnapshot driver, int width)
    {
        int inner = width - 4;
        (IReadOnlyList<string> face, int faceWidth) = Faces.Block(_theme, driver.Name, outfit: Outfit.RaceSuit);
        int infoWidth = Math.Max(6, inner - faceWidth - 1);
        int split = driver.Name.IndexOf(' ');
        string firstName = split > 0 ? driver.Name[..split] : driver.Name;
        string lastName = split > 0 ? driver.Name[(split + 1)..] : string.Empty;
        string[] info =
        {
            _theme.Header(Fit(_theme, firstName, infoWidth)),
            _theme.Header(Fit(_theme, lastName, infoWidth)),
            string.Empty,
            _theme.Muted("PACE ") + _theme.Header(driver.Pace.ToString()),
            _theme.Muted("POTENTIAL"),
            _theme.Header($"{driver.Potential.Minimum}-{driver.Potential.Maximum}"),
            Markup.Escape(Fit(_theme, CarPartsRenderer.Money(Asking(driver)), infoWidth)),
            _theme.Muted("/ race")
        };

        var body = new List<string>();
        for (int row = 0; row < face.Count; row++)
        {
            body.Add(face[row] + " " + (row < info.Length ? info[row] : string.Empty));
        }

        body.Add(string.Empty);
        foreach (DriverSnapshot own in snapshot.Team?.Drivers ?? Array.Empty<DriverSnapshot>())
        {
            int delta = driver.Pace - own.Pace;
            string change = delta > 0 ? _theme.Good($"+{delta}") : delta < 0 ? _theme.Bad(delta.ToString()) : _theme.Muted("same");
            body.Add(Markup.Escape($"vs {Fit(_theme, own.Name, inner - 13)}: ") + change + Markup.Escape(" pace"));
        }

        // The card is narrow: once talks have started, the offers left replace "make an".
        string offer = driver.OffersLeft < NegotiationRules.Patience
            ? $"ENTER: offer ({driver.OffersLeft} left)"
            : "ENTER: make an offer";
        body.Add(TalksText.Closed(driver.ClosedReason, driver.ClosedRaces) is string closed
            ? _theme.Warning(Fit(_theme, closed, inner))
            : SeatsFull(snapshot)
                ? _theme.Warning(Fit(_theme, "Seats full: release first", inner))
                : _theme.Good(Fit(_theme, offer, inner)));
        return Box(_theme, _theme.Header("FREE AGENT") + (driver.Age > 0 ? _theme.Muted($" {driver.Age}") : string.Empty), body, width);
    }
}
