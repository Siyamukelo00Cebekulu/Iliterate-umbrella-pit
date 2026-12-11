using PaddockMaster.Cli;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests;

public sealed class SeasonRaceResultsRendererTests
{
    [Fact]
    public void RenderShowsClassifiedRaceResults()
    {
        var console = new TestConsole();
        RaceResult[] results =
        {
            new(2, "Apex Racing", 20, 101.5, "Finished", "Alex Driver"),
            new(1, "Northstar Racing", 20, 100.2, "Finished", "Sam Racer")
        };

        SeasonRaceResultsRenderer.Render(console, "Silverstone", results);

        Assert.Contains("Race Results - Silverstone", console.Output);
        Assert.Contains("Pts", console.Output);
        Assert.Contains("+25", console.Output);
        Assert.Contains("Driver", console.Output);
        Assert.Contains("Team", console.Output);
        Assert.Contains("Sam Racer", console.Output);
        Assert.Contains("Northstar Racing", console.Output);
        Assert.Contains("Alex Driver", console.Output);
        Assert.True(
            console.Output.IndexOf("Sam Racer", StringComparison.Ordinal) <
            console.Output.IndexOf("Alex Driver", StringComparison.Ordinal));
    }
}
