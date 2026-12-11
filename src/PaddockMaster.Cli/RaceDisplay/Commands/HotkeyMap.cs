namespace PaddockMaster.Cli.RaceDisplay.Commands;

public enum RaceHotkeyAction
{
    SelectCarOne,
    SelectCarTwo,
    OpenPitPrompt,
    IncreasePace,
    DecreasePace,
    CycleBatteryMode,
    CycleFuelMix,
    OpenTeamOrders,
    ReplyToRadio,
    CycleSpeed,
    SwitchFocus,
    FocusPitWall,
    FocusTiming,
    FocusTelemetry,
    FocusStrategy,
    FocusWeather,
    SkipToEnd,
    TogglePause,
    Unknown
}

public static class HotkeyMap
{
    public static RaceHotkeyAction Map(ConsoleKeyInfo key)
    {
        return key.Key switch
        {
            ConsoleKey.F1 => RaceHotkeyAction.FocusPitWall,
            ConsoleKey.F2 => RaceHotkeyAction.FocusTiming,
            ConsoleKey.F3 => RaceHotkeyAction.FocusTelemetry,
            ConsoleKey.F4 => RaceHotkeyAction.FocusStrategy,
            ConsoleKey.F5 => RaceHotkeyAction.FocusWeather,
            ConsoleKey.F6 => RaceHotkeyAction.TogglePause,
            ConsoleKey.Tab => RaceHotkeyAction.SwitchFocus,
            _ => MapCharacter(key.KeyChar)
        };
    }

    private static RaceHotkeyAction MapCharacter(char key)
    {
        return char.ToLowerInvariant(key) switch
        {
            '1' => RaceHotkeyAction.SelectCarOne,
            '2' => RaceHotkeyAction.SelectCarTwo,
            'p' => RaceHotkeyAction.OpenPitPrompt,
            '+' => RaceHotkeyAction.IncreasePace,
            '-' => RaceHotkeyAction.DecreasePace,
            'b' => RaceHotkeyAction.CycleBatteryMode,
            'f' => RaceHotkeyAction.CycleFuelMix,
            't' => RaceHotkeyAction.OpenTeamOrders,
            'r' => RaceHotkeyAction.ReplyToRadio,
            's' => RaceHotkeyAction.CycleSpeed,
            'q' => RaceHotkeyAction.SkipToEnd,
            _ => RaceHotkeyAction.Unknown
        };
    }
}
