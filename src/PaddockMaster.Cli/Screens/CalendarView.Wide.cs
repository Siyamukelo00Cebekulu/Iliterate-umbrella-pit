using System.Globalization;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The Calendar tab in a large window (design board 42): the season and how it
/// suits the car on the left; the circuit's map, what it asks for, the car
/// there and the team's record on the right. Smaller windows close the gaps
/// first and then drop the boxes under the map one at a time.
/// </summary>
public sealed partial class CalendarView
{
    private const int LeftWidth = 57;
    private const int LeastRightWidth = 45;
    private const int DetailHeight = 12;
    private const int DetailWidth = 31;
    private const int LeastMapRows = 7;

    private static bool HasRoom(CalendarSnapshot season, int width, int height) =>
        width >= LeftWidth + 2 + LeastRightWidth &&
        height >= Math.Max(season.Rows.Count + 3, DetailHeight + LeastMapRows + 3);

    private IReadOnlyList<string> Wide(
        IReadOnlyList<CalendarSnapshot> seasons,
        int seasonIndex,
        int roundIndex,
        int width,
        int height,
        IReadOnlyList<CircuitOutlookSnapshot> outlook)
    {
        CalendarRow row = seasons[seasonIndex].Rows[roundIndex];
        bool current = seasonIndex == seasons.Count - 1;
        // An older season is read with today's car: its circuits are found by name.
        CircuitOutlookSnapshot? here = outlook.FirstOrDefault(item => item.Name == row.Circuit);

        IReadOnlyList<string> Season(bool roomy) => SeasonBox(seasons, seasonIndex, roundIndex, roomy);
        IReadOnlyList<string> Suits(bool roomy) => SuitsBox(outlook, here, roomy);
        IReadOnlyList<string>[] options =
        {
            Season(true).Concat(Suits(true)).ToArray(),
            Season(false).Concat(Suits(true)).ToArray(),
            Season(false).Concat(Suits(false)).ToArray(),
            Season(true),
            Season(false)
        };
        IReadOnlyList<string> left = options.First(option => option.Count <= height || option == options[^1]);

        int rightWidth = width - LeftWidth - 2;
        IReadOnlyList<string> details = Details(row, here, outlook.Count, current, rightWidth);
        int mapRows = Math.Min(height, 43) - details.Count - 3;
        string[] right = MapBox(row, here, rightWidth, mapRows).Concat(details).ToArray();
        return Enumerable.Range(0, Math.Max(left.Count, right.Length))
            .Select(line => PadMarkup(line < left.Count ? left[line] : string.Empty, LeftWidth) + "  " +
                (line < right.Length ? right[line] : string.Empty))
            .ToArray();
    }

    // ---- The season ------------------------------------------------------

    private IReadOnlyList<string> SeasonBox(IReadOnlyList<CalendarSnapshot> seasons, int seasonIndex, int roundIndex, bool roomy)
    {
        static string Row(string round, string code, string circuit, string country, string laps, string rain, string you, string points) =>
            Pad(round, 4) + Pad(code, 4) + Pad(circuit, 13) + Pad(country, 10) +
            laps.PadLeft(4) + rain.PadLeft(5) + you.PadLeft(9) + points.PadLeft(4);

        CalendarSnapshot season = seasons[seasonIndex];
        var body = new List<string> { _theme.Muted(Row("RND", "", "CIRCUIT", "COUNTRY", "LAPS", "RAIN", "YOU", "PTS")) };
        foreach ((CalendarRow row, int index) in season.Rows.Select((row, index) => (row, index)))
        {
            string you = row.Status switch
            {
                CalendarStatus.Next => "NEXT",
                CalendarStatus.Done when row.PlayerFinishes.Count > 0 => string.Join(" ", row.PlayerFinishes),
                CalendarStatus.Done => "DONE",
                _ => "-"
            };
            string text = Row(
                $"R{row.Round}",
                row.Code,
                Fit(_theme, row.Circuit, 12),
                Fit(_theme, row.Country, 9),
                $"{row.LapCount}",
                Percent(SeasonCalendar.Find(row.Circuit).Character.RainChance),
                Fit(_theme, you, 8),
                row.Status == CalendarStatus.Done && row.PlayerPoints is int points ? $"{points}" : "-");
            if (roomy)
            {
                body.Add(string.Empty);
            }

            body.Add(index == roundIndex ? _theme.Selected(text)
                : row.Status == CalendarStatus.Next ? _theme.Header(text)
                : row.Status == CalendarStatus.Done ? Markup.Escape(text)
                : _theme.Lit(text));
        }

        string total = season.IsPreview ? "preview" : season.PlayerPointsTotal == 1 ? "1 point" : $"{season.PlayerPointsTotal} points";
        string title = seasons.Count == 1
            ? _theme.Header("SEASON") + " " + _theme.Muted(total)
            : _theme.Header($"SEASON {seasonIndex + 1} OF {seasons.Count}") + " " + _theme.Muted(total) +
                (seasonIndex > 0 ? _theme.Muted(_theme.Ascii ? "  ^ older" : "  ▲ older") : string.Empty) +
                (seasonIndex < seasons.Count - 1 ? _theme.Muted(_theme.Ascii ? "  v newer" : "  ▼ newer") : string.Empty);
        return Box(_theme, title, body, LeftWidth);
    }

    private IReadOnlyList<string> SuitsBox(IReadOnlyList<CircuitOutlookSnapshot> outlook, CircuitOutlookSnapshot? here, bool roomy)
    {
        const int barWidth = 28;
        var body = new List<string>();
        if (roomy)
        {
            body.Add(string.Empty);
        }

        foreach (CircuitOutlookSnapshot circuit in outlook)
        {
            bool chosen = circuit == here;
            string name = Pad(circuit.Name, 13);
            body.Add(
                (chosen ? _theme.Header(_theme.Ascii ? "> " : "▶ ") + _theme.Header(name) : "  " + Markup.Escape(name)) +
                SuitInk(circuit.Suit)(_theme.PercentBar(circuit.Fit, barWidth)) +
                (chosen ? _theme.Header($" {circuit.Fit,2}") : $" {circuit.Fit,2}") +
                _theme.Muted("  " + CarViewRenderer.DemandWord(circuit.Demand)));
        }

        if (roomy)
        {
            body.Add(string.Empty);
        }

        body.Add(string.Empty);
        IEnumerable<string> Names(CircuitSuit suit) => outlook
            .Where(circuit => circuit.Suit == suit)
            .OrderBy(circuit => suit == CircuitSuit.Good ? circuit.FitRank : -circuit.FitRank)
            .Select(circuit => circuit.Name);
        string good = Listed(Names(CircuitSuit.Good));
        const string tip = ": chase points here.";
        body.Add(_theme.Good("Good") + "  " + _theme.Muted(good + (good.Length + tip.Length <= LeftWidth - 10 ? tip : ".")));
        body.Add(_theme.Bad("Weak") + "  " + _theme.Muted($"{Listed(Names(CircuitSuit.Weak))}."));
        if (roomy)
        {
            body.Add(string.Empty);
            string[] plan = here is null ? Array.Empty<string>() : PartPlan(here);
            body.Add(_theme.Muted(plan.ElementAtOrDefault(0) ?? string.Empty));
            body.Add(_theme.Muted(plan.ElementAtOrDefault(1) ?? string.Empty));
        }

        return Box(_theme, _theme.Header("HOW THE SEASON SUITS YOUR CAR") + _theme.Muted(" out of 100"), body, LeftWidth);
    }

    /// <summary>What can still be on the car before this race, in at most two lines.</summary>
    private static string[] PartPlan(CircuitOutlookSnapshot here) => here switch
    {
        { RacesBefore: null } => new[] { $"{here.Name} has been run this season." },
        { PartInTime: { Building: true } part } => new[]
        {
            $"The new {PartWord(part)} ({part.Spec}) on its way will be",
            $"ready in time for {here.Name}."
        },
        { PartInTime: { } part } => new[]
        {
            $"{(part.PartName is "Suspension" or "Brakes" or "Cooling" or "ERS" ? "New" : "A new")} {PartWord(part)} ({CarPartsRenderer.Money(part.Cost)}, {Races(part.BuildRaces)}) would be ready in",
            $"time for {here.Name} if you start it now."
        },
        _ => new[] { $"No new part can be ready in time for {here.Name}." }
    };

    private static string PartWord(PartInTimeSnapshot part) =>
        part.PartName == part.PartName.ToUpperInvariant() ? part.PartName : part.PartName.ToLowerInvariant();

    // ---- The circuit -----------------------------------------------------

    private IReadOnlyList<string> MapBox(CalendarRow row, CircuitOutlookSnapshot? here, int width, int rows)
    {
        Circuit circuit = SeasonCalendar.Find(row.Circuit);
        int inner = width - 4;
        IReadOnlyList<CircuitSector> sectors = circuit.Character.Sectors;
        double total = sectors.Sum(sector => sector.Share);
        double[] ends = sectors
            .Select((_, index) => sectors.Take(index + 1).Sum(sector => sector.Share) / total)
            .SkipLast(1)
            .ToArray();
        var body = TrackMaps.RenderSectors(_theme, TrackMaps.For(circuit.Code), inner, rows, ends).ToList();

        string distance = string.Create(CultureInfo.InvariantCulture, $"{circuit.Character.LengthKm:0.0} km · {row.LapCount} laps") +
            (here is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" · {here.DistanceKm:0} km"));
        string legend = string.Join("   ", sectors.Select((sector, index) =>
            string.Concat(Enumerable.Repeat(TrackMaps.SectorInk(_theme, index + 1, '━'), 2)) + _theme.Muted($" S{index + 1} {sector.Name}")));
        string right = _theme.Header(distance);
        string shortLegend = string.Join("  ", sectors.Select((_, index) =>
            string.Concat(Enumerable.Repeat(TrackMaps.SectorInk(_theme, index + 1, '━'), 2)) + _theme.Muted($" S{index + 1}")));
        string key = new[] { legend, shortLegend, string.Empty }.First(text => Visible(text) + 2 + distance.Length <= inner || text.Length == 0);
        body.Add(Spread(key, right, inner));
        return Box(_theme, _theme.Header($"R{row.Round} {circuit.Name.ToUpperInvariant()}") + " " + _theme.Muted(circuit.Country), body, width);
    }

    /// <summary>The boxes under the map: all three, or the car and the record, or the record alone.</summary>
    private IReadOnlyList<string> Details(CalendarRow row, CircuitOutlookSnapshot? here, int rounds, bool current, int width)
    {
        if (here is null)
        {
            return Record(row, null, current, width);
        }

        var boxes = new List<Func<int, IReadOnlyList<string>>> { inner => Record(row, here, current, inner) };
        if (width >= DetailWidth * 2 + 1)
        {
            boxes.Insert(0, inner => CarHere(here, rounds, inner));
        }

        if (width >= DetailWidth * 3 + 2)
        {
            boxes.Insert(0, inner => Asks(here, inner));
        }

        // Columns left over go to the first boxes, one each.
        int room = width - (boxes.Count - 1);
        IReadOnlyList<string>[] drawn = boxes
            .Select((box, index) => box(room / boxes.Count + (index < room % boxes.Count ? 1 : 0)))
            .ToArray();
        return Enumerable.Range(0, DetailHeight).Select(line => string.Join(' ', drawn.Select(box => box[line]))).ToArray();
    }

    private IReadOnlyList<string> Asks(CircuitOutlookSnapshot here, int width)
    {
        const int labelWidth = 14;
        int bar = width - 4 - labelWidth;
        var body = CircuitPreviewRenderer.DemandRows(here.Demands)
            .Select(row => Markup.Escape(Pad(row.Name, labelWidth)) +
                (row.Percent >= 60 ? _theme.Header(_theme.PercentBar(row.Percent, bar)) : _theme.Lit(_theme.PercentBar(row.Percent, bar))))
            .ToList();
        body.Add(string.Empty);
        body.Add(_theme.Muted(here.Demand switch
        {
            CarArea.Straights => "Top speed first.",
            CarArea.FastCorners => "Grip in fast corners first.",
            CarArea.SlowCorners => "Grip in slow corners first.",
            CarArea.Braking => "Strong brakes first.",
            CarArea.TyreCare => "Care for the tyres first.",
            CarArea.Reliability => "A cool, tough car first.",
            _ => "A bit of everything."
        }));
        return Box(_theme, _theme.Header("WHAT IT ASKS FOR"), body, width);
    }

    private IReadOnlyList<string> CarHere(CircuitOutlookSnapshot here, int rounds, int width)
    {
        const int labelWidth = 13;
        int bar = width - 4 - labelWidth - 8;
        List<string> body = here.Areas
            .Select(area =>
            {
                string delta = area.VersusAverage.ToString("+0;-0;0", CultureInfo.InvariantCulture).PadLeft(4);
                return Markup.Escape(Pad(CarViewRenderer.AreaName(area.Area), labelWidth)) +
                    _theme.Header(_theme.PercentBar(area.Value, bar)) +
                    $"{area.Value,4}" +
                    (area.VersusAverage > 0 ? _theme.Good(delta) : area.VersusAverage < 0 ? _theme.Bad(delta) : _theme.Muted(delta));
            })
            .ToList();
        body.Add(string.Empty);
        body.Add(_theme.Muted("Fit ") + SuitInk(here.Suit)($"{here.Fit} of 100") + _theme.Muted($", {(here.FitRank == rounds ? "the lowest" : Place(here))}"));
        body.Add(_theme.Muted("of the season. Last column:"));
        body.Add(_theme.Muted("against the average car."));
        return Box(_theme, _theme.Header("YOUR CAR HERE"), body, width);
    }

    private IReadOnlyList<string> Record(CalendarRow row, CircuitOutlookSnapshot? here, bool current, int width)
    {
        int inner = width - 4;
        CircuitRecordSnapshot? record = here?.Record;
        bool raced = record is { Races: > 0 };
        string Line(string label, string value) =>
            Spread(raced ? Markup.Escape(label) : _theme.Muted(label), raced ? _theme.Header(value) : _theme.Muted(value), inner);
        string finishes = row.PlayerFinishes.Count == 0 ? "-" : string.Join(" ", row.PlayerFinishes);
        string points = row.PlayerPoints is int value ? $" · {value} pts" : string.Empty;
        var body = new List<string>
        {
            row.Status == CalendarStatus.Done
                ? _theme.Muted("Result  ") + Finish(row, Fit(_theme, finishes + points, inner - 8))
                : _theme.Header(row.Status == CalendarStatus.Next ? "Next race" : raced ? "Not raced yet this season" : "Not raced yet"),
            string.Empty,
            Line("Best finish", record?.BestFinish is int best ? $"P{best}" : raced ? "DNF" : "-"),
            // Grids are kept for the season in progress only.
            Line("Best grid", record?.BestGrid is int grid ? $"P{grid}" : raced ? "not kept" : "-"),
            Line("Points", raced ? $"{record!.Points}" : "-"),
            Line(row.Status == CalendarStatus.Done ? "Winner" : "Last winner", Fit(_theme, (row.Winner ?? record?.LastWinner) ?? "-", inner - 13)),
            string.Empty,
            Spread(_theme.Muted("Rain here"), _theme.Header($"{Percent(SeasonCalendar.Find(row.Circuit).Character.RainChance)} chance"), inner),
            string.Empty,
            _theme.Muted(row.Status == CalendarStatus.Done
                ? current ? "ENTER for the race summary." : string.Empty
                : raced ? $"{Races(record!.Races)} here so far." : $"Fills in after round {row.Round}.")
        };
        return Box(_theme, _theme.Header("YOUR RESULTS HERE"), body, width);
    }

    // ---- The status line -------------------------------------------------

    /// <summary>What the round under the cursor means for the car; sentences that don't fit a narrow window are left out.</summary>
    public static string? Advice(IReadOnlyList<CalendarSnapshot> seasons, int selected, IReadOnlyList<CircuitOutlookSnapshot> outlook)
    {
        if (seasons.Count == 0)
        {
            return null;
        }

        (int seasonIndex, int roundIndex) = Locate(seasons, selected);
        CalendarRow row = seasons[seasonIndex].Rows[roundIndex];
        if (outlook.FirstOrDefault(item => item.Name == row.Circuit) is not CircuitOutlookSnapshot here)
        {
            return null;
        }

        if (row.Status == CalendarStatus.Done)
        {
            return $"{row.Circuit}: you finished {(row.PlayerFinishes.Count == 0 ? "nowhere" : string.Join(" and ", row.PlayerFinishes))}." +
                (seasonIndex == seasons.Count - 1 ? " ENTER for the race summary." : string.Empty);
        }

        string all = Number(outlook.Count);
        string need = here.Demand switch
        {
            CarArea.Straights => "it needs top speed",
            CarArea.FastCorners => "it needs grip in fast corners",
            CarArea.SlowCorners => "it needs grip in slow corners",
            CarArea.Braking => "it needs strong brakes",
            CarArea.TyreCare => "it is hard on tyres",
            CarArea.Reliability => "it runs hot",
            _ => "it needs a balanced car"
        };
        string first = here.FitRank == outlook.Count ? $"{here.Name} suits your car least of all {all}: {need}."
            : here.FitRank == 1 ? $"{here.Name} suits your car best of all {all}: chase points there."
            : $"{here.Name} is {Place(here)} of {all} for your car: {need}.";
        return first + here.RacesBefore switch
        {
            0 => " It is the next race.",
            1 => " One race to improve it.",
            int races => $" {Capital(Number(races))} races to improve it.",
            null => string.Empty
        };
    }

    // ---- Words -----------------------------------------------------------

    private Func<string, string> SuitInk(CircuitSuit suit) => suit switch
    {
        CircuitSuit.Good => _theme.Good,
        CircuitSuit.Weak => _theme.Bad,
        _ => _theme.Header
    };

    private static string Place(CircuitOutlookSnapshot here) => here.FitRank switch
    {
        1 => "the best",
        2 => "2nd best",
        3 => "3rd best",
        _ => $"{here.FitRank}th best"
    };

    private static string Percent(double share) => $"{(int)Math.Round(share * 100)}%";

    private static string Races(int races) => races == 1 ? "1 race" : $"{races} races";

    private static string Number(int value) =>
        value is >= 0 and <= 10
            ? new[] { "no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten" }[value]
            : value.ToString(CultureInfo.InvariantCulture);

    private static string Capital(string word) => char.ToUpperInvariant(word[0]) + word[1..];

    private static string Listed(IEnumerable<string> names)
    {
        string[] all = names.ToArray();
        return all.Length < 2 ? string.Concat(all) : string.Join(", ", all[..^1]) + " and " + all[^1];
    }
}
