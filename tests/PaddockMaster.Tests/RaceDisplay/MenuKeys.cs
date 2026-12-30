using PaddockMaster.Cli.RaceDisplay;
using System.Text.RegularExpressions;
using PaddockMaster.Cli.RaceDisplay.Commands;
using PaddockMaster.Cli.RaceDisplay.Tutorial;
using PaddockMaster.Core;

namespace PaddockMaster.Tests.RaceDisplay;

/// <summary>
/// The keys a player presses to pick an order from the menu, one character a
/// key: Enter, Home, Right and Up, as <see cref="ToKey"/> reads them.
/// </summary>
internal static class MenuKeys
{
    private const char Home = '⇤';
    private const char Right = '→';
    private const char Left = '←';
    private const char Up = '↑';
    private const char Down = '↓';

    /// <summary>An order in the race, in the menu's own words, such as <c>pit in 3 hard</c>.</summary>
    public static string Race(string order) => Pick(order, OrderMenu.ForRace(
        new RaceView(0, 100, TimeSpan.Zero, RaceSessionPhase.Racing, RaceFlagState.Green, true), 1, pitCalled: true));

    /// <summary>An order in practice or qualifying, such as <c>run soft 3</c>.</summary>
    public static string Session(string order, TrackSession track) => Pick(order, OrderMenu.ForSession(track.GetSnapshot(), 1));

    private static string Pick(string order, Func<int, OrderMenuLevel> menu)
    {
        for (int count = 0; count < 12; count++)
        {
            IReadOnlyList<OrderMenuItem> items = menu(count).Items;
            for (int index = 0; index < items.Count; index++)
            {
                string open = "\r" + Home + new string(Right, index) + "\r";
                if (items[index].Order == order)
                {
                    return open;
                }

                int within = items[index].Opens?.Items.ToList().FindIndex(item => item.Order == order) ?? -1;
                if (within >= 0)
                {
                    int ups = items[index].Opens!.MaxCount > items[index].Opens!.MinCount ? Math.Max(0, count - items[index].Opens!.MinCount) : 0;
                    return open + new string(Up, ups) + Home + new string(Right, within) + "\r";
                }
            }
        }

        throw new ArgumentException($"The menu has no order '{order}'.");
    }

    public static ConsoleKeyInfo ToKey(char character) => character switch
    {
        Home => new ConsoleKeyInfo('\0', ConsoleKey.Home, false, false, false),
        Right => new ConsoleKeyInfo('\0', ConsoleKey.RightArrow, false, false, false),
        Left => new ConsoleKeyInfo('\0', ConsoleKey.LeftArrow, false, false, false),
        Up => new ConsoleKeyInfo('\0', ConsoleKey.UpArrow, false, false, false),
        Down => new ConsoleKeyInfo('\0', ConsoleKey.DownArrow, false, false, false),
        _ => new ConsoleKeyInfo(character, character switch
        {
            '\r' => ConsoleKey.Enter,
            '\u001b' => ConsoleKey.Escape,
            ' ' => ConsoleKey.Spacebar,
            '?' => ConsoleKey.Oem2,
            '+' => ConsoleKey.OemPlus,
            >= '0' and <= '9' => ConsoleKey.D0 + (character - '0'),
            _ => (ConsoleKey)char.ToUpperInvariant(character)
        }, false, false, false)
    };

    /// <summary>The keys a tutorial card marks in its task, in order: what a player who only reads the cards presses.</summary>
    public static IReadOnlyList<ConsoleKeyInfo> Asked(TutorialStep card) => Regex.Matches(card.Task, "`([^`]+)`")
        .Select(match => match.Groups[1].Value switch
        {
            "SPACE" => ToKey(' '),
            "ENTER" => ToKey('\r'),
            "ESC" => ToKey('\u001b'),
            "RIGHT" => ToKey(Right),
            "LEFT" => ToKey(Left),
            "UP" => ToKey(Up),
            "DOWN" => ToKey(Down),
            "F1" => new ConsoleKeyInfo('\0', ConsoleKey.F1, false, false, false),
            "F2" => new ConsoleKeyInfo('\0', ConsoleKey.F2, false, false, false),
            string key => ToKey(key.Single())
        })
        .ToArray();

    public static IEnumerable<ConsoleKeyInfo> Keys(string text) => text.Select(ToKey);
}
