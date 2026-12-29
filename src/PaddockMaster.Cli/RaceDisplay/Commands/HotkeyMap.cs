namespace PaddockMaster.Cli.RaceDisplay.Commands;

public enum RaceHotkeyAction
{
    SelectCarOne,
    SelectCarTwo,
    IncreasePace,
    DecreasePace,
    TogglePause,
    ShowHelp,
    AnswerYes,
    AnswerNo,
    SwitchFocus,
    FocusMap,
    FocusPitWall,
    SwitchCamera,
    Unknown
}

/// <summary>
/// Maps keys to pit-wall actions. Y and N answer the open question; they are
/// the only letters used. Every other order is in the menu Enter opens.
/// </summary>
public static class HotkeyMap
{
    public static RaceHotkeyAction Map(ConsoleKeyInfo key)
    {
        return key.Key switch
        {
            ConsoleKey.F1 => RaceHotkeyAction.FocusMap,
            ConsoleKey.F2 => RaceHotkeyAction.FocusPitWall,
            ConsoleKey.F3 => RaceHotkeyAction.SwitchCamera,
            ConsoleKey.F6 => RaceHotkeyAction.TogglePause,
            ConsoleKey.Tab => RaceHotkeyAction.SwitchFocus,
            _ => MapCharacter(key.KeyChar)
        };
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
            'y' or 'Y' => RaceHotkeyAction.AnswerYes,
            'n' or 'N' => RaceHotkeyAction.AnswerNo,
            _ => RaceHotkeyAction.Unknown
        };
    }
}
