using System.Text;
using PaddockMaster.Cli.RaceDisplay;

namespace PaddockMaster.Cli.Screens;

/// <summary>What a face wears below the neck.</summary>
public enum Outfit
{
    /// <summary>Staff: crew neck, open collar or team jacket.</summary>
    Shirt,

    /// <summary>Drivers: a race suit with a high collar and a team stripe.</summary>
    RaceSuit
}

/// <summary>
/// Pixel portraits for staff and drivers, after the "amber, 4 tones" design: a 16×16
/// sprite put together from layers (head, shirt, beard, hair, brows, eyes or
/// glasses, nose, mouth) chosen from a hash of the name, so the same person
/// always has the same face. Skin and hair fit where the name comes from
/// (<see cref="NameOrigins"/>). Drawn with half blocks: one text row holds two
/// pixel rows, top pixel as the foreground and bottom pixel as the background.
/// </summary>
public static class Faces
{
    public const int Size = 16;

    /// <summary>Text rows a portrait takes on screen.</summary>
    public const int Rows = Size / 2;

    /// <summary>Background, then four ambers from dark to light.</summary>
    private static readonly string[] Tones = { "#120c05", "#5a3800", "#9a6400", "#e09a00", "#ffd680" };

    private static readonly string[] Head =
    {
        "................",
        "................",
        "................",
        ".....SSSSSS.....",
        "....SSSSSSSs....",
        "....SSSSSSSs....",
        "...sSSSSSSSss...",
        "...sSSSSSSSss...",
        "....SSSSSSSs....",
        "....SSSSSSss....",
        ".....SSSSSs.....",
        "......SSss......",
        "......Ssss......",
        "................",
        "................",
        "................"
    };

    private static readonly string[][] Shirts =
    {
        // Crew neck.
        Layer(13, "....CCNNNNCCc...", "..CCCCCCCCCCCc..", ".CCCCCCCCCCCCcc."),
        // Collar, open neck.
        Layer(13, "....CNSssNCc....", "..CCCCCNNCCCCc..", ".CCCCCCCCCCCCCc."),
        // Team jacket with a zip.
        Layer(13, "....CCCSsCCc....", "..CCCCCNCCCCCc..", ".CCCCCCNCCCCCCc.")
    };

    private static readonly string[][] Suits =
    {
        // Centre stripe.
        Layer(12, ".....cCCCCc.....", "...CCCCNNCCCc...", "..CCCCCNNCCCCc..", ".CCCCCCNNCCCCCc."),
        // Shoulder stripes.
        Layer(12, ".....cCCCCc.....", "...NNCCCCCNNc...", "..NCCCCCCCCCNc..", ".CNCCCCCCCCCNCc."),
        // Plain with a light collar.
        Layer(12, ".....NNNNNN.....", "...CCCCCCCCCc...", "..CCCCCCCCCCCc..", ".CCCCCCCCCCCCCc.")
    };

    private static readonly string[][] Hair =
    {
        // Short.
        Layer(2, ".....HHHHHH.....", "....HHHHHHHh....", "....HH.....h...."),
        // Cropped.
        Layer(3, ".....HHHHHh.....", "....H......h...."),
        // Long.
        Layer(2, ".....HHHHHH.....", "....HHHHHHHh....", "...HHH.....hh...", "...H........h...",
            "...H........h...", "...H........h...", "...H........h...", "...H........h...", "...Hh......hh..."),
        // Curly.
        Layer(1, "....HHHHHHHh....", "...HHHHHHHHhh...", "..HHHHHHHHHHhh..", "..HHH......hhh..",
            "..HH........hh..", "..H..........h.."),
        // Swept fringe.
        Layer(2, "....HHHHHHH.....", "...HHHHHHHHh....", "...H.HHHH..h...."),
        // Bun.
        Layer(0, ".......Hh.......", "......HHhh......", ".....HHHHHH.....", "....HHHHHHHh....", "....H......h...."),
        // Receding.
        Layer(3, ".....h....h.....", "....HH....hh...."),
        // Bald, a little at the sides.
        Layer(5, "....h......h....")
    };

    /// <summary>From this index on, <see cref="Hair"/> is thinning: receding, then bald.</summary>
    private const int ThinningHair = 6;

    /// <summary>
    /// What a name's origin allows: skin tones (2 dark to 4 light), hair tones
    /// under 55, and hair styles as indexes into <see cref="Hair"/>.
    /// </summary>
    private sealed record Look(int[] Skins, int[] HairTones, int[] Styles);

    private static readonly Look African = new(new[] { 2 }, new[] { 1 }, new[] { 0, 1, 3, 5, 6, 7 });
    private static readonly Look Latin = new(new[] { 3, 4 }, new[] { 1, 2 }, new[] { 0, 1, 2, 3, 4, 5, 6, 7 });
    private static readonly Look European = new(new[] { 4 }, new[] { 1, 2, 3 }, new[] { 0, 1, 2, 3, 4, 5, 6, 7 });

    private static readonly IReadOnlyDictionary<NameOrigin, Look[]> Looks = new Dictionary<NameOrigin, Look[]>
    {
        [NameOrigin.African] = new[] { African },
        [NameOrigin.SouthAsian] = new[] { new Look(new[] { 3 }, new[] { 1 }, new[] { 0, 1, 2, 4, 5, 6, 7 }) },
        [NameOrigin.MiddleEastern] = new[] { new Look(new[] { 3 }, new[] { 1 }, new[] { 0, 1, 2, 3, 4, 5, 6, 7 }) },
        [NameOrigin.EastAsian] = new[] { new Look(new[] { 4 }, new[] { 1 }, new[] { 0, 1, 2, 4, 5, 6 }) },
        [NameOrigin.Latin] = new[] { Latin },
        [NameOrigin.European] = new[] { European },
        [NameOrigin.Anywhere] = new[] { African, Latin, European }
    };

    private static readonly string[][] Beards =
    {
        Layer(8, "....H......H....", "....HH....HH....", ".....HHHHHH.....", "......HHHH......"),
        Layer(10, ".......HH.......", ".......HH.......")
    };

    private static readonly string[] Moustache = Layer(9, "......HHHH......");

    private static readonly string[][] Brows =
    {
        Layer(5, ".....BB..BB....."),
        Layer(5, "......B..B......")
    };

    private static readonly string[] Eyes = Layer(6, "......E..E......");

    private static readonly string[] Glasses = Layer(6, ".....GEGGEG.....");

    private static readonly string[][] Noses =
    {
        Layer(8, ".......s........"),
        Layer(8, "........s.......")
    };

    private static readonly string[][] Mouths =
    {
        Layer(9, "......MMMM......"),
        Layer(9, ".......MM......."),
        Layer(9, "......M..M......", ".......MM.......")
    };

    /// <summary>The sprite as tones 0 to 4, [row, column].</summary>
    public static int[,] Pixels(string name, int age = 0, Outfit outfit = Outfit.Shirt)
    {
        uint hash = 2166136261;
        foreach (char letter in name)
        {
            hash = (hash ^ letter) * 16777619;
        }

        // A second mix so neighbouring bit fields are not related.
        uint more = (hash ^ (hash >> 15)) * 2246822519;
        int Pick(int count, int shift, bool second = false) => (int)(((second ? more : hash) >> shift) % (uint)count);

        Look[] looks = Looks[NameOrigins.Of(name)];
        Look look = looks[Pick(looks.Length, 0)];
        int skin = look.Skins[Pick(look.Skins.Length, 5)];
        bool grey = age >= 55 && Pick(3, 2) > 0;
        int hair = grey ? (skin == 4 ? 3 : 4) : look.HairTones[Pick(look.HairTones.Length, 4)];
        // Race suits come in the two brighter ambers so they stand out.
        int shirt = outfit == Outfit.RaceSuit ? 2 + Pick(2, 6) : 1 + Pick(3, 6);
        int contrast = skin == 2 ? 0 : 1;
        var palette = new Dictionary<char, int>
        {
            ['S'] = skin,
            ['s'] = skin - 1,
            ['H'] = hair,
            ['h'] = Math.Max(0, hair - 1),
            ['B'] = Math.Max(0, Math.Min(hair, skin) - 1),
            ['E'] = contrast,
            ['G'] = skin == 4 ? 3 : 4,
            ['M'] = Math.Max(0, skin - 2),
            ['C'] = shirt,
            ['c'] = Math.Max(0, shirt - 1),
            ['N'] = 4
        };

        var pixels = new int[Size, Size];
        void Draw(string[] layer)
        {
            for (int row = 0; row < Size; row++)
            {
                for (int column = 0; column < Size; column++)
                {
                    if (palette.TryGetValue(layer[row][column], out int tone))
                    {
                        pixels[row, column] = tone;
                    }
                }
            }
        }

        bool canHaveBeard = NameOrigins.CanHaveBeard(name);
        int[] styles = look.Styles.Where(style => canHaveBeard || style < ThinningHair).ToArray();
        int hairStyle = styles[Pick(styles.Length, 8)];
        if (canHaveBeard && age >= 50 && Pick(4, 11) == 0)
        {
            hairStyle = Hair.Length - 1 - Pick(2, 13);
        }

        int facial = Pick(8, 0, second: true);
        Draw(Head);
        Draw(outfit == Outfit.RaceSuit
            ? Suits[Pick(Suits.Length, 3, second: true)]
            : Shirts[Pick(Shirts.Length, 3, second: true)]);
        if (canHaveBeard && facial < 2)
        {
            Draw(Beards[facial]);
        }

        Draw(Hair[hairStyle]);
        Draw(Brows[Pick(Brows.Length, 6, second: true)]);
        Draw(Pick(5, 8, second: true) == 0 ? Glasses : Eyes);
        Draw(Noses[Pick(Noses.Length, 11, second: true)]);
        if (canHaveBeard && facial == 2)
        {
            Draw(Moustache);
        }
        else
        {
            Draw(Mouths[Pick(Mouths.Length, 13, second: true)]);
        }

        return pixels;
    }

    /// <summary>The portrait as <see cref="Rows"/> lines of Spectre markup, <see cref="Size"/> cells wide.</summary>
    public static IReadOnlyList<string> Markup(string name, int age = 0, Outfit outfit = Outfit.Shirt)
    {
        int[,] pixels = Pixels(name, age, outfit);
        var lines = new List<string>(Rows);
        for (int row = 0; row < Size; row += 2)
        {
            var line = new StringBuilder();
            int column = 0;
            while (column < Size)
            {
                (int top, int bottom) = (pixels[row, column], pixels[row + 1, column]);
                int run = 1;
                while (column + run < Size && pixels[row, column + run] == top && pixels[row + 1, column + run] == bottom)
                {
                    run++;
                }

                line.Append($"[{Tones[top]} on {Tones[bottom]}]{new string('▀', run)}[/]");
                column += run;
            }

            lines.Add(line.ToString());
        }

        return lines;
    }

    /// <summary>Width of the text face used on plain terminals.</summary>
    public const int TextWidth = 12;

    /// <summary>
    /// The face for this theme, as <see cref="Rows"/> lines of markup all
    /// <c>Width</c> cells wide: the pixel sprite when the terminal has colour
    /// and block characters, the small text face otherwise.
    /// </summary>
    public static (IReadOnlyList<string> Lines, int Width) Block(Theme theme, string name, int age = 0, Outfit outfit = Outfit.Shirt)
    {
        if (!theme.NoColor && !theme.Ascii)
        {
            return (Markup(name, age, outfit), Size);
        }

        var lines = Text(name).Select(line => theme.Muted(line)).ToList();
        while (lines.Count < Rows)
        {
            lines.Add(new string(' ', TextWidth));
        }

        return (lines, TextWidth);
    }

    /// <summary>A small text face from the name, for terminals without colour.</summary>
    public static string[] Text(string name)
    {
        uint hash = 2166136261;
        foreach (char letter in name)
        {
            hash = (hash ^ letter) * 16777619;
        }

        string Pick(string[] options, int shift) => options[(int)((hash >> shift) % (uint)options.Length)];
        string hair = Pick(new[] { "   .-~~-.   ", "   ,;;;;,   ", "   ______   ", "   ((((((   ", "   .----.   ", "   //////   " }, 0);
        string brow = Pick(new[] { "  /      \\  ", "  /''''''\\  ", "  |      |  ", "  /~~~~~~\\  " }, 3);
        string eyes = Pick(new[] { " o  o ", "[o][o]", " -  - ", " ^  ^ ", " .  . ", " O  o " }, 6);
        string nose = Pick(new[] { "  >   ", "  L   ", "   )  ", "  ..  " }, 9);
        // The last mouth is a beard.
        string[] mouths = { " \\__/ ", "  --  ", " ____ ", "  ~~  ", " #### " };
        string mouth = Pick(NameOrigins.CanHaveBeard(name) ? mouths : mouths[..^1], 12);
        string chin = mouth == " #### " ? "   \\####/   " : Pick(new[] { "   \\____/   ", "   `----'   " }, 15);
        return new[] { hair, brow, $"  |{eyes}|  ", $"  |{nose}|  ", $"  |{mouth}|  ", chin };
    }

    /// <summary>A layer: rows from <paramref name="top"/> down, the rest of the 16 rows empty.</summary>
    private static string[] Layer(int top, params string[] rows)
    {
        var layer = Enumerable.Repeat(new string('.', Size), Size).ToArray();
        for (int index = 0; index < rows.Length; index++)
        {
            layer[top + index] = rows[index];
        }

        return layer;
    }
}
