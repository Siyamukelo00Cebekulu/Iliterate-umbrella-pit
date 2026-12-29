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
/// Maps keys to pit-wall actions. Function keys and Tab always act; the
/// line-start keys (1, 2, +, -, Space, ?, Y, N) only act when the command line
/// is empty and are typed as ordinary characters otherwise. Y and N answer the
/// open question; they are the only letters used, as no command starts with one.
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

    public static bool IsLineStartOnly(ConsoleKeyInfo key)
    {
        return key.Key is not (ConsoleKey.F6) &&
            Map(key) is RaceHotkeyAction.SelectCarOne or
                RaceHotkeyAction.SelectCarTwo or
                RaceHotkeyAction.IncreasePace or
                RaceHotkeyAction.DecreasePace or
                RaceHotkeyAction.TogglePause or
                RaceHotkeyAction.ShowHelp or
                RaceHotkeyAction.AnswerYes or
                RaceHotkeyAction.AnswerNo;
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
