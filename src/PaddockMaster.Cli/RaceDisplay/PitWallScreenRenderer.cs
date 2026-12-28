using System.Globalization;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Iso;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay;

public sealed partial class PitWallScreenRenderer
{
    private readonly Theme _theme;

    public PitWallScreenRenderer(Theme theme)
    {
        _theme = theme;
        _isoMap = new IsoRaceMap(theme.Pixels);
    }

    public IRenderable Build(
        RaceView view,
        int width,
        int height,
        int speedMultiplier = 1,
        PitWallScreenFocus focus = PitWallScreenFocus.PitWall,
        int reservedRows = 0)
    {
        // The size is judged for the whole terminal, then the view is drawn in
        // the rows left once a caller (the tutorial card) has kept some for itself.
        bool fits = PitWallLayoutSelector.Fits(width, height);
        height -= reservedRows;
        if (!fits)
        {
            return new Panel(new Markup(
                    _theme.Header("Terminal too small") + Environment.NewLine +
                    _theme.Muted("Resize to at least 80 columns by 24 rows to view the race.")))
                .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
        }

        if (view.Phase == RaceSessionPhase.Finished)
        {
            return BuildClassificationScreen(view);
        }

        return focus == PitWallScreenFocus.Map
            ? BuildMapScreen(view, width, height, speedMultiplier)
            : BuildPitWall(view, width, height, speedMultiplier);
    }

    private Panel BuildClassificationScreen(RaceView view)
    {
        if (view.Classification is not { Count: > 0 } classification)
        {
            return BuildPanel(
                "CHEQUERED FLAG - CLASSIFICATION",
                "Race finished. Classification data is unavailable.");
        }

        var table = new Table()
            .Border(TableBorder.None)
            .AddColumn(new TableColumn("POS").RightAligned())
            .AddColumn("DRIVER")
            .AddColumn("TEAM")
            .AddColumn(new TableColumn("LAPS").RightAligned())
            .AddColumn(new TableColumn("TOTAL").RightAligned())
            .AddColumn("STATUS");
        // The player's cars stand out, so where they finished is seen at once.
        HashSet<string> own = (view.TimingRows ?? Array.Empty<RaceTimingRow>())
            .Where(row => row.IsPlayerCar)
            .Select(row => row.DriverName)
            .ToHashSet(StringComparer.Ordinal);
        foreach (RaceClassificationRow row in classification.OrderBy(row => row.Position))
        {
            Func<string, string> style = own.Contains(row.DriverName) ? _theme.Header : Markup.Escape;
            table.AddRow(
                style(row.Position.ToString(CultureInfo.InvariantCulture)),
                style(row.DriverName),
                style(row.TeamName),
                row.LapsCompleted.ToString(CultureInfo.InvariantCulture),
                FormatDouble(row.TotalTimeSeconds, "s"),
                Markup.Escape(row.Status));
        }

        return new Panel(table)
            .Header(_theme.Header("CHEQUERED FLAG - CLASSIFICATION · PRESS ANY KEY"))
            .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
    }

    private static string BuildProgressBar(int currentLap, int totalLaps)
    {
        if (totalLaps <= 0)
        {
            return string.Empty;
        }

        int filled = (int)Math.Round(
            Math.Clamp(currentLap / (double)totalLaps, 0, 1) * 10,
            MidpointRounding.AwayFromZero);
        return $"[{new string('#', filled)}{new string('-', 10 - filled)}]";
    }

    private static string FormatNumber(int? value)
    {
        return value?.ToString(CultureInfo.InvariantCulture) ?? "--";
    }

    private static string FormatDouble(double? value, string suffix)
    {
        return value is null
            ? "--"
            : $"{value.Value.ToString("0.0", CultureInfo.InvariantCulture)}{suffix}";
    }

    private Panel BuildPanel(string title, string body)
    {
        return new Panel(new Markup(_theme.Muted(body)))
            .Header(_theme.Section(title))
            .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
    }

    private Panel BuildMarkupPanel(string title, string body)
    {
        return new Panel(new Markup(body))
            .Header(_theme.Section(title))
            .Border(_theme.Border)
            .BorderColor(_theme.BorderColor);
    }
}
