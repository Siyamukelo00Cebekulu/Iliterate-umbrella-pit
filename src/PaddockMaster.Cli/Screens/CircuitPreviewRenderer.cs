using System.Globalization;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The circuit guide for the next round: the map with its corners, what the
/// track asks of the car, the weekend forecast, and how far the weekend has
/// got. Lines of markup, each exactly the page width.
/// </summary>
public sealed class CircuitPreviewRenderer
{
    public const int MapWidth = 40;
    private readonly Theme _theme;

    public CircuitPreviewRenderer(Theme theme)
    {
        _theme = theme;
    }

    public IReadOnlyList<string> Lines(
        Circuit circuit,
        int round,
        int rounds,
        int laps,
        IReadOnlyList<SessionForecast> forecast,
        WeekendState? weekend,
        string playerTeam,
        int width = 76)
    {
        CircuitProfile profile = circuit.Character;
        var lines = new List<string>
        {
            TextBlocks.Spread(
                _theme.Header($"ROUND {round} OF {rounds} · {circuit.Name.ToUpperInvariant()} · {circuit.Country.ToUpperInvariant()}"),
                _theme.Muted(string.Create(CultureInfo.InvariantCulture, $"{profile.LengthKm:0.0} km · {laps} laps")),
                width)
        };

        IReadOnlyList<string> map = TextBlocks.Box(
            _theme,
            _theme.Header("TRACK"),
            TrackMaps.Render(_theme, TrackMaps.For(circuit.Code), MapWidth - 4, 13).ToArray(),
            MapWidth);
        int sideWidth = width - MapWidth - 2;
        IReadOnlyList<string> character = TextBlocks.Box(_theme, _theme.Header("CHARACTER"), Character(profile, sideWidth - 4), sideWidth);
        IReadOnlyList<string> weather = TextBlocks.Box(_theme, _theme.Header("FORECAST"), Forecast(forecast, sideWidth - 4), sideWidth);
        lines.AddRange(TextBlocks.Side(map, character.Concat(weather).ToArray(), MapWidth)
            .Select(line => TextBlocks.PadMarkup(line, width)));
        lines.AddRange(Weekend(weekend, playerTeam, width));
        return lines.Select(line => TextBlocks.PadMarkup(line, width)).ToArray();
    }

    private IReadOnlyList<string> Character(CircuitProfile profile, int width)
    {
        double total = profile.Sectors.Sum(sector => sector.Share);
        double Mix(Func<CircuitSector, double> weight) =>
            profile.Sectors.Sum(sector => weight(sector) * sector.Share) / Math.Max(0.0001, total);

        // The four corner types share the lap; scale them so the biggest fills the bar.
        double[] mix =
        {
            Mix(sector => sector.StraightWeight),
            Mix(sector => sector.FastWeight),
            Mix(sector => sector.SlowWeight),
            Mix(sector => sector.BrakingWeight)
        };
        double top = Math.Max(0.0001, mix.Max());
        int Share(double value) => (int)Math.Round(value / top * 90);
        int Multiplier(double value) => (int)Math.Round(Math.Clamp((value - 0.5) / 1.0, 0, 1) * 100);
        (string Name, int Percent)[] rows =
        {
            ("Straights", Share(mix[0])),
            ("Fast corners", Share(mix[1])),
            ("Slow corners", Share(mix[2])),
            ("Braking", Share(mix[3])),
            ("Tyre stress", Multiplier(profile.TyreStress)),
            ("Fuel demand", Multiplier(profile.FuelDemand)),
            ("Heat", Multiplier(profile.Heat)),
            ("Overtaking", Multiplier(profile.OvertakingEase))
        };
        int bar = Math.Max(4, width - 14);
        return rows.Select(row => Markup.Escape(TextBlocks.Pad(row.Name, 13)) + " " + _theme.PercentBar(row.Percent, bar)).ToArray();
    }

    private IReadOnlyList<string> Forecast(IReadOnlyList<SessionForecast> forecast, int width)
    {
        if (forecast.Count == 0)
        {
            return new[] { _theme.Muted("No forecast yet.") };
        }

        return forecast.Select(session =>
        {
            string kind = session.PeakRain < 0.1 ? "dry"
                : session.WetShare >= 0.5 ? "wet"
                : session.WetShare < 0.2 ? "showers"
                : "damp";
            string sky = kind == "dry" ? _theme.Good(TextBlocks.Pad(kind, 8)) : _theme.Warning(TextBlocks.Pad(kind, 8));
            string rain = session.PeakRain < 0.1 ? string.Empty : $"rain {(int)Math.Round(session.PeakRain * 100)}%";
            return Markup.Escape(TextBlocks.Pad(session.Session, 11)) + " " + sky + " " + Markup.Escape(TextBlocks.Fit(_theme, rain, width - 21));
        }).ToArray();
    }

    private IReadOnlyList<string> Weekend(WeekendState? weekend, string playerTeam, int width)
    {
        string done = _theme.Ascii ? "[x]" : "■";
        string open = _theme.Ascii ? "[ ]" : "□";
        string next = _theme.Ascii ? ">" : "▶";
        bool practiced = weekend?.PracticeDone == true;
        bool qualified = weekend?.Grid is not null;
        string Step(bool finished, bool current, string name) => finished
            ? _theme.Good($"{done} {name}")
            : current ? _theme.Header($"{next} {name}") : _theme.Muted($"{open} {name}");
        string steps = _theme.Muted("WEEKEND  ") +
            Step(practiced, !practiced && !qualified, "PRACTICE") + "  " +
            Step(qualified, practiced && !qualified, "QUALIFYING") + "  " +
            Step(false, qualified, "RACE");

        var notes = new List<string>();
        if (weekend is not null && practiced)
        {
            notes.Add("setup " + string.Join(" / ", weekend.Cars.Select(car => $"{car.Setup}%")));
            IEnumerable<string> life = (weekend.Readings ?? Array.Empty<TyreReading>())
                .Where(reading => reading.LapsOfLife is not null)
                .Select(reading => $"{reading.Compound.ToString()[0]} {reading.LapsOfLife}L");
            if (life.Any())
            {
                notes.Add("tyre life " + string.Join(" ", life));
            }
        }

        if (weekend?.Grid is { } grid)
        {
            notes.Add("grid " + string.Join(" and ", grid.Where(slot => slot.TeamName == playerTeam).Select(slot => $"P{slot.Position}")));
        }

        string detail = notes.Count == 0
            ? _theme.Muted("Practice builds setup and learns the tyres; qualifying sets the grid.")
            : Markup.Escape(TextBlocks.Fit(_theme, string.Join(" · ", notes), width));
        return new[] { steps, detail };
    }
}
