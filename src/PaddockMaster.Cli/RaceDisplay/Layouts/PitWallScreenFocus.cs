namespace PaddockMaster.Cli.RaceDisplay.Layouts;

/// <summary>
/// The two race views, in the order Tab steps through them. The race map is
/// home: the race opens on it.
/// </summary>
public enum PitWallScreenFocus
{
    /// <summary>F1: the circuit with every car on it, and what you need to race from it.</summary>
    Map,

    /// <summary>F2: the pit wall, with everything the team knows on one screen.</summary>
    PitWall
}
