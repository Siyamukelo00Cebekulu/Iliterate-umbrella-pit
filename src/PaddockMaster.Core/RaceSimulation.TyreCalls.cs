namespace PaddockMaster.Core;

/// <summary>
/// The engineer's answer to a car on the wrong tyre for the weather: what to
/// fit instead and what staying out costs a lap over the next few laps.
/// </summary>
public sealed record WeatherTyreCall(
    string DriverName,
    TyreCompound Fitted,
    TyreCompound Tyre,
    double SecondsLostPerLap);

public sealed partial class RaceSimulation
{
    /// <summary>Laps a rain tyre is chosen for: the part of the forecast that can be trusted.</summary>
    private const int TyreCallLaps = 6;

    /// <summary>A forecast at least this likely is taken as rain when working out how wet the track gets.</summary>
    private const int RainAssumedPercent = 50;

    /// <summary>
    /// Tyre calls for the team's cars that are on the wrong tyre for the
    /// track. The tyre is picked for the track the forecast brings, not the
    /// one there is now, so rain that is settling in is one stop for wets and
    /// not two. No call is made when the stop would not win its time back.
    /// </summary>
    public IReadOnlyList<WeatherTyreCall> GetWeatherTyreCalls(string teamName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(teamName);
        int remaining = _lapCount - CompletedLaps;
        if (!_settings.Weather || Status == RaceStatus.Finished || remaining < 2)
        {
            return Array.Empty<WeatherTyreCall>();
        }

        double[] wetness = ExpectedWetness(remaining);
        return _runtime
            .Where(car => !car.Retired && car.Entry.TeamName == teamName &&
                !RaceWeather.SuitsTrack(car.Tyre, _wetness))
            .Select(car => WeatherCall(car, wetness, remaining))
            .OfType<WeatherTyreCall>()
            .ToArray();
    }

    private WeatherTyreCall? WeatherCall(RuntimeEntry car, double[] wetness, int remaining)
    {
        TyreCompound tyre = ForecastTyre(car, wetness, remaining);
        if (tyre == car.Tyre || (RaceWeather.IsSlick(tyre) && RaceWeather.IsSlick(car.Tyre)))
        {
            return null;
        }

        // A stop now is served at the end of this lap, so the gain starts a lap later.
        double stopCost = PitLoss() + car.Entry.PitStopDelta;
        double gain = 0;
        double bestGain = 0;
        double lost = 0;
        int counted = Math.Min(3, remaining - 1);
        double stayWear = car.TyreWear + ExpectedLapWear(car, car.Tyre, wetness[1]);
        double freshWear = 0;
        for (int offset = 2; offset <= remaining; offset++)
        {
            double wet = wetness[offset];
            double difference = TyreCost(car.Tyre, stayWear, wet) - TyreCost(tyre, freshWear, wet);
            stayWear += ExpectedLapWear(car, car.Tyre, wet);
            freshWear += ExpectedLapWear(car, tyre, wet);
            gain += difference;
            // Later laps where the new tyre is worse belong to the next stop, not this one.
            bestGain = Math.Max(bestGain, gain);
            lost += offset - 1 <= counted ? difference : 0;
        }

        return bestGain <= stopCost
            ? null
            : new WeatherTyreCall(
                car.Entry.DriverName ?? car.Entry.TeamName,
                car.Tyre,
                tyre,
                Math.Round(Math.Max(0, lost / counted), 1));
    }

    /// <summary>The tyre that costs least over the next laps of the forecast.</summary>
    private static TyreCompound ForecastTyre(RuntimeEntry car, double[] wetness, int remaining)
    {
        int laps = Math.Min(TyreCallLaps, remaining);
        TyreCompound slick = ChooseSlick(car, remaining);
        return new[] { slick, TyreCompound.Intermediate, TyreCompound.Wet }
            .MinBy(tyre =>
            {
                double wear = 0;
                double total = 0;
                for (int offset = 1; offset <= laps; offset++)
                {
                    total += TyreCost(tyre, wear, wetness[offset]);
                    wear += ExpectedLapWear(car, tyre, wetness[offset]);
                }

                return total;
            });
    }

    /// <summary>
    /// The compounds a stop may fit in this weather. Plans are timed at the
    /// track's wetness now, so while it is wet or raining the forecast, not
    /// those times, decides between slicks, intermediates and wets.
    /// </summary>
    private IReadOnlyCollection<TyreCompound> PlanCompounds(RuntimeEntry car, int remaining)
    {
        if (!_settings.Weather || (_wetness < RaceWeather.DampThreshold && !RaceWeather.IsRaining(_rain)))
        {
            return Enum.GetValues<TyreCompound>();
        }

        TyreCompound tyre = ForecastTyre(car, ExpectedWetness(remaining), remaining);
        return RaceWeather.IsSlick(tyre)
            ? new[] { TyreCompound.Soft, TyreCompound.Medium, TyreCompound.Hard }
            : new[] { tyre };
    }

    /// <summary>How wet the track should be at the end of each coming lap; element 0 is now.</summary>
    private double[] ExpectedWetness(int laps)
    {
        Dictionary<int, int> forecast = CreateConditionsSnapshot().Forecast
            .ToDictionary(point => point.Lap, point => point.RainProbabilityPercent);
        var wetness = new double[laps + 1];
        wetness[0] = _wetness;
        int percent = 0;
        for (int offset = 1; offset <= laps; offset++)
        {
            // Beyond the forecast the last lap it covers is taken to go on.
            percent = forecast.TryGetValue(CompletedLaps + offset, out int known) ? known : percent;
            // The forecast reads 55% for the lightest rain and 100% for the heaviest.
            double rain = percent < RainAssumedPercent ? 0 : Math.Clamp((percent - 55) / 45d, 0.1, 1);
            double wet = wetness[offset - 1];
            for (int sector = 0; sector < SectorsPerLap; sector++)
            {
                wet = RaceWeather.NextWetness(wet, rain, _circuit.Heat);
            }

            wetness[offset] = wet;
        }

        return wetness;
    }

    private static double TyreCost(TyreCompound tyre, double wear, double wetness) =>
        RaceWeather.GripPenalty(tyre, wetness) + TyreDegradation(tyre, wear);
}
