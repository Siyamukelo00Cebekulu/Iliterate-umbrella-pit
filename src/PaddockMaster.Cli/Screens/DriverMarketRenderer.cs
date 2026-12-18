using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The driver market: free agents in a list on the left, the chosen driver's
/// face and numbers in a card on the right, compared with your slower driver.
/// WANTS is what each driver asks now; ENTER opens talks.
/// </summary>
public sealed class DriverMarketRenderer
{
    public const int ListWidth = 43;
    public const string Hints = "UP/DOWN driver  ENTER make an offer  ESC back";
    private readonly Theme _theme;

    public DriverMarketRenderer(Theme theme)
    {
        _theme = theme;
    }

    public static IReadOnlyList<DriverMarketSnapshot> Drivers(GameSnapshot snapshot) =>
        snapshot.DriverMarket ?? Array.Empty<DriverMarketSnapshot>();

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
            ? "Your seats are full: release a driver (Drivers, ENTER) before signing one of these."
            : null;
    }

    public IReadOnlyList<string> Body(GameSnapshot snapshot, int selected, int width)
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
        int rows = 18 - lines.Count - 1;
        int first = Math.Clamp(selected - rows / 2, 0, Math.Max(0, drivers.Count - rows));
        var list = new List<string>
        {
            _theme.Muted(Pad("NAME", 20) + Pad("PACE", 6) + Pad("POT", 8) + "WANTS")
        };
        for (int index = first; index < Math.Min(drivers.Count, first + rows); index++)
        {
            list.Add(Row(drivers[index], index == selected));
        }

        int cardWidth = width - ListWidth - 2;
        lines.AddRange(Side(list, Card(snapshot, drivers[selected], cardWidth), ListWidth));
        return lines;
    }

    private string Row(DriverMarketSnapshot driver, bool selected)
    {
        string name = Pad(Fit(_theme, driver.Name, 19), 20);
        string pace = Pad(driver.Pace.ToString(), 6);
        string potential = Pad($"{driver.Potential.Minimum}-{driver.Potential.Maximum}", 8);
        string wants = driver.CanTalk ? CarPartsRenderer.Money(Asking(driver)) : TalksText.NoTalks;
        if (selected)
        {
            return _theme.Selected(Pad(name + pace + potential + wants, ListWidth));
        }

        return Markup.Escape(name) + _theme.Header(pace) + Markup.Escape(potential) +
            (driver.CanTalk ? Markup.Escape(wants) : _theme.Warning(wants));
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
            _theme.Muted("POT ") + _theme.Header($"{driver.Potential.Minimum}-{driver.Potential.Maximum}"),
            Markup.Escape(Fit(_theme, CarPartsRenderer.Money(Asking(driver)), infoWidth)),
            _theme.Muted("/ race"),
            string.Empty
        };

        var body = new List<string>();
        for (int row = 0; row < face.Count; row++)
        {
            body.Add(face[row] + " " + (row < info.Length ? info[row] : string.Empty));
        }

        body.Add(string.Empty);
        DriverSnapshot? slower = snapshot.Team?.Drivers.OrderBy(own => own.Pace).FirstOrDefault();
        if (slower is not null)
        {
            int delta = driver.Pace - slower.Pace;
            string change = delta > 0 ? _theme.Good($"+{delta}") : delta < 0 ? _theme.Bad(delta.ToString()) : _theme.Muted("=");
            body.Add(Markup.Escape($"vs {Fit(_theme, slower.Name, inner - 13)}: ") + change + Markup.Escape(" pace"));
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
        return Box(_theme, _theme.Header("FREE AGENT"), body, width);
    }
}
