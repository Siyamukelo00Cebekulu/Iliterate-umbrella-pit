using System.Globalization;
using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// The Sponsors tab. A large window follows design board 56: the sponsor and
/// its deal, the car carrying its name, when the money comes, what each final
/// place pays and the board's targets. Smaller windows list the deal and the
/// targets.
/// </summary>
public sealed class SponsorsView
{
    private const int LeastWidth = 126;
    private const int LeastHeight = 34;
    private const int DealWidth = 58;
    private const int TargetsWidth = 65;
    private const int TimelineRows = 8;

    /// <summary>Rows of the lower boxes with room between the lines, and without.</summary>
    private const int RoomyRows = 19;
    private const int CloseRows = 16;

    private readonly Theme _theme;

    public SponsorsView(Theme theme) => _theme = theme;

    public IReadOnlyList<string> Body(GameSnapshot snapshot, SponsorOutlookSnapshot? outlook, int width, int height) =>
        outlook is not null && width >= LeastWidth && height >= LeastHeight
            ? Wide(outlook, width, Math.Min(height, 43))
            : Compact(snapshot, width, height).ToArray();

    // ---- The large window ------------------------------------------------

    private IReadOnlyList<string> Wide(SponsorOutlookSnapshot outlook, int width, int height)
    {
        int bottom = height >= 40 ? RoomyRows : CloseRows;
        int top = height - bottom;
        int right = width - DealWidth;
        IReadOnlyList<string> car = SponsoredCar(outlook, right, top - TimelineRows).Concat(Timeline(outlook, right)).ToArray();
        return Beside(Deal(outlook, top), car)
            .Concat(Beside(PlaceMoney(outlook, width - TargetsWidth, bottom), Targets(outlook, bottom)))
            .ToArray();
    }

    private static IEnumerable<string> Beside(IReadOnlyList<string> left, IReadOnlyList<string> right) =>
        left.Zip(right, (a, b) => a + b);

    /// <summary>The sponsor's logo and name over what the deal pays, needs and has done so far.</summary>
    private IReadOnlyList<string> Deal(SponsorOutlookSnapshot outlook, int rows)
    {
        const int inner = DealWidth - 4;
        const int labelWidth = 12;
        SponsorIncomeSnapshot sponsor = outlook.Sponsor;
        string Fact(string label, string value) => _theme.Muted(Pad(label, labelWidth)) + value;
        string status = sponsor.Paid ? _theme.Good(sponsor.PaidRound is int round and > 0 ? $"paid in R{round}" : "paid")
            : outlook.Place is not int place ? Markup.Escape("not raced yet")
            : outlook.RacesRun == outlook.Races ? _theme.Bad("not met this season")
            : _theme.Bad($"not met yet: you are P{place}");
        string[] words = sponsor.Name.ToUpperInvariant().Split(' ', 2);
        string name = string.Join(' ', words[0].ToCharArray()) + (words.Length > 1 ? "  " + words[1] : string.Empty);
        name = Fit(_theme, name, inner);
        var facts = new List<string>
        {
            new string(' ', Math.Max(0, (inner - name.Length) / 2 - 1)) + _theme.Header(name),
            string.Empty,
            Fact("Pays", _theme.Header($"{Amount(sponsor.Amount)}, once a season")),
            Fact("Needs", Markup.Escape(sponsor.MinimumPosition == 1 ? "first in the constructors table" : $"top {sponsor.MinimumPosition} in the constructors table")),
            Fact("Checked", Markup.Escape("after every race, not only the last")),
            Fact("Status", status),
            string.Empty,
            _theme.Muted($"Once paid it stays paid, even if you drop to P{sponsor.MinimumPosition + 1}."),
            _theme.Muted("Each new season it pays again, with a new target.")
        };
        // The logo takes what is left, with a clear row above and below it when there is room.
        int free = rows - 2 - facts.Count;
        int logo = Math.Min(free >= 12 ? 10 : free, 10);
        var body = new List<string>();
        if (free > logo)
        {
            body.Add(string.Empty);
        }

        body.AddRange(SponsorPicture.Logo(inner, logo, _theme));
        if (free > logo + 1)
        {
            body.Add(string.Empty);
        }

        body.AddRange(facts);
        return Box(_theme, _theme.Header(Fit(_theme, sponsor.Name.ToUpperInvariant(), 34)) + " " + _theme.Muted("your sponsor"), Filled(body, rows), DealWidth);
    }

    private IReadOnlyList<string> SponsoredCar(SponsorOutlookSnapshot outlook, int width, int rows)
    {
        int inner = width - 4;
        var body = SponsorPicture.SponsoredCar(outlook.Sponsor.Name, inner, Math.Min(12, rows - 3), _theme).ToList();
        while (body.Count < rows - 3)
        {
            body.Add(string.Empty);
        }

        body.Add(_theme.Muted(new string(_theme.Ascii ? '-' : '─', inner)));
        return Box(_theme, _theme.Header("YOUR CAR") + " " + _theme.Muted("carrying their name"), body, width);
    }

    /// <summary>The rounds, the season's end and the next season on one line, with the money each can bring.</summary>
    private IReadOnlyList<string> Timeline(SponsorOutlookSnapshot outlook, int width)
    {
        int inner = width - 4;
        SponsorIncomeSnapshot sponsor = outlook.Sponsor;
        SeasonReview? review = outlook.Review;
        string left = inner >= 90 ? "  " : string.Empty;
        int free = inner - left.Length;
        // The board gives the rounds five columns each, then 22 and 18 for the other two.
        int step = Math.Clamp((free - 32) / outlook.Races, 3, 5);
        int end = step * outlook.Races + (free >= 90 ? 4 : 1);
        int next = end + Math.Max(14, Math.Min(22, (free - end) / 2 + 2));
        bool over = outlook.RacesRun == outlook.Races;
        // Green is where money came from, or where it can come from next.
        int? paying = sponsor.Paid ? sponsor.PaidRound : over ? null : outlook.RacesRun + 1;

        string At(params (int Column, string Markup)[] parts)
        {
            string line = string.Empty;
            foreach ((int column, string markup) in parts)
            {
                line = PadMarkup(line, column) + markup;
            }

            return left + line;
        }

        string rounds = string.Concat(Enumerable.Range(1, outlook.Races).Select(round =>
        {
            string text = Pad($"R{round}", step);
            return round == paying ? _theme.Header(text) : _theme.Muted(text);
        }));
        string mark = _theme.Ascii ? "#" : "■";
        string Line(int length) => _theme.Muted(new string(_theme.Ascii ? '-' : '─', Math.Max(0, length)));
        string marks = string.Concat(Enumerable.Range(1, outlook.Races).Select(round =>
            (round == paying ? _theme.Good(mark) : _theme.Muted(mark)) + Line(round == outlook.Races ? end - (step * (outlook.Races - 1)) - 1 : step - 1)));

        string pays = sponsor.Paid ? $"{Amount(sponsor.Amount)} paid" : $"{Amount(sponsor.Amount)} from {sponsor.Name}";
        string when = sponsor.Paid ? sponsor.PaidRound is int round and > 0 ? $"in R{round}, and it stays paid" : "and it stays paid"
            : over ? "not this season"
            : sponsor.MinimumPosition == 1 ? "the first time you lead"
            : $"the first time you are in the top {sponsor.MinimumPosition}";
        if (when.Length >= end)
        {
            when = $"once you are in the top {sponsor.MinimumPosition}";
        }

        string bonus = review is null ? $"{Amount(outlook.TargetBonus)} or more" : review.SponsorBonus > 0 ? $"{Amount(review.SponsorBonus)} paid" : "missed";
        string funding = review is null
            ? $"{Amount(outlook.Places[^1].Funding)} to {Amount(outlook.Places[0].Funding)}"
            : $"{Amount(review.NextSeasonFunding)} for P{review.ConstructorsPosition}";
        Func<string, string> first = sponsor.Paid || !over ? _theme.Good : _theme.Bad;
        Func<string, string> second = review is { SponsorBonus: 0 } ? _theme.Bad : _theme.Good;
        // The words stand under the round they are about, as far right as there is room.
        int under = Math.Clamp(((paying ?? 1) - 1) * step, 0, Math.Max(0, end - 2 - Math.Max(pays.Length, when.Length)));
        string note = review is null
            ? "The last two depend on where you finish the season."
            : $"Finishing P{review.ConstructorsPosition} decided the last two.";
        return Box(
            _theme,
            _theme.Header("WHEN THE MONEY COMES"),
            new[]
            {
                At((0, rounds), (end, _theme.Header("SEASON ENDS")), (next, _theme.Header("NEXT SEASON"))),
                At((0, marks), (end, second(mark) + Line(next - end - 1)), (next, _theme.Good(mark) + Line(free - next - 1 - left.Length))),
                At((under, first(Fit(_theme, pays, end - 1))), (end, second("Target bonus")), (next, _theme.Good("New funding"))),
                At((under, Markup.Escape(Fit(_theme, when, end - 1))), (end, Markup.Escape(bonus)), (next, Markup.Escape(Fit(_theme, funding, free - next)))),
                string.Empty,
                left + _theme.Muted(Fit(_theme, note, free))
            },
            width);
    }

    /// <summary>One bar a final place: next season's funding, the target bonus and the sponsor on top of each other.</summary>
    private IReadOnlyList<string> PlaceMoney(SponsorOutlookSnapshot outlook, int width, int rows)
    {
        int inner = width - 4;
        IReadOnlyList<PlaceMoneySnapshot> places = outlook.Places;
        int step = Math.Clamp((inner - 2) / places.Count, 5, 8);
        int barDots = Math.Min(9, (step - 1) * 2 - 1);
        int left = Math.Min(5, Math.Max(0, (inner - step * places.Count) / 2 + 1));
        // Under the bars go the places, the colours and a line of words; the amount stands on the bar.
        int plot = rows - 2 - 3;
        var canvas = new DotCanvas(_theme, inner, plot);
        int highest = places.Max(place => place.Total);
        int most = canvas.DotsHigh - 7;
        int Dots(int amount) => (int)Math.Round(amount * (double)most / highest);
        string labels = string.Empty;
        foreach (PlaceMoneySnapshot place in places)
        {
            int column = left + (place.Position - 1) * step;
            int funding = Dots(place.Funding);
            int bonus = Dots(place.Funding + place.Bonus);
            int total = Dots(place.Total);
            int bottom = canvas.DotsHigh - 1;
            canvas.Bar(column * 2, bottom, barDots, funding, DotInk.Muted, '.');
            canvas.Bar(column * 2, bottom - funding, barDots, bonus - funding, DotInk.Lit, '+');
            canvas.Bar(column * 2, bottom - bonus, barDots, total - bonus, DotInk.Header, '#');
            string amount = Millions(place.Total);
            canvas.Word(column, (canvas.DotsHigh - total) / 4 - 1, place.Position <= outlook.Target ? _theme.Header(amount) : _theme.Bad(amount));
            string name = $"P{place.Position}";
            labels = PadMarkup(labels, column) + (place.Position == outlook.Target ? _theme.Good(name)
                : place.Position == outlook.Place ? _theme.Selected(name)
                : place.Position < outlook.Target ? _theme.Header(name)
                : _theme.Muted(name));
        }

        string block = _theme.Ascii ? string.Empty : "██";
        string Key(Func<string, string> ink, string ascii, string text) => ink(block.Length == 0 ? ascii : block) + " " + _theme.Muted(text);
        string[] keys =
        {
            Key(_theme.Muted, "..", "next season's funding"),
            Key(_theme.Lit, "++", "target bonus"),
            Key(_theme.Header, "##", outlook.Sponsor.Name)
        };
        string legend = string.Join("   ", keys);
        if (Visible(legend) > inner - left)
        {
            legend = string.Join("  ", Key(_theme.Muted, "..", "funding"), Key(_theme.Lit, "++", "bonus"), Key(_theme.Header, "##", outlook.Sponsor.Name));
        }

        string cost = $"P{outlook.Target + 1} pays {Amount(outlook.CostOfMissing)} less than P{outlook.Target}";
        string[] captions = outlook.Review is { } review
            ? new[] { $"You finished P{review.ConstructorsPosition}." }
            : outlook.CostOfMissing == 0 ? Array.Empty<string>()
            : outlook.Sponsor.Paid ? new[] { $"{cost}. {outlook.Sponsor.Name} has already paid.", $"{cost}." }
            : new[] { $"{cost}, if you were never in the top {outlook.Sponsor.MinimumPosition} during the season.", $"{cost}." };
        var body = canvas.Lines().ToList();
        body.Add(labels);
        body.Add(new string(' ', left) + legend);
        Func<string, string> verdict = outlook.Review is { TargetMet: false } ? _theme.Bad : _theme.Good;
        body.Add(verdict(captions.FirstOrDefault(caption => caption.Length <= inner) ?? string.Empty));
        string title = _theme.Header("WHAT YOUR FINAL PLACE PAYS") + " " +
            _theme.Muted(inner >= 70 ? $"{Symbol} million, all three together" : $"{Symbol} million");
        return Box(_theme, title, body, width);
    }

    /// <summary>The two places the board asks for, where you are now, and what meeting or missing them does.</summary>
    private IReadOnlyList<string> Targets(SponsorOutlookSnapshot outlook, int rows)
    {
        const int inner = TargetsWidth - 4;
        bool roomy = rows >= RoomyRows;
        var body = new List<string>();
        body.AddRange(Ladder("CONSTRUCTORS", outlook.Target, outlook.Place, outlook.Places.Count, "You are", inner));
        if (roomy)
        {
            body.Add(string.Empty);
        }

        body.AddRange(Ladder("BEST DRIVER", outlook.DriverTarget, outlook.DriverPlace, outlook.Drivers, "Your best driver is", inner));
        if (roomy)
        {
            body.Add(string.Empty);
            body.Add(string.Empty);
        }

        const int labelWidth = 12;
        string Rule(Func<string, string> ink, string label, string text) => ink(Pad(label, labelWidth)) + Markup.Escape(Fit(_theme, text, inner - labelWidth));
        if (outlook.Review is { } review)
        {
            body.Add(review.TargetMet
                ? Rule(_theme.Good, "Target met", $"The bonus of {Amount(review.SponsorBonus)} is paid.")
                : Rule(_theme.Bad, "Missed", review.Verdict == BoardVerdict.Sacked ? "Two in a row: the board lets you go." : "No bonus, and a warning."));
            if (!review.CareerOver)
            {
                body.Add(Rule(_theme.Header, "Next year", review.NextConstructorsTarget == 1
                    ? "The board wants the title."
                    : $"The board wants P{review.NextConstructorsTarget} or better."));
            }
        }
        else
        {
            body.Add(Rule(_theme.Good, $"Meet P{outlook.Target}", outlook.Target > 1
                ? $"Bonus of {Amount(outlook.TargetBonus)}, and {Amount(outlook.BonusPerPlace)} more per place above."
                : $"Bonus of {Amount(outlook.TargetBonus)}."));
            if (outlook.LastChance)
            {
                body.Add(Rule(_theme.Bad, "Miss it", "You missed last season too, so you lose the job."));
            }
            else
            {
                body.Add(Rule(_theme.Lit, "Miss once", "No bonus, and a warning."));
                body.Add(Rule(_theme.Bad, "Miss twice", "Two in a row and you lose the job."));
            }

            if (roomy)
            {
                body.Add(string.Empty);
            }

            body.Add(_theme.Muted("Next year asks for one place better than you finish,"));
            body.Add(_theme.Muted("or the same place if you are already in the top three."));
        }

        return Box(_theme, _theme.Header("SEASON TARGETS") + " " + _theme.Muted("set by the board"), Filled(body, rows), TargetsWidth);
    }

    /// <summary>A target as a row of places, green down to the one that is asked for: four lines.</summary>
    private IReadOnlyList<string> Ladder(string title, int target, int? place, int count, string who, int inner)
    {
        int step = Math.Max(2, inner / Math.Max(1, count));
        string mark = new(_theme.Ascii ? '#' : '■', step - 1);
        string bar = string.Join(' ', Enumerable.Range(1, count).Select(position =>
            position == place ? _theme.Header(mark) : position <= target ? _theme.Good(mark) : _theme.Shadow(mark)));
        // Your place and the target are always named; the others where there is room.
        var names = new SortedDictionary<int, (string Text, int Position)>();
        foreach (int position in new[] { place ?? target, target, 1 }
            .Concat(Enumerable.Range(1, count).Where(position => position % 2 == 0))
            .Concat(Enumerable.Range(1, count)))
        {
            string text = position < 10 || step > 3 ? $"P{position}" : position.ToString(CultureInfo.InvariantCulture);
            int start = (position - 1) * step;
            bool even = step > 3 || position % 2 == 0 || position == 1 || position == place || position == target;
            if (even && names.All(name => start > name.Key + name.Value.Text.Length || start + text.Length < name.Key))
            {
                names[start] = (text, position);
            }
        }

        string labels = string.Empty;
        foreach ((int start, (string text, int position)) in names)
        {
            labels = PadMarkup(labels, start) +
                (position == place ? _theme.Header(text) : position == target ? _theme.Good(text) : _theme.Muted(text));
        }

        int behind = (place ?? 0) - target;
        return new[]
        {
            Spread(_theme.Header(title), _theme.Good(target == 1 ? "P1" : $"P{target} or better"), step * count - 1),
            bar,
            labels,
            place is null ? _theme.Muted("No place yet: it counts from the first race.")
                : behind <= 0 ? _theme.Good($"{who} P{place}: on target.")
                : _theme.Bad($"{who} P{place}: {behind} place{(behind == 1 ? string.Empty : "s")} short.")
        };
    }

    private static IReadOnlyList<string> Filled(List<string> body, int rows)
    {
        while (body.Count < rows - 2)
        {
            body.Add(string.Empty);
        }

        return body.Take(rows - 2).ToArray();
    }

    // ---- The small window ------------------------------------------------

    private IEnumerable<string> Compact(GameSnapshot snapshot, int width, int height)
    {
        TeamSnapshot team = snapshot.Team!;
        int constructors = TeamViewRenderer.ConstructorsPlace(snapshot);
        var lines = new List<string> { " " + _theme.Header("SPONSORS") };
        const int nameWidth = 20;
        const int paysWidth = 12;
        const int statusWidth = 16;
        int needsWidth = Math.Max(10, width - 1 - nameWidth - paysWidth - statusWidth);
        lines.Add(" " + _theme.Muted(Pad("NAME", nameWidth) + Pad("PAYS", paysWidth) + Pad("NEEDS", needsWidth) + "STATUS"));
        foreach (SponsorSnapshot sponsor in team.Sponsors ?? Array.Empty<SponsorSnapshot>())
        {
            string status = sponsor.Paid ? _theme.Good(_theme.Ascii ? "paid" : "✓ paid")
                : !TeamViewRenderer.Raced(snapshot) ? Markup.Escape($"target: top {sponsor.MinimumPosition}")
                : sponsor.ObjectiveMet ? _theme.Good(_theme.Ascii ? "met, will pay" : "✓ met, will pay")
                : _theme.Bad(_theme.Ascii ? "not met" : "✗ not met");
            lines.Add(" " + Markup.Escape(
                Pad(Fit(_theme, sponsor.Name, nameWidth - 1), nameWidth) +
                Pad(CarPartsRenderer.Money(sponsor.PaymentAmount), paysWidth) +
                Pad(Fit(_theme, sponsor.ObjectiveDescription, needsWidth - 1), needsWidth)) + status);
        }

        if (team.Sponsors is not { Count: > 0 })
        {
            lines.Add(" " + _theme.Muted("No sponsors signed."));
        }

        lines.Add(string.Empty);
        lines.Add(" " + _theme.Header("SEASON TARGETS"));
        SeasonSnapshot? season = snapshot.Season;
        if (season is null)
        {
            lines.Add(" " + _theme.Muted("Targets are set when the season starts."));
            return lines;
        }

        int bestDriver = TeamViewRenderer.BestDriverPlace(snapshot);
        lines.Add(Target("Constructors", season.ConstructorsTargetPosition, constructors, width));
        lines.Add(Target("Best driver", season.Objective.MaximumFinalPosition, bestDriver, width));
        lines.Add(string.Empty);
        string outcome = season.Outcome switch
        {
            SeasonOutcome.Won => "Season won. " + (season.OutcomeExplanation ?? string.Empty),
            SeasonOutcome.Lost => "Season lost. " + (season.OutcomeExplanation ?? string.Empty),
            _ => "Meet both targets by the final round to win the season."
        };
        lines.Add(" " + _theme.Muted(Fit(_theme, outcome.Trim(), width - 1)));
        lines.AddRange(TargetTable(snapshot, season, width, height - lines.Count - 1));
        return lines;
    }

    /// <summary>
    /// For a taller window: the constructors' table with a line under the
    /// place the board asks for, so the gap to the target can be seen.
    /// </summary>
    private IEnumerable<string> TargetTable(GameSnapshot snapshot, SeasonSnapshot season, int width, int rows)
    {
        ChampionshipStandingSnapshot[] table = season.ConstructorStandings.ToArray();
        int target = season.ConstructorsTargetPosition;
        // The box, its heading and the target line take four rows.
        if (rows < table.Length + 4)
        {
            yield break;
        }

        bool raced = TeamViewRenderer.Raced(snapshot);
        int inner = width - 5;
        var body = new List<string> { _theme.Muted($"{"#",3}  {Pad("CONSTRUCTOR", 26)}{"POINTS",6}") };
        for (int index = 0; index < table.Length; index++)
        {
            string row = $"{(raced ? (index + 1).ToString() : "-"),3}  {Pad(Fit(_theme, table[index].Name, 25), 26)}{table[index].Points,6}";
            body.Add(table[index].Name == snapshot.Team?.Name ? _theme.Good(row) : Markup.Escape(row));
            if (index + 1 == target)
            {
                string label = $" target P{target} ";
                char dash = _theme.Ascii ? '-' : '─';
                body.Add(_theme.Muted(new string(dash, 3)) + _theme.Header(label) + _theme.Muted(new string(dash, Math.Max(0, Math.Min(37, inner) - 3 - label.Length))));
            }
        }

        yield return string.Empty;
        foreach (string line in Box(_theme, _theme.Header("WHO STANDS BETWEEN YOU AND THE TARGET"), body, width - 1))
        {
            yield return " " + line;
        }
    }

    private string Target(string name, int target, int now, int width)
    {
        string nowText = now <= 0 ? "--" : $"P{now}";
        bool onTrack = now > 0 && now <= target;
        string state = now <= 0 ? _theme.Muted("no races yet")
            : onTrack ? _theme.Good("on track")
            : _theme.Bad($"{now - target} place{(now - target == 1 ? string.Empty : "s")} short");
        return " " + Markup.Escape(Pad(name, 15)) + _theme.Muted("target ") + _theme.Header(Pad($"P{target}", 5)) +
            _theme.Muted("now ") + (onTrack ? _theme.Good(Pad(nowText, 6)) : Markup.Escape(Pad(nowText, 6))) + state;
    }

    // ---- The status line -------------------------------------------------

    public static string? Advice(GameSnapshot snapshot, SponsorOutlookSnapshot? outlook)
    {
        if (outlook is null)
        {
            SponsorSnapshot? open = snapshot.Team?.Sponsors?.FirstOrDefault(item => !item.Paid);
            return snapshot.Season is not null && !TeamViewRenderer.Raced(snapshot)
                ? "Nothing is won or lost yet: the targets count from the first race."
                : open is null
                    ? "Every sponsor has paid."
                    : $"{open.Name} pays {CarPartsRenderer.Money(open.PaymentAmount)} once you {TeamViewRenderer.LowerFirst(open.ObjectiveDescription)}.";
        }

        SponsorIncomeSnapshot sponsor = outlook.Sponsor;
        if (outlook.Review is { } review)
        {
            return review.TargetMet
                ? $"The season is over: P{review.ConstructorsPosition} meets the target, and {Amount(review.SponsorBonus)} is paid."
                : $"The season is over: P{review.ConstructorsPosition} misses the P{review.ConstructorsTarget} target, so there is no bonus.";
        }

        return sponsor.Paid
            ? $"{sponsor.Name} has paid. Finish P{outlook.Target} or better for {Amount(outlook.TargetBonus)} more."
            : sponsor.MinimumPosition == 1
                ? $"Lead after any race and {sponsor.Name} pays {Amount(sponsor.Amount)} at once."
                : $"Be in the top {sponsor.MinimumPosition} after any race and {sponsor.Name} pays {Amount(sponsor.Amount)} at once.";
    }

    // ---- Words -----------------------------------------------------------

    private static string Symbol => NumberFormatInfo.CurrentInfo.CurrencySymbol;

    private static string Millions(int amount) => (amount / 1_000_000d).ToString("0.##", CultureInfo.CurrentCulture);

    /// <summary>"R 750k", "R 1M", "R 2,75M".</summary>
    private static string Amount(int amount) => amount >= 1_000_000 ? $"{Symbol} {Millions(amount)}M" : $"{Symbol} {amount / 1_000}k";
}
