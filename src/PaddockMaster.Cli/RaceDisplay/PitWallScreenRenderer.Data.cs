using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay;

/// <summary>
/// The DATA screen (F3): everything the map leaves out, on one screen.
/// Strategy and battles share the top row, telemetry and weather with race
/// control the bottom. Strategy and battle lines are cut to their panel's
/// width; whatever still does not fit stops at the panel's bottom border.
/// </summary>
public sealed partial class PitWallScreenRenderer
{
    private Layout BuildDataGrid(RaceView view, int width, int height)
    {
        int topHeight = Math.Max(3, height / 2);
        int bottomHeight = Math.Max(3, height - topHeight);
        int leftWidth = width / 2;
        int leftInner = leftWidth - PanelChrome;
        int rightInner = width - leftWidth - PanelChrome;

        var grid = new Layout("Data").SplitRows(
            new Layout("DataTop").Size(topHeight),
            new Layout("DataBottom").Size(bottomHeight));
        grid["DataTop"].SplitColumns(
            new Layout("DataStrategy").Size(leftWidth),
            new Layout("DataBattle"));
        grid["DataBottom"].SplitColumns(
            new Layout("DataTelemetry").Size(leftWidth),
            new Layout("DataWeather"));

        List<string> strategy = LargeStrategyLines(view.Strategy, view.Flag, leftInner);
        if (view.Strategy?.RivalProjections is { Count: > 0 })
        {
            strategy.Add(_theme.Muted(Fit("Positive UNDERCUT or OVERCUT favours your car.", leftInner)));
        }

        grid["DataStrategy"].Update(Fill(LinesPanel("STRATEGY", strategy, topHeight), topHeight));
        grid["DataBattle"].Update(Fill(
            LinesPanel("BATTLE", LargeBattleLines(view.Battles, rightInner), topHeight),
            topHeight));
        grid["DataTelemetry"].Update(Fill(BuildTelemetryPanel(view.Telemetry), bottomHeight));
        grid["DataWeather"].Update(Fill(BuildWeatherPanel(view.Weather, view.RaceControl), bottomHeight));
        return grid;
    }
}
