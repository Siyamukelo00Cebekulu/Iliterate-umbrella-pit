using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;

namespace PaddockMaster.Cli.Screens;

/// <summary>Draws a setting on its scale: the range practice found, and the setting's own dot.</summary>
internal static class SetupSliders
{
    /// <summary>
    /// A slider <paramref name="width"/> cells wide: 10 for a cell a click, 19 or
    /// 28 for gaps between clicks. A ring marks <paramref name="crew"/> when the
    /// setting has moved away from it.
    /// </summary>
    public static string Slider(Theme theme, SetupRange range, SetupSetting setting, int click, int width, int? crew = null)
    {
        int Cell(int value) => (value - CarSetup.Minimum) * (width - 1) / (CarSetup.Maximum - CarSetup.Minimum);
        int low = Cell(range.Low[setting]), high = Cell(range.High[setting]), dot = Cell(click), ring = crew is int own && own != click ? Cell(own) : -1;
        char line = theme.Ascii ? '-' : '─', best = theme.Ascii ? '=' : '━';
        string Track(int from, int to)
        {
            // Out to the range, through it and on, as far as this piece goes.
            string text = string.Empty;
            foreach (var run in Enumerable.Range(from, Math.Max(0, to - from)).GroupBy(cell => cell < low ? 0 : cell <= high ? 1 : 2))
            {
                string Piece(int cells) => run.Key == 1 ? theme.Good(new string(best, cells)) : theme.Muted(new string(line, cells));
                int before = ring - run.First();
                text += before >= 0 && before < run.Count()
                    ? Piece(before) + theme.Header(theme.Ascii ? "c" : "○") + Piece(run.Count() - before - 1)
                    : Piece(run.Count());
            }

            return text;
        }

        string mark = theme.Ascii ? "o" : "●";
        return Track(0, dot) + (range.Contains(setting, click) ? theme.Header(mark) : theme.Bad(theme.Ascii ? "x" : mark)) + Track(dot + 1, width);
    }

    /// <summary>The setting in words, red outside the range (and marked, for a screen without colour).</summary>
    public static string Value(Theme theme, SetupRange range, SetupSetting setting, int click)
    {
        string text = CarSetupRules.ValueOf(setting, click);
        return range.Contains(setting, click) ? Markup.Escape(text) : theme.Bad(theme.NoColor ? text + " !" : text);
    }

    public static string Legend(Theme theme) =>
        $"{theme.Good(theme.Ascii ? "==" : "━━")} {theme.Muted("best range")}  {theme.Header(theme.Ascii ? "o" : "●")} {theme.Muted("in range")}  " +
        $"{theme.Bad(theme.Ascii ? "x" : "●")} {theme.Muted("outside it")}";
}
