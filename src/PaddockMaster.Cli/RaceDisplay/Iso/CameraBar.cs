using PaddockMaster.Cli.Screens;

namespace PaddockMaster.Cli.RaceDisplay.Iso;

/// <summary>The line under the track picture: which camera is on, and how to change it.</summary>
public static class CameraBar
{
    private const string Hint = "sharper picture: help picture";

    /// <param name="followed">The number of the car the camera is beside, or null for the whole circuit.</param>
    /// <param name="waiting">Why the camera is not beside a car although it was asked to be.</param>
    /// <param name="aside">Something else to say at the right, as markup.</param>
    public static string Build(
        Theme theme,
        bool inPixels,
        IEnumerable<(int Number, string DriverName)> cars,
        int? followed,
        string? waiting,
        int width,
        string? aside = null)
    {
        string Choice(string text, bool on) => on ? theme.Selected($" {text} ") : theme.Header($" {text} ");
        var fields = new List<string> { theme.Muted("CAMERA"), Choice("CIRCUIT", followed is null) };
        fields.AddRange(cars.Take(2).Select(car => Choice(
            $"{car.Number} {car.DriverName.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.ToUpperInvariant()}",
            car.Number == followed)));
        string keys = followed is not null
            ? theme.Good("F3") + theme.Muted(" circuit  ") + theme.Good("1/2") + theme.Muted(" car")
            : waiting is not null ? theme.Muted(waiting) : theme.Good("F3") + theme.Muted(" follow");
        int right = aside is null ? 0 : TextBlocks.Visible(aside) + 2;
        if (TextBlocks.Visible(keys) + 1 + right > width)
        {
            (aside, right) = (null, 0);
        }

        // The keys matter most, so they are the last to go when it is narrow.
        while (fields.Count > 0 && TextBlocks.Visible(string.Join(" ", fields)) + 2 + TextBlocks.Visible(keys) + right > width)
        {
            fields.RemoveAt(fields.Count > 1 ? fields.Count - 1 : 0);
        }

        string bar = string.Join(" ", fields.Append(" " + keys));
        if (!inPixels && TextBlocks.Visible(bar) + 3 + Hint.Length + right <= width)
        {
            aside = theme.Muted(Hint) + (aside is null ? string.Empty : "  " + aside);
        }

        return aside is null ? bar : TextBlocks.Spread(bar, aside, width);
    }
}
