using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class RacePanelRenderingTests
{
    [Fact]
    public void PanelsRenderProvidedOwnCarStrategyAndBattleData()
    {
        var console = new TestConsole()
            .Width(220)
            .Height(70);
        var ownCar = new OwnCarView(
            "Driver One",
            TyreCompound.Medium,
            14,
            new CornerValues(62, 58, 49, 51),
            new CornerValues(102, 99, 97, 98),
            84.5,
            1.2,
            1.84,
            "STD",
            78,
            "ATTACK",
            "Neutral",
            92,
            81,
            88,
            101.5,
            82.4,
            93.2,
            2,
            "HARD -> SOFT",
            "OBEY",
            "CALM",
            new EstimatedValueView("L27-L30", "2 laps", EstimateConfidence.Medium),
            new EstimatedValueView("+1.2 laps", "0.2 laps", EstimateConfidence.High));
        var view = CreateRaceView() with
        {
            OwnCars = new[] { ownCar },
            Strategy = new RaceStrategyView(
                new EstimatedValueView("L25-L28", "1 lap", EstimateConfidence.Medium),
                TyreCompound.Hard,
                1,
                new EstimatedValueView("P11", "1 position", EstimateConfidence.Low),
                "MED",
                new EstimatedValueView("20s", "2s", EstimateConfidence.Medium),
                new[]
                {
                    new RivalPitProjectionView(
                        "Rival Driver",
                        new EstimatedValueView("+0.6s", "0.2s", EstimateConfidence.Medium),
                        new EstimatedValueView("-0.3s", "0.1s", EstimateConfidence.Low))
                }),
            Battles = new[]
            {
                new BattleTargetView(
                    BattleTargetRelation.Ahead,
                    "Driver Ahead",
                    "1.9",
                    "0.15",
                    new EstimatedValueView("5 laps", "1 lap", EstimateConfidence.Medium),
                    new EstimatedValueView("35%", "10%", EstimateConfidence.Low)),
                new BattleTargetView(
                    BattleTargetRelation.Behind,
                    "Driver Behind",
                    "2.3",
                    "0.05",
                    null,
                    new EstimatedValueView("10%", "5%", EstimateConfidence.Low))
            }
        };

        console.Write(new PitWallScreenRenderer(new Theme(noColor: true)).Build(
            view,
            console.Profile.Width,
            console.Profile.Height,
            speedMultiplier: 2));

        Assert.Contains("Driver One", console.Output);
        Assert.Contains("62.0%", console.Output);
        Assert.Contains("102.0°C", console.Output);
        Assert.Contains("84.5 kg", console.Output);
        Assert.Contains("78%", console.Output);
        Assert.Contains("~L27-L30", console.Output);
        Assert.Contains("±2 laps", console.Output);
        Assert.Contains("~P11", console.Output);
        Assert.Contains("~35%", console.Output);
        Assert.Contains("UNDERCUT", console.Output);
        Assert.Contains("AHEAD Driver Ahead", console.Output);
        Assert.Contains("BEHIND Driver Behind", console.Output);
    }

    [Fact]
    public void PanelsShowPlaceholdersForUnavailableViewData()
    {
        var console = new TestConsole()
            .Width(220)
            .Height(70);
        var view = CreateRaceView() with
        {
            OwnCars = new[]
            {
                new OwnCarView(
                    "Driver",
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null)
            },
            Strategy = new RaceStrategyView(
                null,
                null,
                null,
                null,
                null,
                null,
                null),
            Battles = new[]
            {
                new BattleTargetView(
                    BattleTargetRelation.Ahead,
                    "Rival",
                    null,
                    null,
                    null,
                    null)
            }
        };

        console.Write(new PitWallScreenRenderer(new Theme(noColor: true)).Build(
            view,
            console.Profile.Width,
            console.Profile.Height));

        Assert.Contains("TYRE -- --", console.Output);
        Assert.Contains("FUEL -- / --", console.Output);
        Assert.Contains("CLIFF --", console.Output);
        Assert.Contains("WINDOW --", console.Output);
        Assert.Contains("INT --", console.Output);
        Assert.Contains("CHANCE --", console.Output);
        Assert.DoesNotContain("--L", console.Output);
    }

    private static RaceView CreateRaceView()
    {
        return new RaceView(
            12,
            24,
            TimeSpan.FromMinutes(35),
            RaceSessionPhase.Racing,
            RaceFlagState.Green,
            true);
    }
}
