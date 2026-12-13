namespace PaddockMaster.Cli.RaceDisplay.Commands;

public enum RaceHotkeyAction
{
    SelectCarOne,
    SelectCarTwo,
    IncreasePace,
    DecreasePace,
    TogglePause,
    ShowHelp,
    SwitchFocus,
    FocusPitWall,
    FocusTiming,
    FocusTelemetry,
    FocusStrategy,
    FocusWeather,
    FocusMap,
    Unknown
}

/// <summary>
/// Maps keys to pit-wall actions. Typed commands are the primary input, so
/// letters are never hotkeys. Function keys and Tab always act; the
/// line-start keys (1, 2, +, -, Space, ?) only act when the command line is empty
/// and are typed as ordinary characters otherwise.
/// </summary>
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
            ConsoleKey.F7 => RaceHotkeyAction.FocusMap,
            ConsoleKey.Tab => RaceHotkeyAction.SwitchFocus,
            _ => MapCharacter(key.KeyChar)
        };
    }

    public static bool IsLineStartOnly(ConsoleKeyInfo key)
    {
        return key.Key is not (ConsoleKey.F6) &&
            Map(key) is RaceHotkeyAction.SelectCarOne or
                RaceHotkeyAction.SelectCarTwo or
                RaceHotkeyAction.IncreasePace or
                RaceHotkeyAction.DecreasePace or
                RaceHotkeyAction.TogglePause or
                RaceHotkeyAction.ShowHelp;
    }

    private static RaceHotkeyAction MapCharacter(char key)
    {
        return key switch
        {
            '1' => RaceHotkeyAction.SelectCarOne,
            '2' => RaceHotkeyAction.SelectCarTwo,
            '+' or '=' => RaceHotkeyAction.IncreasePace,
            '-' => RaceHotkeyAction.DecreasePace,
            ' ' => RaceHotkeyAction.TogglePause,
            '?' => RaceHotkeyAction.ShowHelp,
            _ => RaceHotkeyAction.Unknown
        };
    }
}
