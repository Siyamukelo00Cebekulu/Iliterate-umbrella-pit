using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PaddockMaster.Core;

/// <summary>
/// One car's lap as it crossed the line: where it was, what it ran on and what
/// it had been told to do. Tyre, wear and fuel are from before a stop at the
/// end of the lap; <paramref name="NewTyre"/> is what that stop fitted (null
/// for no stop), and position and gap are after it.
/// </summary>
[JsonConverter(typeof(CarLapConverter))]
public sealed record CarLap(
    int Position,
    double Gap,
    double LapTime,
    TyreCompound Tyre,
    int TyreAge,
    int WearPercent,
    double FuelKg,
    PaceMode Pace,
    FuelMix Mix,
    BatteryMode Battery,
    int BatteryPercent,
    BattleStance Stance,
    TyreCompound? NewTyre = null);

public enum CarOrderKind
{
    Pace,
    Mix,
    Battery,
    Stance
}

/// <summary>An instruction to a car and the lap and sector (from 1) it took effect.</summary>
[JsonConverter(typeof(CarOrderConverter))]
public sealed record CarOrder(int Lap, int Sector, CarOrderKind Kind, string Value);

/// <summary>The worst flag and the weather of one lap.</summary>
[JsonConverter(typeof(LapConditionsConverter))]
public sealed record LapConditions(TrackFlag Flag, double Wetness, double Rain)
{
    [JsonIgnore]
    public bool Neutralised => Flag is TrackFlag.SafetyCar or TrackFlag.VirtualSafetyCar;

    [JsonIgnore]
    public bool NeedsWetTyres => Wetness >= RaceWeather.DampThreshold;
}

public enum RaceNoteKind
{
    Flag,
    Weather,
    Incident,
    PitProblem,
    TeamOrder
}

/// <summary>Something that happened in the race, in the words race control or the team used.</summary>
public sealed record RaceNote(int Lap, RaceNoteKind Kind, string Text, string? TeamName = null, string? DriverName = null);

/// <summary>
/// One car's whole race. The ratings are 0-100 for the car as it raced; the
/// top speed is its best average through any sector. Setup is known for the
/// player's cars only.
/// </summary>
/// <param name="Dialled">The settings the car raced with; null in races run before cars had them.</param>
/// <param name="Range">Where practice had put the best settings (player's cars only).</param>
/// <param name="Best">The best settings, which a whole race makes plain (player's cars only).</param>
public sealed record CarReport(
    int Position,
    string TeamName,
    string DriverName,
    int Grid,
    double TotalTime,
    TyreCompound StartingTyre,
    IReadOnlyList<CarLap> Laps,
    IReadOnlyList<CarOrder> Orders,
    int Straights,
    int Corners,
    int TyreCare,
    double TopSectorKph,
    int? RetiredLap = null,
    string? RetiredReason = null,
    int? Setup = null,
    IReadOnlyList<int>? SetupAreas = null,
    CarSetup? Dialled = null,
    SetupRange? Range = null,
    CarSetup? Best = null)
{
    [JsonIgnore]
    public bool Retired => RetiredLap is not null;
}

/// <summary>Everything the race summary shows about a finished race, cars in finishing order.</summary>
public sealed record RaceReport(
    int LapCount,
    IReadOnlyList<LapConditions> Conditions,
    IReadOnlyList<CarReport> Cars,
    IReadOnlyList<RaceNote> Notes);

/// <summary>Saves a small record as one short string: a race has 400 car laps.</summary>
public abstract class PackedConverter<T> : JsonConverter<T>
{
    protected abstract string Pack(T value);

    protected abstract T Unpack(string[] parts);

    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string text = reader.GetString() ?? throw new JsonException($"A {typeof(T).Name} cannot be null.");
        try
        {
            return Unpack(text.Split(' '));
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            throw new JsonException($"\"{text}\" is not a {typeof(T).Name}.", exception);
        }
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(Pack(value));

    protected static int Whole(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    protected static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
}

public sealed class CarLapConverter : PackedConverter<CarLap>
{
    protected override string Pack(CarLap lap) => string.Create(
        CultureInfo.InvariantCulture,
        $"{lap.Position} {lap.Gap} {lap.LapTime} {lap.Tyre} {lap.TyreAge} {lap.WearPercent} {lap.FuelKg} {lap.Pace} {lap.Mix} {lap.Battery} {lap.BatteryPercent} {lap.Stance} {(lap.NewTyre is TyreCompound tyre ? tyre.ToString() : "-")}");

    protected override CarLap Unpack(string[] parts) => new(
        Whole(parts[0]),
        Number(parts[1]),
        Number(parts[2]),
        Enum.Parse<TyreCompound>(parts[3]),
        Whole(parts[4]),
        Whole(parts[5]),
        Number(parts[6]),
        Enum.Parse<PaceMode>(parts[7]),
        Enum.Parse<FuelMix>(parts[8]),
        Enum.Parse<BatteryMode>(parts[9]),
        Whole(parts[10]),
        Enum.Parse<BattleStance>(parts[11]),
        parts[12] == "-" ? null : Enum.Parse<TyreCompound>(parts[12]));
}

public sealed class CarOrderConverter : PackedConverter<CarOrder>
{
    protected override string Pack(CarOrder order) => string.Create(
        CultureInfo.InvariantCulture, $"{order.Lap} {order.Sector} {order.Kind} {order.Value}");

    protected override CarOrder Unpack(string[] parts) =>
        new(Whole(parts[0]), Whole(parts[1]), Enum.Parse<CarOrderKind>(parts[2]), parts[3]);
}

public sealed class LapConditionsConverter : PackedConverter<LapConditions>
{
    protected override string Pack(LapConditions lap) => string.Create(
        CultureInfo.InvariantCulture, $"{lap.Flag} {lap.Wetness} {lap.Rain}");

    protected override LapConditions Unpack(string[] parts) =>
        new(Enum.Parse<TrackFlag>(parts[0]), Number(parts[1]), Number(parts[2]));
}
