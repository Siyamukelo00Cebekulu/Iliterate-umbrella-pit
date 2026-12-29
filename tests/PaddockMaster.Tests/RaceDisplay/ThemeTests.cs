using System.Text.RegularExpressions;
using PaddockMaster.Cli.RaceDisplay;
using Spectre.Console;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class ThemeTests
{
    [Fact]
    public void BarsAreHalfALineHighSoStackedOnesNeverMerge()
    {
        Assert.Equal("▄▄▄▁▁", new Theme().PercentBar(60, 5));
        Assert.Equal("###--", new Theme(ascii: true).PercentBar(60, 5));
    }

    [Theory]
    // A black terminal, VS Code's dark one, and the player's own row in a table.
    [InlineData(0, 0, 0)]
    [InlineData(30, 30, 30)]
    [InlineData(51, 39, 15)]
    public void QuietTextCanStillBeRead(int red, int green, int blue)
    {
        int[] ink = Regex.Match(new Theme().Muted("x"), @"rgb\((\d+),(\d+),(\d+)\)").Groups.Values
            .Skip(1).Select(group => int.Parse(group.Value)).ToArray();

        double contrast = (Luminance(ink[0], ink[1], ink[2]) + 0.05) / (Luminance(red, green, blue) + 0.05);

        Assert.True(contrast >= 4.5, $"{contrast:0.00}");
    }

    [Theory]
    [InlineData(78)]
    [InlineData(124)]
    [InlineData(218)]
    public void TheDecisionBarFillsItsWidthAndKeepsTheKeys(int width)
    {
        var decision = new DecisionView(
            "CAR 1",
            "Save fuel? We are short by 1.2 laps at this pace, and a stop costs more than it saves.",
            new[] { "Box this lap (Medium)", "Set Conserve pace", "Stay out" });
        foreach (Theme theme in new[] { new Theme(), new Theme(noColor: true), new Theme(noColor: true, ascii: true) })
        {
            string bar = Markup.Remove(DecisionBar.Draw(theme, decision, width));

            Assert.Equal(width, bar.Length);
            Assert.Contains("Save fuel?", bar);
            Assert.Contains("Y Box this lap (Medium)", bar);
            Assert.Contains("N Stay out", bar);
            Assert.Equal(width > 78, bar.Contains("radio 2 Set Conserve pace"));
        }

        Assert.Equal(new[] { "radio 2 Set Conserve pace" }, DecisionBar.Typed(decision.Answers));
    }

    private static double Luminance(params int[] colour)
    {
        double[] linear = colour
            .Select(value => value / 255d)
            .Select(value => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4))
            .ToArray();
        return 0.2126 * linear[0] + 0.7152 * linear[1] + 0.0722 * linear[2];
    }
}
