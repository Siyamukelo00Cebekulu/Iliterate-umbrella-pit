using PaddockMaster.Cli.RaceDisplay.Commands;

namespace PaddockMaster.Cli.RaceDisplay.Tutorial;

/// <summary>
/// Walks the player through the order menu for a card, one key at a time: the
/// task names only the next key from where the marker is now, and the card
/// stays up until the order is given. Menu words are marked as places to look.
/// </summary>
public static class MenuGuide
{
    /// <summary>
    /// A <see cref="TutorialStep.Live"/> that leads to <paramref name="item"/> in
    /// <paramref name="list"/>. Without an item any choice in the list will do, or
    /// <paramref name="list"/> is itself an order. The other car is picked first
    /// when the order is for <paramref name="car"/>.
    /// </summary>
    public static Func<TutorialStep, TutorialSignals, TutorialStep> To(string list, string? item = null, int? car = null) =>
        (step, now) => step with { Task = NextKey(now, list, item, car) };

    /// <summary>The next key to press on the way to an order.</summary>
    public static string NextKey(TutorialSignals now, string list, string? item = null, int? car = null)
    {
        if (car is int wanted && wanted != now.SelectedCar)
        {
            return $"Press `{wanted}` to pick car {wanted}.";
        }

        if (now.Menu is not OrderMenuView menu)
        {
            return Start(list, item);
        }

        if (menu.List is null)
        {
            return Reach(menu, list);
        }

        if (menu.List != list)
        {
            return $"Press `ESC` to go back: this order is under {{{list}}}.";
        }

        return Reach(menu, item ?? menu.Items[menu.Selected]);
    }

    /// <summary>The task while the menu is closed: where the order is, and the key that opens the menu.</summary>
    public static string Start(string list, string? item = null) =>
        $"Press `ENTER` for the order menu: {{{list}}}{(item is null ? string.Empty : $", then {{{item}}}")}.";

    private static string Reach(OrderMenuView menu, string label)
    {
        int right = (menu.Items.ToList().IndexOf(label) - menu.Selected + menu.Items.Count) % menu.Items.Count;
        return right == 0
            ? $"Press `ENTER` on {{{label}}}."
            // The marker goes round the ends, so either way gets there: name the shorter.
            : $"Press `{(right <= menu.Items.Count / 2 ? "RIGHT" : "LEFT")}` until {{{label}}} is marked.";
    }
}
