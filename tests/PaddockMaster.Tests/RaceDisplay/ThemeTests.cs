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
            Assert.Contains(theme.NoColor ? "[Y] Box this lap (Medium)" : " Y  Box this lap (Medium) ", bar);
            Assert.Contains(theme.NoColor ? "[N] Stay out" : " N  Stay out ", bar);
            Assert.DoesNotContain("Set Conserve pace", bar);
        }

        Assert.Equal(new[] { "Or Set Conserve pace: ENTER, Reply" }, DecisionBar.Others(decision.Answers));
        Assert.Empty(DecisionBar.Others(new[] { "Box", "Stay out" }));
    }

    /// <summary>Terminals draw bold "black" as dark grey, which cannot be read on amber.</summary>
    [Fact]
    public void QuestionsKeysAndAnswersCanBeReadInEveryTerminal()
    {
        var theme = new Theme();
        foreach (string markup in new[]
        {
            theme.Decision("x"), theme.Answer("Y", "x", yes: true), theme.Answer("N", "x", yes: false), theme.Key("x"), theme.TutorialHeading("x")
        })
        {
            foreach (Match style in Regex.Matches(markup, @"\[bold ([^\]]+)\]"))
            {
                int[][] colours = Regex.Matches(style.Groups[1].Value, @"rgb\((\d+),(\d+),(\d+)\)")
                    .Select(match => match.Groups.Values.Skip(1).Select(group => int.Parse(group.Value)).ToArray()).ToArray();
                Assert.Equal(2, colours.Length);
                double[] light = colours.Select(colour => Luminance(colour) + 0.05).Order().ToArray();
                Assert.True(light[1] / light[0] >= 7, markup);
            }
        }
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
