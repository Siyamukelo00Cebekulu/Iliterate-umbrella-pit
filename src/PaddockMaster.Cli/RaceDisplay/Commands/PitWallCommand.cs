namespace PaddockMaster.Cli.RaceDisplay.Commands;

/// <summary>
/// A pit-wall command. A car command's CarNumber is null as picked and is
/// filled with the selected car before it reaches the race.
/// </summary>
public abstract record PitWallCommand;

public sealed record PitCallCommand(
    int? CarNumber,
    int LapsFromNow,
    PitWallTyre? Tyre) : PitWallCommand;

public sealed record CancelPitCallCommand(int? CarNumber) : PitWallCommand;

public sealed record SetPaceCommand(int? CarNumber, PitWallPaceMode Mode) : PitWallCommand;

public sealed record SetBatteryCommand(
    int? CarNumber,
    BatteryDeploymentMode Mode) : PitWallCommand;

public sealed record SetFuelMixCommand(int? CarNumber, FuelMixMode Mode) : PitWallCommand;

public sealed record BattleCommand(int? CarNumber, bool Attack) : PitWallCommand;

public sealed record SetTeamOrdersCommand(TeamOrder Order) : PitWallCommand;

public sealed record ReplyToRadioCommand(int? CarNumber, int OptionNumber) : PitWallCommand;

/// <summary>
/// Yes or no to the question waiting on the radio: yes takes the first option,
/// no the last. The named car's question comes first, then the other car's.
/// </summary>
public sealed record AnswerRadioCommand(int? CarNumber, bool Yes) : PitWallCommand;

public sealed record SetRaceSpeedCommand(int Multiplier) : PitWallCommand;

public sealed record SkipToEndCommand : PitWallCommand;

public sealed record SetPausedCommand(bool Paused) : PitWallCommand;

/// <summary>Leave the race. Both cars retire (DNF); asked twice before it happens.</summary>
public sealed record QuitRaceCommand : PitWallCommand;

/// <summary>Opens the help overlay. Handled by the screen, never the race.</summary>
public sealed record ShowHelpCommand(string? Topic) : PitWallCommand;

public enum PitWallTyre
{
    Soft,
    Medium,
    Hard,
    Intermediate,
    Wet
}

public enum PitWallPaceMode
{
    Push,
    Standard,
    Conserve,
    TyreSave,
    FuelSave
}

public enum BatteryDeploymentMode
{
    Harvest,
    Balanced,
    Attack,
    Defend
}

public enum FuelMixMode
{
    Lean,
    Standard,
    Rich
}

public enum TeamOrder
{
    Swap,
    Hold,
    LetThrough
}
