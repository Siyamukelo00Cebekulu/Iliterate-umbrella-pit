using PaddockMaster.Cli.RaceDisplay;
using PaddockMaster.Core;
using Spectre.Console;
using static PaddockMaster.Cli.Screens.PeopleLayout;
using static PaddockMaster.Cli.Screens.TextBlocks;

namespace PaddockMaster.Cli.Screens;

/// <summary>
/// Who works where (design board 71): each car's driver and race engineer,
/// what changing the engineers over would do, and the jobs for the next race.
/// </summary>
public sealed class WorkRenderer
{
    public const string MenuLabel = "Who works where";
    public const string Hints = "UP/DOWN person  LEFT/RIGHT job  ENTER take the suggestion  X swap the engineers  ESC back";
    public const string ShortHints = "UP/DOWN person  LEFT/RIGHT job  ENTER suggested  X swap  ESC back";
    private const int CarWidth = 52;
    private const int SideWidth = 50;
    private const int TopRows = 22;
    private const int BottomRows = WideRows - TopRows - 1;
    private readonly Theme _theme;

    public WorkRenderer(Theme theme) => _theme = theme;

    public static string Name(StaffJob job) => job.ToString().ToUpperInvariant();

    /// <summary>The status line: the suggested jobs that are not given yet.</summary>
    public static string Advice(WorkBoardSnapshot board, int index)
    {
        WorkJobSnapshot[] other = board.Jobs.Where(job => !job.Busy && job.Job == StaffJob.None).ToArray();
        if (other.Length > 0)
        {
            return "Suggested: " + string.Join(", ", other.Select(job => $"{job.Suggested.ToString().ToLowerInvariant()} for {job.Name}")) + ". ENTER gives the job.";
        }

        return board.Jobs.ElementAtOrDefault(index) is WorkJobSnapshot chosen
            ? chosen.Busy ? $"{chosen.Name} is busy with the new contracts until after the next race." : $"{chosen.Name}: {chosen.Worth}."
            : "Hire race engineers on the Staff market to give them jobs.";
    }

    public IReadOnlyList<string> Body(GameSnapshot snapshot, WorkBoardSnapshot board, int selected, int width, int height)
    {
        if (!IsWide(width, height))
        {
            return Compact(board, selected, width, height);
        }

        var lines = new List<string>(Row(1, Car(snapshot, board.Cars[0]), Car(snapshot, board.Cars[1]), Swap(board, width - 2 * CarWidth - 2)))
        {
            string.Empty
        };
        lines.AddRange(Row(2, Jobs(board, selected, width - SideWidth - 2), Trade(board)));
        return lines;
    }

    // ---- The large window ------------------------------------------------

    private IReadOnlyList<string> Car(GameSnapshot snapshot, WorkCarSnapshot car)
    {
        const int inner = CarWidth - 4;
        const int beside = inner - 18;
        string Short(string text) => Fit(_theme, text, beside);
        var body = new List<string>();
        body.AddRange(car.DriverName is not string driver
            ? new[] { _theme.Bad("No driver: sign one on the Driver market.") }.Concat(Enumerable.Repeat(string.Empty, Faces.Rows - 1))
            : Portrait(_theme, driver, 0, Outfit.RaceSuit, new[]
            {
                _theme.Header(Short(driver.ToUpperInvariant())),
                _theme.Muted("Driver, ") + Markup.Escape(Age(car.DriverAge)),
                Fact(_theme, "Pace", _theme.Header($"{car.Pace}"), 10),
                Fact(_theme, "Still has", car.Room switch
                {
                    <= 0 => _theme.Muted("no room to grow"),
                    <= 4 => Markup.Escape("a little to gain"),
                    _ => _theme.Good("a lot to gain")
                }, 10)
            }));
        body.Add(string.Empty);
        if (car.EngineerName is not string engineer)
        {
            body.Add(_theme.Bad("No race engineer: the car"));
            body.Add(_theme.Bad($"works like one rated {StaffRules.VacantRating}."));
            return Panel(_theme, $"CAR {car.Car}", string.Empty, body, CarWidth, TopRows);
        }

        int age = snapshot.Team?.Staff.FirstOrDefault(member => member.Name == engineer)?.Age ?? 0;
        body.AddRange(Portrait(_theme, engineer, age, Outfit.Shirt, new[]
        {
            _theme.Header(Short(engineer.ToUpperInvariant())),
            _theme.Muted("Race engineer"),
            Fact(_theme, "Rating", _theme.Header($"{car.EngineerRating}"), 10),
            Fact(_theme, "Adds", Worth($"{Signed(car.Adds, "0")} pace", car.Adds), 10),
            Fact(_theme, "Together", car.Together > 0
                ? _theme.Good(Fit(_theme, $"{Races(car.RacesTogether)}, +{car.Together}", beside - 10))
                : Markup.Escape(Races(car.RacesTogether)), 10),
            Fact(_theme, "Growth", Worth($"{Signed(car.GrowthPercent, "0")}%", car.GrowthPercent), 10)
        }));
        return Panel(_theme, $"CAR {car.Car}", string.Empty, body, CarWidth, TopRows);
    }

    private string Worth(string text, int value) => value > 0 ? _theme.Good(text) : value < 0 ? _theme.Bad(text) : _theme.Muted(text);

    private IReadOnlyList<string> Swap(WorkBoardSnapshot board, int width)
    {
        int inner = width - 4;
        string Compare(string label, int now, int then, string text, string changed) =>
            _theme.Muted(Pad(Fit(_theme, label, 21), 22)) + _theme.Header(Pad(text, 11)) +
            (then > now ? _theme.Good(changed) : then < now ? _theme.Bad(changed) : _theme.Muted(changed));
        var body = new List<string> { string.Empty, _theme.Muted(Pad(string.Empty, 22) + Pad("AS NOW", 11) + "SWAPPED") };
        foreach (WorkCarSnapshot car in board.Cars.Where(car => car.DriverName is not null))
        {
            body.Add(Compare($"{Last(car.DriverName!)} races like", car.RacesLike, car.RacesLikeSwapped, $"{car.RacesLike}", $"{car.RacesLikeSwapped}"));
            body.Add(string.Empty);
        }

        foreach (WorkCarSnapshot car in board.Cars.Where(car => car.DriverName is not null && car.Room > 0))
        {
            body.Add(Compare(
                $"{Last(car.DriverName!)} grows", car.GrowthPercent, car.GrowthPercentSwapped,
                $"{Signed(car.GrowthPercent, "0")}%", $"{Signed(car.GrowthPercentSwapped, "0")}%"));
            body.Add(string.Empty);
        }

        body.Add(string.Empty);
        body.AddRange(Words(_theme, "Working together: +1 pace after six races, +2 after twelve. A swap starts it again.", inner));
        body.Add(string.Empty);
        body.AddRange(Words(_theme, "The better engineer helps most beside the driver with the most to gain.", inner));
        return Panel(_theme, "SWAP THE ENGINEERS?", "press X", body, width, TopRows);
    }

    private string Choices(WorkJobSnapshot job) => string.Join(" ", job.Jobs.Select(item =>
        item == job.Job ? _theme.Selected($" {Name(item)} ") : _theme.Muted($" {Name(item)} ")));

    private IReadOnlyList<string> Jobs(WorkBoardSnapshot board, int selected, int width)
    {
        int inner = width - 4;
        const int nameWidth = 22;
        var body = new List<string>();
        for (int index = 0; index < board.Jobs.Count; index++)
        {
            WorkJobSnapshot job = board.Jobs[index];
            string name = Pad(Fit(_theme, job.Name, nameWidth - 1), nameWidth);
            body.Add(string.Empty);
            body.Add(Pick(_theme, (index == selected ? _theme.Header(name) : Markup.Escape(name)) + Choices(job), inner, index == selected));
            body.Add(Pick(
                _theme,
                _theme.Muted(Pad(StaffRenderer.SeatLabel(job.Role, job.Seat), nameWidth)) + " " +
                    (job.Job == StaffJob.None ? _theme.Bad(job.Worth) : _theme.Good(Fit(_theme, job.Worth, inner - nameWidth - 2))),
                inner,
                index == selected && !_theme.NoColor));
            body.Add(string.Empty);
        }

        if (board.Jobs.Count == 0)
        {
            body.Add(_theme.Muted("You have no race engineers and no HR manager."));
        }

        body.Add(Rule(_theme, inner));
        body.Add(_theme.Section("SCOUT") + _theme.Muted(" closes in on one driver's range. ") +
            _theme.Section("CONTRACTS") + _theme.Muted($" takes {JobRules.ContractDiscount * 100:0}% off what people ask to renew."));
        body.Add(_theme.Section("REST") + _theme.Muted(" does nothing now. Everyone keeps the job they have until you change it."));
        return Panel(_theme, $"JOBS BEFORE {(board.NextCircuit ?? "THE NEXT RACE").ToUpperInvariant()}", "one job each", body, width, BottomRows);
    }

    private IReadOnlyList<string> Trade(WorkBoardSnapshot board)
    {
        const int inner = SideWidth - 4;
        var body = new List<string> { string.Empty };
        void Add(string head, string text)
        {
            string[] lines = Help.HelpContent.Wrap($"{head} {text}", inner).ToArray();
            body.Add(_theme.Section(head) + _theme.Muted(lines[0][head.Length..]));
            body.AddRange(lines.Skip(1).Select(_theme.Muted));
            body.Add(string.Empty);
        }

        Add("SETUP", $"helps one race: practice at {board.NextCircuit ?? "the next circuit"} starts with {JobRules.PreparedSetup}% done. Then it is gone.");
        Add("COACH", $"helps every race after: the driver grows {DriverGrowthRules.Coaching * 100:0}% faster, for good.");
        Add("So", "coach early and with the young, and prepare late and at circuits that suit you.");
        Add("Setup", "is not a shortcut: 100% is still the most a car can have.");
        return Panel(_theme, "THE TRADE", string.Empty, body, SideWidth, BottomRows);
    }

    // ---- The small window ------------------------------------------------

    private IReadOnlyList<string> Compact(WorkBoardSnapshot board, int selected, int width, int height)
    {
        var lines = new List<string>
        {
            " " + _theme.Muted(Pad("CAR", 4) + Pad("DRIVER", 19) + Pad("PACE", 6) + Pad("ENGINEER", 19) + Pad("RATED", 7) + Pad("TOGETHER", 10) + "GROWTH")
        };
        foreach (WorkCarSnapshot car in board.Cars)
        {
            lines.Add(" " + _theme.Muted(Pad($"{car.Car}", 4)) + _theme.Header(Pad(Fit(_theme, car.DriverName ?? "no driver", 18), 19)) +
                Markup.Escape(Pad($"{car.Pace}", 6) + Pad(Fit(_theme, car.EngineerName ?? "nobody", 18), 19) + Pad($"{car.EngineerRating}", 7) + Pad(Races(car.RacesTogether), 10)) +
                Worth($"{Signed(car.GrowthPercent, "0")}%", car.GrowthPercent));
        }

        string swap = string.Join(", ", board.Cars.Where(car => car.DriverName is not null)
            .Select(car => $"{Last(car.DriverName!)} {car.RacesLike} to {car.RacesLikeSwapped}"));
        lines.Add(" " + _theme.Muted(Fit(_theme, $"X swaps the engineers. Racing like: {swap}", width - 2)));
        lines.Add(Rule(_theme, width));
        lines.Add(" " + _theme.Header(Fit(_theme, $"JOBS BEFORE {(board.NextCircuit ?? "THE NEXT RACE").ToUpperInvariant()}", width - 2)));
        for (int index = 0; index < board.Jobs.Count; index++)
        {
            WorkJobSnapshot job = board.Jobs[index];
            string name = Pad(Fit(_theme, job.Name, 18), 19);
            lines.Add(Pick(
                _theme,
                (index == selected ? _theme.Header(name) : Markup.Escape(name)) + _theme.Muted(Pad(StaffRenderer.SeatLabel(job.Role, job.Seat), 17)) + Choices(job),
                width,
                index == selected));
            lines.Add("   " + (job.Job == StaffJob.None ? _theme.Bad(job.Worth) : _theme.Good(Fit(_theme, job.Worth, width - 4))));
        }

        lines.Add(string.Empty);
        lines.Add(" " + _theme.Muted(Fit(_theme, "Setup helps one race. Coaching helps every race after it.", width - 2)));
        return lines.Take(height).ToArray();
    }
}
