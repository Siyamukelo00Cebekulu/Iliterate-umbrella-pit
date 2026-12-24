using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Cli.RaceDisplay.Layouts;
using PaddockMaster.Core;
using Spectre.Console.Testing;

namespace PaddockMaster.Tests.RaceDisplay;

public sealed class RaceControlWeatherTelemetryTests
{
    [Fact]
    public void SafetyCarWeatherControlAndTelemetryRenderProvidedValues()
    {
        var console = new TestConsole()
            .Width(260)
            .Height(80);
        var view = CreateRaceView() with
        {
            Flag = RaceFlagState.SafetyCar,
            Weather = new WeatherView(
                21,
                34,
                12,
                "NW",
                48,
                TrackWetness.Dry,
                1.0,
                40,
                new[]
                {
                    new WeatherForecastPoint(33, 0, EstimateConfidence.Medium),
                    new WeatherForecastPoint(34, 20, EstimateConfidence.Medium),
                    new WeatherForecastPoint(35, 50, EstimateConfidence.Medium),
                    new WeatherForecastPoint(36, 100, EstimateConfidence.Medium)
                },
                EstimateConfidence.Medium,
                "Rain may make intermediates worthwhile."),
            RaceControl = new RaceControlLogView(
                new[]
                {
                    new RaceControlMessageView(
                        23,
                        2,
                        5,
                        RaceControlMessageType.SafetyCarDeployed,
                        "Safety car deployed",
                        new[] { "Northstar Racing" }),
                    new RaceControlMessageView(
                        24,
                        null,
                        2,
                        RaceControlMessageType.WeatherChanged,
                        "Rain chance increasing",
                        Array.Empty<string>())
                }),
            Telemetry = new TelemetryView(
                new TelemetrySampleView(287, 7, 11.4, 100, 0, 102, 81, 99),
                Lap(300),
                Lap(290),
                new[] { -0.05, 0.12 },
                "best lap",
                91.25),
            Strategy = new RaceStrategyView(
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                new EstimatedValueView("15s", "2s", EstimateConfidence.Medium))
        };

        console.Write(new PitWallScreenRenderer(new Theme(noColor: true)).Build(
            view,
            console.Profile.Width,
            console.Profile.Height));

        Assert.Contains("SAFETY CAR", console.Output);
        Assert.Contains("AIR 21.0°C", console.Output);
        Assert.Contains("rain 40%", console.Output);
        Assert.Contains("RAIN FORECAST L33-L36", console.Output);
        Assert.Contains("CONFIDENCE medium", console.Output);
        Assert.Contains("Rain may make intermediates worthwhile.", console.Output);
        Assert.Contains("RACE CONTROL", console.Output);
        Assert.Contains("Safety car deployed", console.Output);
        Assert.Contains("SAFETY CAR: a stop now saves 15s", console.Output);
        Assert.Contains("SPD 300 km/h", console.Output);
        Assert.Contains("DELTA +0.070 to best lap  S1 -0.05  S2 +0.12  S3 ..", console.Output);
        Assert.Contains("best lap 1:31.250", console.Output);
        Assert.Contains("ENGINE 102°C", console.Output);
    }

    [Fact]
    public void MissingForecastAndTelemetryRenderPlaceholdersWithoutSynthesizingTrace()
    {
        var console = new TestConsole()
            .Width(220)
            .Height(70);
        var view = CreateRaceView() with
        {
            Flag = RaceFlagState.VirtualSafetyCar,
            Weather = new WeatherView(
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                Array.Empty<WeatherForecastPoint>(),
                null,
                null),
            Telemetry = new TelemetryView(null),
            Strategy = new RaceStrategyView(
                null,
                null,
                null,
                null,
                null,
                null,
                null)
        };

        console.Write(new PitWallScreenRenderer(new Theme(noColor: true)).Build(
            view,
            console.Profile.Width,
            console.Profile.Height));

        Assert.Contains("VSC", console.Output);
        Assert.Contains("AIR --", console.Output);
        Assert.DoesNotContain("RAIN FORECAST", console.Output);
        Assert.Contains("a stop now saves --", console.Output);
        Assert.Contains("No telemetry from this car.", console.Output);
    }

    /// <summary>A lap at one steady speed.</summary>
    private static SpeedPoint[] Lap(double kph) =>
        Enumerable.Repeat(new SpeedPoint(kph, 7, 11.4, 100, 0), 60).ToArray();

    private static RaceView CreateRaceView()
    {
        return new RaceView(
            23,
            52,
            TimeSpan.FromMinutes(34),
            RaceSessionPhase.SafetyCar,
            RaceFlagState.Green,
            true);
    }
}
