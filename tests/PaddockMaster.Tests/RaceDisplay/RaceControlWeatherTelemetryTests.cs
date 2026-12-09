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
                new[]
                {
                    new TelemetrySampleView(200, 6, 10.1, 90, 10, 100, 80, 95),
                    new TelemetrySampleView(250, 7, 11.0, 100, 0, 101, 81, 97),
                    new TelemetrySampleView(287, 7, 11.4, 100, 0, 102, 81, 99)
                },
                null),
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
        Assert.Contains("RAIN 40%", console.Output);
        Assert.Contains("FORECAST L33-L36", console.Output);
        Assert.Contains("CONFIDENCE MEDIUM", console.Output);
        Assert.Contains("Rain may make intermediates worthwhile.", console.Output);
        Assert.Contains("RACE CONTROL", console.Output);
        Assert.Contains("Safety car deployed", console.Output);
        Assert.Contains("SC PIT TIME SAVED ~15s", console.Output);
        Assert.Contains("SPD 287.0 km/h", console.Output);
        Assert.Contains("SPEED TRACE", console.Output);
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
            Telemetry = new TelemetryView(null, null, null),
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
        Assert.Contains("FORECAST --", console.Output);
        Assert.Contains("SC PIT TIME SAVED --", console.Output);
        Assert.Contains("SPEED TRACE --", console.Output);
    }

    [Fact]
    public void TelemetryUsesSectorAggregatesWhenSamplesAreUnavailable()
    {
        var console = new TestConsole()
            .Width(220)
            .Height(70);
        var view = CreateRaceView() with
        {
            Telemetry = new TelemetryView(
                null,
                Array.Empty<TelemetrySampleView>(),
                new SectorTelemetryView(
                    new SectorSpeedAggregate(220, 287, 110),
                    new SectorSpeedAggregate(180, 260, 100),
                    new SectorSpeedAggregate(210, 275, 120)))
        };

        console.Write(new PitWallScreenRenderer(new Theme(noColor: true)).Build(
            view,
            console.Profile.Width,
            console.Profile.Height));

        Assert.Contains("S1 AVG 220.0 km/h", console.Output);
        Assert.Contains("TOP 287.0 km/h", console.Output);
        Assert.DoesNotContain("SPEED TRACE", console.Output);
    }

    [Fact]
    public void TelemetryCanRenderRecordedLapTimesWithoutInventingVehicleSamples()
    {
        var console = new TestConsole()
            .Width(220)
            .Height(70);
        var view = CreateRaceView() with
        {
            Telemetry = new TelemetryView(
                new TelemetrySampleView(
                    null, null, null, null, null, null, null, null, 89.9),
                new[]
                {
                    new TelemetrySampleView(
                        null, null, null, null, null, null, null, null, 90.2),
                    new TelemetrySampleView(
                        null, null, null, null, null, null, null, null, 89.9)
                },
                null)
        };

        console.Write(new PitWallScreenRenderer(new Theme(noColor: true)).Build(
            view,
            console.Profile.Width,
            console.Profile.Height,
            focus: PitWallScreenFocus.Telemetry));

        Assert.Contains("LAST LAP 1:29.900", console.Output);
        Assert.Contains("LAP TIME TRACE", console.Output);
        Assert.DoesNotContain("SPEED TRACE", console.Output);
    }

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
