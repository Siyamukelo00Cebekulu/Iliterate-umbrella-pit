namespace PaddockMaster.Cli.RaceDisplay.Layouts;

/// <summary>
/// The race screens, in the order Tab steps through them. The map is home:
/// the race opens on it.
/// </summary>
public enum PitWallScreenFocus
{
    /// <summary>F1: the circuit, timing, strategy, radio and your cars.</summary>
    Map,

    /// <summary>F2: the whole field with every timing column.</summary>
    Timing,

    /// <summary>F3: strategy, battles, telemetry and weather together.</summary>
    Data,

    /// <summary>F4: the classic pit wall, with the full car panel and commentary.</summary>
    PitWall
}
