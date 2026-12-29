using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The Facilities tab (design boards 37 to 39). A window of 160x51 shows it
/// all: what each level gives, the parts it helps, whether the team can afford
/// it, a picture of the building and a card for each level. Smaller windows
/// drop the least important blocks and shrink the picture; 80x24 shows the
/// two facilities and the five levels as text.
/// </summary>
public sealed class FacilitiesView
{
    private const int LeftWidth = 50;
    private const int CardWidth = 20;
    private const int CardHeight = 9;
    private const int CardsWidth = FacilityRules.TopLevel * CardWidth + FacilityRules.TopLevel - 1;

    /// <summary>The narrowest body with room for the boxes and a picture next to each other.</summary>
    private const int WideFrom = 100;

    /// <summary>A picture smaller than this is only a smudge.</summary>
    private const int LeastPictureRows = 11;

    private readonly Theme _theme;

    public FacilitiesView(Theme theme)
    {
        _theme = theme;
    }

    public IReadOnlyList<string> Body(TeamSnapshot team, int selected, int width, int height)
    {
        if (team.Facilities.Count == 0)
        {
            return new[] { _theme.Muted(" No facilities yet.") };
        }

        selected = Math.Clamp(selected, 0, team.Facilities.Count - 1);
        return width >= WideFrom && height >= 7 + LeastPictureRows + 3
            ? Wide(team, selected, width, height)
            : Compact(team, selected, width, height);
    }

    /// <summary>The status line: what ENTER buys and what is left afterwards.</summary>
    public static string? Advice(TeamSnapshot team, int selected)
    {
        if (team.Facilities.Count == 0)
        {
            return null;
        }

        FacilitySnapshot facility = team.Facilities[Math.Clamp(selected, 0, team.Facilities.Count - 1)];
        if (Next(facility) is not FacilityLevelSnapshot next)
        {
            return $"{facility.Name} is at the top level.";
        }

        string level = $"{facility.Name} level {next.Level}";
        return team.Budget < next.Cost
            ? $"{level} costs {Money(next.Cost)}. You are {Money(next.Cost - team.Budget)} short."
            : $"{level}: {Rating(facility, next)}. ENTER to buy: {Money(next.Cost)}. You keep {Money(team.Budget - next.Cost)}.";
    }

    // ---- Large windows ---------------------------------------------------

    private IReadOnlyList<string> Wide(TeamSnapshot team, int selected, int width, int height)
    {
        FacilitySnapshot facility = team.Facilities[selected];
        int rightWidth = width - LeftWidth - 2;
        IReadOnlyList<string> left = Left(team, selected, height);

        bool cards = rightWidth >= CardsWidth && height >= CardHeight + LeastPictureRows + 3;
        IReadOnlyList<string> levels = cards ? Cards(facility) : LevelTable(facility, rightWidth);
        int pictureRows = Math.Min(FacilityPicture.Height, height - levels.Count - 3);
        var right = Picture(facility, rightWidth, pictureRows).Concat(levels).ToArray();

        var lines = new List<string>();
        for (int row = 0; row < Math.Max(left.Count, right.Length); row++)
        {
            string a = row < left.Count ? left[row] : string.Empty;
            string b = row < right.Length ? right[row] : string.Empty;
            lines.Add(PadMarkup(a, LeftWidth) + "  " + b);
        }

        return lines;
    }

    /// <summary>The boxes on the left, as roomy as the height allows; the last ones go when it is short.</summary>
    private IReadOnlyList<string> Left(TeamSnapshot team, int selected, int height)
    {
        FacilitySnapshot facility = team.Facilities[selected];
        IReadOnlyList<string> Stack(bool roomy, params IReadOnlyList<string>[] more) =>
            List(team, selected, roomy).Concat(NowAndNext(facility, roomy)).Concat(more.SelectMany(box => box)).ToArray();

        IReadOnlyList<string> parts = PartsBox(facility);
        IReadOnlyList<string>[] options =
        {
            Stack(true, parts, Afford(team, facility, bars: false, notes: true)),
            Stack(false, parts, Afford(team, facility, bars: false, notes: true)),
            Stack(false, parts, Afford(team, facility, bars: false, notes: false)),
            Stack(false, parts, Afford(team, facility, bars: true, notes: false)),
            Stack(false, parts),
            Stack(false)
        };
        return options.FirstOrDefault(option => option.Count <= height) ?? options[^1];
    }

    private IReadOnlyList<string> List(TeamSnapshot team, int selected, bool roomy)
    {
        var body = new List<string> { _theme.Muted(ListRow("FACILITY", "LEVEL", "NEXT LEVEL", "COST")) };
        for (int index = 0; index < team.Facilities.Count; index++)
        {
            FacilitySnapshot facility = team.Facilities[index];
            string row = ListRow(
                facility.Name,
                $"{LevelBar(facility.Level)} {facility.Level}",
                Next(facility) is FacilityLevelSnapshot next ? Rating(facility, next) : "top level",
                Next(facility) is null ? string.Empty : Money(facility.NextUpgradeCost));
            if (roomy)
            {
                body.Add(string.Empty);
            }

            body.Add(index == selected ? _theme.Selected(row) : Markup.Escape(row));
        }

        return Box(_theme, _theme.Header("FACILITIES"), body, LeftWidth);
    }

    private static string ListRow(string name, string level, string next, string cost) =>
        Pad(name, 14) + Pad(level, 10) + Pad(next, 15) + cost.PadLeft(LeftWidth - 4 - 39);

    private IReadOnlyList<string> NowAndNext(FacilitySnapshot facility, bool roomy)
    {
        // Three levels side by side: now, the next one and the top; the first instead once the next is the top.
        int top = facility.Levels[^1].Level;
        FacilityLevelSnapshot[] shown = (facility.Level >= top
                ? new[] { 1, top }
                : facility.Level + 1 == top
                    ? new[] { 1, facility.Level, top }
                    : new[] { facility.Level, facility.Level + 1, top })
            .Distinct()
            .Select(level => facility.Levels[level - 1])
            .ToArray();
        const int labelWidth = 18;
        // Ten columns each, except the last: that is all the box has left.
        string Column(FacilityLevelSnapshot level, string text) => Pad(text, level == shown[^1] ? 8 : 10);
        string Styled(FacilityLevelSnapshot level, string text) => level.Level == facility.Level
            ? _theme.Header(Column(level, text))
            : level.Level == facility.Level + 1
                ? _theme.Good(Column(level, text))
                : Markup.Escape(Column(level, text));
        var body = new List<string>
        {
            new string(' ', labelWidth) + string.Concat(shown.Select(level =>
                _theme.Muted(Column(level, level.Level == facility.Level ? "NOW" : $"LEVEL {level.Level}"))))
        };
        void Row(string label, Func<FacilityLevelSnapshot, string> value)
        {
            if (roomy)
            {
                body.Add(string.Empty);
            }

            body.Add(Pad(label, labelWidth) + string.Concat(shown.Select(level =>
                value(level) == value(facility.Levels[facility.Level - 1]) && level.Level != facility.Level
                    ? Markup.Escape(Column(level, value(level)))
                    : Styled(level, value(level)))));
        }

        Row(char.ToUpperInvariant(facility.Rating[0]) + facility.Rating[1..], level => $"+{level.RatingBonus}");
        Row("Dev success", level => $"+{level.DevSuccess}%");
        if (facility.Levels[0].ProjectSlots is null)
        {
            Row("Parts it helps", _ => facility.Parts.Count.ToString());
        }
        else
        {
            Row("Projects at once", level => $"{level.ProjectSlots}");
        }

        Row("Build time", level => level.RacesSaved == 0 ? "normal" : $"-{Races(level.RacesSaved)}");
        return Box(_theme, _theme.Header($"{facility.Name.ToUpperInvariant()} NOW AND NEXT"), body, LeftWidth);
    }

    private IReadOnlyList<string> PartsBox(FacilitySnapshot facility)
    {
        const int partWidth = 15;
        const int nowWidth = 17;
        int nextWidth = LeftWidth - 4 - partWidth - nowWidth;
        var body = new List<string>
        {
            _theme.Muted(Pad("PART", partWidth) + Pad("NOW", nowWidth) + "NEXT VERSION".PadLeft(nextWidth))
        };
        // Both facilities fill the same box, so nothing jumps when the cursor moves between them.
        bool spaced = facility.Parts.Count <= 3;
        foreach (FacilityPartSnapshot part in facility.Parts)
        {
            if (spaced)
            {
                body.Add(string.Empty);
            }

            body.Add(Pad(part.Name, partWidth) + (part.BuildingSpec is null
                ? Markup.Escape(Pad($"{part.Spec} fitted", nowWidth) +
                    (part.NextVersionCost is int cost ? Money(cost) : "last version").PadLeft(nextWidth))
                : _theme.Good(Pad($"{part.BuildingSpec} in {Races(part.BuildRacesLeft)}", nowWidth) + "building".PadLeft(nextWidth))));
        }

        return Box(_theme, _theme.Header("PARTS IT HELPS"), body, LeftWidth);
    }

    /// <summary>The price against the balance: bars only, with what a race costs, or with the notes as well.</summary>
    private IReadOnlyList<string> Afford(TeamSnapshot team, FacilitySnapshot facility, bool bars, bool notes)
    {
        const int barWidth = 20;
        int scale = Math.Max(1, Math.Max(team.Budget, facility.CostToTop));
        string Bar(string label, int amount, Func<string, string> colour) =>
            Pad(label, 16) +
            colour(_theme.PercentBar((int)Math.Clamp(amount * 100L / scale, 0, 100), barWidth)) +
            _theme.Header(Money(amount).PadLeft(LeftWidth - 4 - 16 - barWidth));

        var body = new List<string>();
        if (notes)
        {
            body.Add(string.Empty);
        }

        body.Add(Bar("Balance", team.Budget, _theme.Lit));
        if (Next(facility) is FacilityLevelSnapshot next)
        {
            int left = team.Budget - next.Cost;
            body.Add(Bar("This level", next.Cost, left < 0 ? _theme.Bad : _theme.Good));
            body.Add(left < 0
                ? Bar("Still short", -left, _theme.Bad)
                : Bar("Left after", left, _theme.Header));
            bool last = next.Level == facility.Levels[^1].Level;
            if (notes)
            {
                body.Add(string.Empty);
                body.Add(last ? string.Empty : Bar($"All to level {facility.Levels[^1].Level}", facility.CostToTop, _theme.Muted));
            }

            if (!bars && team.RacingCost > 0)
            {
                body.Add(string.Empty);
                body.Add(Markup.Escape($"A race costs about {Money(team.RacingCost)} before prizes,"));
                body.Add(Markup.Escape($"so this level costs as much as about {Races(facility.NextCostInRaces)}."));
            }
        }
        else
        {
            body.Add(string.Empty);
            body.Add(Markup.Escape($"{facility.Name} finished: nothing left to buy."));
        }

        if (notes)
        {
            body.Add(string.Empty);
            body.AddRange(Notes(facility).Select(_theme.Muted));
            // The box keeps its height at every level.
            while (body.Count < 14)
            {
                body.Add(string.Empty);
            }
        }

        return Box(_theme, _theme.Header("CAN YOU AFFORD IT"), body, LeftWidth);
    }

    private static string[] Notes(FacilitySnapshot facility) => facility.Name == FacilityRules.WindTunnel
        ? new[]
        {
            "Upgrades work at once and last all career.",
            "The wind tunnel helps the wings and floor. The",
            "factory helps every other part."
        }
        : new[]
        {
            "Upgrades work at once and last all career.",
            "The factory helps every part except the wings",
            "and floor, which use the wind tunnel."
        };

    private IEnumerable<string> Picture(FacilitySnapshot facility, int width, int rows)
    {
        int inner = width - 4;
        IReadOnlyList<string> art = FacilityPicture.Draw(facility.Name, facility.Level, inner, rows, _theme);
        int margin = Math.Max(0, (inner - Visible(art[0])) / 2);
        // A small picture sits in the middle of the room there is.
        int above = Math.Max(0, (rows - art.Count) / 2);
        var body = Enumerable.Repeat(string.Empty, above)
            .Concat(art.Select(line => new string(' ', margin) + line))
            .ToList();
        while (body.Count < rows)
        {
            body.Add(string.Empty);
        }

        body.Add(FacilityPicture.Legend(facility.Level, _theme, inner));
        string title = _theme.Header(facility.Name.ToUpperInvariant()) +
            _theme.Muted($" level {facility.Level} of {facility.Levels[^1].Level}");
        return Box(_theme, title, body, width);
    }

    /// <summary>A card for each level: its building, what it gives, and its price or that it is built.</summary>
    private IReadOnlyList<string> Cards(FacilitySnapshot facility)
    {
        IReadOnlyList<string>[] cards = facility.Levels.Select(level =>
        {
            bool built = level.Level <= facility.Level;
            bool next = level.Level == facility.Level + 1;
            string Text(string text) => built || next ? Markup.Escape(text) : _theme.Muted(text);
            string name = FacilityPicture.PlaceName(facility.Name, level.Level);
            string Edge(string text) => built ? _theme.Header(text) : next ? _theme.Good(text) : _theme.Shadow(text);
            string also = Also(facility, level);
            string price = Money(level.Cost);
            return Card(
                built ? _theme.Header($"L{level.Level}") : next ? _theme.Good($"L{level.Level}") : _theme.Header($"L{level.Level}"),
                new[]
                {
                    built ? _theme.Header(name) : next ? _theme.Good(name) : Text(name),
                    string.Empty,
                    Text(Rating(facility, level)),
                    Text($"dev success +{level.DevSuccess}%"),
                    also.Length == 0 ? string.Empty : Markup.Escape(also),
                    string.Empty,
                    built ? _theme.Good(Built) : next ? _theme.Good($"{price}  ENTER") : Text(price)
                },
                Edge);
        }).ToArray();
        return Enumerable.Range(0, CardHeight)
            .Select(row => string.Join(' ', cards.Select(card => card[row])))
            .ToArray();
    }

    private IReadOnlyList<string> Card(string title, IReadOnlyList<string> body, Func<string, string> edge)
    {
        (char h, string v, string tl, string tr, string bl, string br) = _theme.Ascii
            ? ('-', "|", "+", "+", "+", "+")
            : ('─', "│", "┌", "┐", "└", "┘");
        return body
            .Select(line => $"{edge(v)} {PadMarkup(line, CardWidth - 4)} {edge(v)}")
            .Prepend(edge($"{tl}{h} ") + title + edge($" {new string(h, CardWidth - 5 - Visible(title))}{tr}"))
            .Append(edge(bl + new string(h, CardWidth - 2) + br))
            .ToArray();
    }

    /// <summary>The five levels one to a line, where the cards don't fit.</summary>
    private IReadOnlyList<string> LevelTable(FacilitySnapshot facility, int width)
    {
        int inner = width - 4;
        const int stateWidth = 8;
        IEnumerable<string> body = facility.Levels.Select(level =>
        {
            bool built = level.Level <= facility.Level;
            bool next = level.Level == facility.Level + 1;
            string name = $"L{level.Level} {FacilityPicture.PlaceName(facility.Name, level.Level)}";
            string[] gains =
            {
                $"{Rating(facility, level)}  dev success +{level.DevSuccess}%  {Also(facility, level)}",
                $"{Rating(facility, level)}  {Also(facility, level)}",
                Rating(facility, level)
            };
            int room = inner - stateWidth - 18;
            string text = Pad(name, 18) + Pad(gains.FirstOrDefault(gain => gain.TrimEnd().Length <= room) ?? string.Empty, room);
            string state = (built ? Built : Money(level.Cost)).PadLeft(stateWidth);
            return built ? Markup.Escape(text) + _theme.Good(state)
                : next ? _theme.Good(text + state)
                : _theme.Muted(text + state);
        });
        return Box(_theme, _theme.Header("LEVELS"), body.ToArray(), width);
    }

    // ---- 80x24 -----------------------------------------------------------

    private IReadOnlyList<string> Compact(TeamSnapshot team, int selected, int width, int height)
    {
        const int nameWidth = 12;
        const int levelWidth = 8;
        const int nextWidth = 15;
        const int costWidth = 7;
        int nowWidth = Math.Max(10, width - 1 - nameWidth - levelWidth - nextWidth - costWidth);
        string Row(string name, string level, string now, string next, string cost) =>
            Pad(name, nameWidth) + Pad(level, levelWidth) + Pad(Fit(_theme, now, nowWidth - 1), nowWidth) +
            Pad(next, nextWidth) + cost.PadLeft(costWidth);

        var lines = new List<string>
        {
            " " + _theme.Muted(Row("FACILITY", "LEVEL", "DOES NOW", "NEXT LEVEL", "COST"))
        };
        for (int index = 0; index < team.Facilities.Count; index++)
        {
            FacilitySnapshot facility = team.Facilities[index];
            FacilityLevelSnapshot now = facility.Levels[facility.Level - 1];
            string row = Row(
                facility.Name,
                $"{LevelBar(facility.Level)} {facility.Level}",
                $"{Rating(facility, now)}, dev success +{now.DevSuccess}%",
                Next(facility) is FacilityLevelSnapshot next ? Rating(facility, next) : "top level",
                Next(facility) is null ? string.Empty : Money(facility.NextUpgradeCost));
            lines.Add(" " + (index == selected ? _theme.Selected(row) : Markup.Escape(row)));
        }

        lines.Add(string.Empty);
        FacilitySnapshot chosen = team.Facilities[selected];
        int boxWidth = width - 1;
        int inner = boxWidth - 4;
        string helps = string.Join(", ", chosen.Parts.Select(part => part.Name == part.Name.ToUpperInvariant() ? part.Name : part.Name.ToLowerInvariant()));
        string title = _theme.Header(chosen.Name.ToUpperInvariant()) + "  " +
            _theme.Muted(Fit(_theme, helps, inner - 4 - chosen.Name.Length));
        lines.AddRange(Box(_theme, title, CompactLevels(chosen, inner), boxWidth).Select(line => " " + line));
        lines.Add(string.Empty);
        lines.Add(_theme.Muted(Fit(_theme, " Upgrades work at once and last the whole career. The wind tunnel helps", width)));
        lines.Add(_theme.Muted(Fit(_theme, " the wings and floor; the factory helps every other part.", width)));

        // A tall, narrow window has room for the picture underneath.
        int rows = Math.Min(FacilityPicture.RowsFor(boxWidth - 4), height - lines.Count - 4);
        if (rows >= LeastPictureRows)
        {
            lines.Add(string.Empty);
            lines.AddRange(Picture(chosen, boxWidth, rows).Select(line => " " + line));
        }

        return lines;
    }

    private IReadOnlyList<string> CompactLevels(FacilitySnapshot facility, int inner)
    {
        const int stateWidth = 13;
        return facility.Levels.Select(level =>
        {
            string text = level.Level == 1
                ? $"base {facility.Name.ToLowerInvariant()}"
                : $"{Rating(facility, level)}, dev success +{level.DevSuccess}%" +
                    (Also(facility, level) is { Length: > 0 } also ? $", {also}" : string.Empty);
            string state = level.Level < facility.Level ? _theme.Good(_theme.Ascii ? "done" : "✓")
                : level.Level == facility.Level ? _theme.Good(_theme.Ascii ? "now" : "✓ now")
                : level.Level == facility.Level + 1 ? _theme.Header($"next {Money(level.Cost)}")
                : _theme.Muted(Money(level.Cost));
            int textWidth = inner - stateWidth;
            string line = $"L{level.Level}  {Fit(_theme, text, textWidth - 4)}";
            return PadMarkup(level.Level <= facility.Level + 1 ? Markup.Escape(line) : _theme.Muted(line), textWidth) + state;
        }).ToArray();
    }

    // ---- Words -----------------------------------------------------------

    private string Built => _theme.Ascii ? "built" : "✓ built";

    private string LevelBar(int level)
    {
        int filled = Math.Clamp(level, 0, FacilityRules.TopLevel);
        return new string(_theme.Ascii ? '#' : '■', filled) +
            new string(_theme.Ascii ? '-' : '□', FacilityRules.TopLevel - filled);
    }

    private static FacilityLevelSnapshot? Next(FacilitySnapshot facility) =>
        facility.Levels.FirstOrDefault(level => level.Level == facility.Level + 1);

    private static string Rating(FacilitySnapshot facility, FacilityLevelSnapshot level) =>
        $"{facility.Rating} +{level.RatingBonus}";

    /// <summary>What a level adds besides its points: a project slot or faster builds; empty for the others.</summary>
    private static string Also(FacilitySnapshot facility, FacilityLevelSnapshot level)
    {
        if (level.Level == 1)
        {
            return string.Empty;
        }

        FacilityLevelSnapshot before = facility.Levels[level.Level - 2];
        return level.ProjectSlots > before.ProjectSlots ? $"{(level.ProjectSlots == 3 ? "3rd" : $"{level.ProjectSlots}th")} project slot"
            : level.RacesSaved > before.RacesSaved ? $"builds -{Races(level.RacesSaved)}"
            : string.Empty;
    }

    private static string Races(int races) => races == 1 ? "1 race" : $"{races} races";

    private static string Money(int amount) => CarPartsRenderer.Money(amount);
}
