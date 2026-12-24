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
            "Driver One", TyreCompound.Medium, 14, 62, 84.5, 40, 1.2, "Rich", 78, "Attack", "Push", "box L13", CarNumber: 1);
        var view = CreateRaceView() with
        {
            SelectedCar = 1,
            OwnCars = new[] { ownCar },
            Strategy = new RaceStrategyView(
                null,
                TyreCompound.Hard,
                1,
                new EstimatedValueView("P11", null, null),
                "Heavy",
                new EstimatedValueView("20s", null, null),
                new[] { new RivalPitProjectionView("Rival Driver", new EstimatedValueView("+0.6s", null, null), new EstimatedValueView("-0.3s", null, null)) },
                Recommendation: "Box on L13 for hards.",
                Plans: new[]
                {
                    new RacePlan(
                        RacePlanKind.Pick,
                        new[] { new RacePlanStint(TyreCompound.Medium, 13, 13), new RacePlanStint(TyreCompound.Hard, 14, 24) },
                        8, 9, 0),
                    new RacePlan(RacePlanKind.StayOut, new[] { new RacePlanStint(TyreCompound.Medium, 13, 24) }, 11, 11, 4.2)
                },
                Tyres: new[] { new TyreLifeEstimate(TyreCompound.Medium, 0.12, 19) },
                PitLossSeconds: 20.4,
                WindowStartLap: 13,
                WindowEndLap: 15),
            Battles = new[]
            {
                new BattleView(1, "Driver One", TyreCompound.Medium, 14, new BattleProjection(
                    9, "Rival Ahead", 8, true, false, 0.84, new[] { 1.6, 1.2, 0.84 }, 0.38, null, 35, 15,
                    TyreCompound.Hard, 3, BattleCall.Attack))
            }
        };

        console.Write(new PitWallScreenRenderer(new Theme(noColor: true)).Build(
            view,
            console.Profile.Width,
            console.Profile.Height,
            speedMultiplier: 2));

        foreach (string text in new[]
        {
            "CAR 1 · ONE", "14L 62% worn", "84.5 kg · +1.2 spare · rich", "78% Attack", "PUSH", "box L13",
            "OPEN L13-15", "20.4s", "P11, traffic", "+0.12s/lap, cliff ~L19",
            "A 1 stop L13, hards", "P8-9", "★ pick", "B no stop, stay out", "+4.2s",
            "UNDERCUT Driver +0.6s", "Box on L13 for hards.",
            "▶ Rival Ahead P8", "0.84s", "closing 0.38s/lap", "in passing range", "pass chance by L15", "35%", "▶ attack"
        })
        {
            Assert.Contains(text, console.Output);
        }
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
                new OwnCarView("Driver", null, null, null, null, null, null, null, null, null, null, null)
            },
            Strategy = new RaceStrategyView(null, null, null, null, null, null, null)
        };

        console.Write(new PitWallScreenRenderer(new Theme(noColor: true)).Build(
            view,
            console.Profile.Width,
            console.Profile.Height));

        Assert.Contains("WINDOW --", console.Output);
        Assert.Contains("PIT LOSS --", console.Output);
        Assert.Contains("No car to fight.", console.Output);
        Assert.Contains("No telemetry from this car.", console.Output);
        Assert.Matches("TYRES +--", console.Output);
        Assert.Matches("FUEL +--", console.Output);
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
