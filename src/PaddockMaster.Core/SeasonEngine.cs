namespace PaddockMaster.Core;

public static class SeasonEngine
{
    public const int EventCount = 10;

    private static readonly int[] Points =
        { 25, 18, 15, 12, 10, 8, 6, 4, 2, 1 };

    public static Season Create(
        League league,
        int seed,
        string objectiveName,
        int maximumFinalDriverPosition,
        int constructorsTargetPosition,
        string playerTeamName,
        Team? playerTeam = null,
        IReadOnlyList<Team>? aiTeams = null,
        RaceLength length = RaceLength.Half)
    {
        string[] names = SeasonCalendar.Circuits
            .Select(circuit => circuit.Name)
            .ToArray();

        var random = new SeededRandom(seed);
        var calendar = names.Select((name, index) => new SeasonEvent(
            random.NextGuid(),
            name,
            SeasonCalendar.Find(name).LapsFor(length),
            seed + index + 1,
            false,
            null,
            null,
            Length: length)).ToList();

        var driverStandings = league.Teams
            .SelectMany(team =>
            {
                Team? roster = team.Name == playerTeamName
                    ? playerTeam
                    : aiTeams?.FirstOrDefault(candidate => candidate.Id == team.Id);
                string[] driverNames = roster?.Drivers
                    .Take(2)
                    .Select(driver => driver.Name)
                    .ToArray() ?? Array.Empty<string>();
                if (driverNames.Length > 0)
                {
                    return driverNames.Select(name => new ChampionshipStanding(
                        name,
                        team.Name,
                        0,
                        0));
                }

                if (roster is not null)
                {
                    return Array.Empty<ChampionshipStanding>();
                }

                return Enumerable.Range(1, 2)
                    .Select(driverIndex => new ChampionshipStanding(
                        GetOpponentDriverName(team.Name, driverIndex),
                        team.Name,
                        0,
                        0));
            })
            .ToArray();

        var constructorStandings = league.Teams
            .Select(team => new ChampionshipStanding(team.Name, team.Name, 0, 0))
            .ToArray();

        return new Season(
            random.NextGuid(),
            playerTeamName,
            calendar,
            0,
            driverStandings,
            constructorStandings,
            new Objective(objectiveName, maximumFinalDriverPosition, false),
            constructorsTargetPosition,
            SeasonOutcome.InProgress,
            null);
    }

    /// <summary>Race pace a car's practice setup is worth (0 with no weekend).</summary>
    private static int SetupBonus(WeekendState? weekend, string driverName) =>
        WeekendRules.SetupBonus(weekend?.Cars.FirstOrDefault(car => car.DriverName == driverName)?.Setup ?? 0);

    /// <summary>The setup a car runs: the player's choice, the crew's, or a rival team's own.</summary>
    private static CarSetup SetupOf(
        RaceEntry entry,
        string playerTeamName,
        CircuitProfile circuit,
        WeekendState? weekend,
        bool wetRace)
    {
        string driver = entry.DriverName ?? entry.TeamName;
        if (entry.TeamName != playerTeamName)
        {
            return CarSetupRules.Rival(circuit, entry.TeamName, driver, wetRace);
        }

        CarWeekend? own = weekend?.Cars.FirstOrDefault(car => car.DriverName == driver);
        return own?.Dialled ?? CarSetupRules.Crew(circuit, driver, own?.Areas, wetRace);
    }

    public static IReadOnlyList<RaceEntry> BuildGrid(
        Team playerTeam,
        League league,
        SeededRandom random,
        PracticeResult? practice = null,
        IReadOnlyList<Team>? aiTeams = null,
        int eventIndex = 0,
        WeekendState? weekend = null,
        CircuitProfile? circuit = null,
        bool wetRace = false)
    {
        if (eventIndex < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(eventIndex));
        }

        // Weekend form: how well each car and driver suit this event, the same
        // in qualifying and the race. Drawn from its own stream so the rest
        // of the grid is unchanged.
        var form = new SeededRandom(random.State ^ 0x9E3779B97F4A7C15UL);
        var entries = new List<RaceEntry>();
        // Each car carries its own driver's pace; the team build uses the best driver.
        RaceEntry teamEntry = PlayerRaceEntryBuilder.Build(playerTeam);
        RaceEntry firstPlayerEntry = playerTeam.Drivers.Count > 0
            ? teamEntry with
            {
                DriverName = playerTeam.Drivers[0].Name,
                DriverPace = playerTeam.Drivers[0].Pace + StaffRules.PaceBonus(playerTeam, 1) +
                    SetupBonus(weekend, playerTeam.Drivers[0].Name)
            }
            : teamEntry with { DriverName = $"{playerTeam.Name} Reserve Driver" };
        entries.Add(practice is null
            ? firstPlayerEntry
            : PracticeEngine.ApplyTo(firstPlayerEntry, practice));

        if (playerTeam.Drivers.Count > 1)
        {
            RaceEntry secondPlayerEntry = teamEntry with
            {
                DriverName = playerTeam.Drivers[1].Name,
                DriverPace = playerTeam.Drivers[1].Pace + StaffRules.PaceBonus(playerTeam, 2) +
                    SetupBonus(weekend, playerTeam.Drivers[1].Name)
            };
            entries.Add(practice is null
                ? secondPlayerEntry
                : PracticeEngine.ApplyTo(secondPlayerEntry, practice));
        }

        LeagueTeam[] opponents = league.Teams
            .Where(team => team.Name != playerTeam.Name)
            .ToArray();
        IEnumerable<LeagueTeam> selectedOpponents = opponents;
        if (aiTeams is not null && opponents.Length > 0)
        {
            int selectedCount = Math.Min(9, opponents.Length);
            int startIndex = (int)(((long)eventIndex * selectedCount) % opponents.Length);
            selectedOpponents = Enumerable.Range(0, opponents.Length)
                .Select(offset => opponents[(startIndex + offset) % opponents.Length]);
        }

        foreach (LeagueTeam team in selectedOpponents)
        {
            Team? aiTeam = aiTeams?.FirstOrDefault(candidate => candidate.Id == team.Id);
            if (aiTeam is not null)
            {
                if (!DriverContractRules.HasValidLineup(aiTeam))
                {
                    continue;
                }

                RaceEntry aiEntry = PlayerRaceEntryBuilder.Build(aiTeam);
                int car = 0;
                foreach (Driver driver in aiTeam.Drivers.Take(2))
                {
                    car++;
                    entries.Add(aiEntry with
                    {
                        DriverPace = driver.Pace + StaffRules.PaceBonus(aiTeam, car),
                        DriverName = driver.Name
                    });
                    if (entries.Count >= 20)
                    {
                        break;
                    }
                }
            }
            else
            {
                int rating = team.Strength;
                entries.Add(new RaceEntry(
                    team.Name,
                    rating,
                    rating,
                    random.NextInt(65, 96),
                    random.NextInt(55, 82),
                    TyreCompound.Medium,
                    GetOpponentDriverName(team.Name, 1)));

                if (entries.Count < 20)
                {
                    entries.Add(new RaceEntry(
                        team.Name,
                        rating,
                        rating,
                        random.NextInt(65, 96),
                        random.NextInt(55, 82),
                        TyreCompound.Medium,
                        GetOpponentDriverName(team.Name, 2)));
                }
            }

            if (entries.Count >= 20)
            {
                break;
            }
        }

        while (entries.Count < 20)
        {
            int index = entries.Count + 1;
            entries.Add(new RaceEntry(
                $"Reserve Team {index}",
                55,
                55,
                70,
                55,
                TyreCompound.Medium,
                $"Reserve Driver {index}"));
        }

        int formSteps = (int)Math.Round(RaceEntry.MaximumForm * 10);
        return entries
            .Take(20)
            .Select(entry => entry with
            {
                Form = form.NextInt(-formSteps, formSteps + 1) / 10d,
                Setup = circuit is null ? null : SetupOf(entry, playerTeam.Name, circuit, weekend, wetRace)
            })
            .ToArray();
    }

    public static (IReadOnlyList<ChampionshipStanding> Drivers,
        IReadOnlyList<ChampionshipStanding> Constructors) ApplyRace(
        IReadOnlyList<ChampionshipStanding> currentDrivers,
        IReadOnlyList<ChampionshipStanding> currentConstructors,
        IReadOnlyList<RaceResult> results)
    {
        var drivers = currentDrivers
            .Select(standing => standing with { })
            .ToDictionary(
                standing => standing.Name,
                StringComparer.Ordinal);
        var constructors = currentConstructors
            .Select(standing => standing with { })
            .ToDictionary(
                standing => standing.Name,
                StringComparer.Ordinal);

        foreach (RaceResult result in results)
        {
            int points = GetPoints(result.Position);
            if (points == 0)
            {
                continue;
            }

            string? driverName = result.DriverName ?? result.TeamName;
            if (drivers.TryGetValue(driverName, out ChampionshipStanding? driver))
            {
                drivers[driverName] = driver with
                {
                    Points = driver.Points + points,
                    Wins = driver.Wins + (result.Position == 1 ? 1 : 0)
                };
            }
            else
            {
                ChampionshipStanding? teamDriver = drivers.Values
                    .FirstOrDefault(standing => standing.TeamName == result.TeamName);
                if (teamDriver is not null)
                {
                    drivers[teamDriver.Name] = teamDriver with
                    {
                        Points = teamDriver.Points + points,
                        Wins = teamDriver.Wins + (result.Position == 1 ? 1 : 0)
                    };
                }
            }

            if (constructors.TryGetValue(result.TeamName, out ChampionshipStanding? constructor))
            {
                constructors[result.TeamName] = constructor with
                {
                    Points = constructor.Points + points,
                    Wins = constructor.Wins + (result.Position == 1 ? 1 : 0)
                };
            }
        }

        var orderedDrivers = drivers.Values
            .OrderByDescending(standing => standing.Points)
            .ThenByDescending(standing => standing.Wins)
            .ThenBy(standing => standing.TeamName, StringComparer.Ordinal)
            .ThenBy(standing => standing.Name, StringComparer.Ordinal)
            .ToArray();

        var orderedConstructors = constructors.Values
            .OrderByDescending(standing => standing.Points)
            .ThenByDescending(standing => standing.Wins)
            .ThenBy(standing => standing.TeamName, StringComparer.Ordinal)
            .ToArray();

        return (orderedDrivers, orderedConstructors);
    }

    public static SeasonEvaluation Evaluate(
        Season season,
        IReadOnlyList<ChampionshipStanding> drivers,
        IReadOnlyList<ChampionshipStanding> constructors,
        bool bankrupt)
    {
        var orderedDrivers = drivers
            .OrderByDescending(standing => standing.Points)
            .ThenByDescending(standing => standing.Wins)
            .ThenBy(standing => standing.TeamName, StringComparer.Ordinal)
            .ThenBy(standing => standing.Name, StringComparer.Ordinal)
            .ToArray();
        var orderedConstructors = constructors
            .OrderByDescending(standing => standing.Points)
            .ThenByDescending(standing => standing.Wins)
            .ThenBy(standing => standing.TeamName, StringComparer.Ordinal)
            .ToArray();

        int driverPosition = FindPlayerPosition(orderedDrivers, season.PlayerTeamName);
        int constructorsPosition = FindConstructorPosition(
            orderedConstructors,
            season.PlayerTeamName);

        bool objectivesMet = driverPosition > 0 &&
            driverPosition <= season.Objective.MaximumFinalPosition;
        bool constructorsTargetMet = constructorsPosition > 0 &&
            constructorsPosition <= season.ConstructorsTargetPosition;

        if (bankrupt)
        {
            return new SeasonEvaluation(
                SeasonOutcome.Lost,
                "The team went bankrupt.",
                objectivesMet,
                constructorsTargetMet,
                true);
        }

        if (!objectivesMet || !constructorsTargetMet)
        {
            return new SeasonEvaluation(
                SeasonOutcome.Lost,
                "The team missed its driver objective and/or constructors target.",
                objectivesMet,
                constructorsTargetMet,
                false);
        }

        return new SeasonEvaluation(
            SeasonOutcome.Won,
            "The team met both its driver objective and constructors target.",
            true,
            true,
            false);
    }

    private static int FindPlayerPosition(
        IReadOnlyList<ChampionshipStanding> drivers,
        string playerTeamName)
    {
        for (int index = 0; index < drivers.Count; index++)
        {
            if (drivers[index].TeamName == playerTeamName)
            {
                return index + 1;
            }
        }

        return -1;
    }

    private static int FindConstructorPosition(
        IReadOnlyList<ChampionshipStanding> constructors,
        string playerTeamName)
    {
        for (int index = 0; index < constructors.Count; index++)
        {
            if (constructors[index].TeamName == playerTeamName)
            {
                return index + 1;
            }
        }

        return -1;
    }

    private static readonly string[] OpponentFirstNames =
    {
        "Luca", "Theo", "Maya", "Niko", "Sofia",
        "Elias", "Zara", "Milo", "Lina", "Andre",
        "Ivy", "Ruben"
    };

    private static readonly string[] OpponentLastNames =
    {
        "Rossi", "Moreau", "Silva", "Jensen", "Kovac",
        "Tanaka", "Costa", "Okafor", "Laurent", "Berg",
        "Nakamura", "Walker"
    };

    public static string GetOpponentDriverName(string teamName, int driverIndex)
    {
        int teamHash = 0;
        foreach (char character in teamName)
        {
            teamHash = unchecked((teamHash * 31) + character);
        }
        teamHash &= int.MaxValue;
        int firstIndex = (teamHash + (driverIndex - 1) * 7) % OpponentFirstNames.Length;
        int lastIndex = (teamHash / 12 + driverIndex) % OpponentLastNames.Length;
        return $"{OpponentFirstNames[firstIndex]} {OpponentLastNames[lastIndex]}";
    }

    public static int GetPoints(int position)
    {
        return position is >= 1 and <= 10
            ? Points[position - 1]
            : 0;
    }

    public static RaceCommandRecord[] ToRecords(IReadOnlyList<RaceCommand>? commands)
    {
        if (commands is null)
        {
            return Array.Empty<RaceCommandRecord>();
        }

        return commands.Select(ToRecord).ToArray();
    }

    public static RaceCommandRecord[] ToRecords(
        IReadOnlyList<ScheduledRaceCommand>? commands)
    {
        if (commands is null)
        {
            return Array.Empty<RaceCommandRecord>();
        }

        return commands
            .Select(scheduled => ToRecord(scheduled.Command) with { ApplyAtTick = scheduled.ApplyAtTick })
            .ToArray();
    }

    private static RaceCommandRecord ToRecord(RaceCommand command)
    {
        return command switch
        {
            SetPaceModeCommand pace => new RaceCommandRecord(
                "SetPaceMode", pace.TeamName, pace.PaceMode, null, pace.DriverName),
            PitCommand pit => new RaceCommandRecord(
                "Pit", pit.TeamName, null, pit.Tyre, pit.DriverName,
                Mode: pit.Plan == StopPlan.Order ? null : pit.Plan.ToString()),
            SetBatteryModeCommand battery => new RaceCommandRecord(
                "SetBatteryMode", battery.TeamName, null, null, battery.DriverName,
                Mode: battery.Mode.ToString()),
            ChangeFuelMixCommand fuel => new RaceCommandRecord(
                "SetFuelMix", fuel.TeamName, null, null, fuel.DriverName,
                Mode: fuel.Mix.ToString()),
            SetBattleStanceCommand battle => new RaceCommandRecord(
                "SetBattleStance", battle.TeamName, null, null, battle.DriverName,
                Mode: battle.Stance.ToString()),
            TeamOrderCommand order => new RaceCommandRecord(
                "TeamOrder", order.TeamName, null, null,
                Mode: order.Order.ToString()),
            RetireCarCommand retire => new RaceCommandRecord(
                "RetireCar", retire.TeamName, null, null, retire.DriverName),
            _ => new RaceCommandRecord(command.GetType().Name, null, null, null)
        };
    }

    public static RaceCommand[] FromRecords(IReadOnlyList<RaceCommandRecord>? records)
    {
        if (records is null)
        {
            return Array.Empty<RaceCommand>();
        }

        return records.Select(FromRecord).ToArray();
    }

    private static RaceCommand FromRecord(RaceCommandRecord record)
    {
        return record.Kind switch
        {
            "SetPaceMode" when record.PaceMode.HasValue => new SetPaceModeCommand(
                record.PaceMode.Value, record.TeamName, record.DriverName),
            "Pit" => new PitCommand(
                record.Tyre, record.TeamName, record.DriverName,
                record.Mode is null ? StopPlan.Order : ParseMode<StopPlan>(record)),
            "SetBatteryMode" => new SetBatteryModeCommand(
                ParseMode<BatteryMode>(record), record.TeamName, record.DriverName),
            "SetFuelMix" => new ChangeFuelMixCommand(
                ParseMode<FuelMix>(record), record.TeamName, record.DriverName),
            "SetBattleStance" => new SetBattleStanceCommand(
                ParseMode<BattleStance>(record), record.TeamName, record.DriverName),
            "TeamOrder" when record.TeamName is not null => new TeamOrderCommand(
                ParseMode<TeamOrderKind>(record), record.TeamName),
            "RetireCar" when record.TeamName is not null => new RetireCarCommand(
                record.TeamName, record.DriverName),
            _ => throw new InvalidDataException($"Unsupported race command record: {record.Kind}")
        };
    }

    private static T ParseMode<T>(RaceCommandRecord record)
        where T : struct, Enum
    {
        return Enum.TryParse(record.Mode, out T value)
            ? value
            : throw new InvalidDataException(
                $"Race command record `{record.Kind}` has an unknown mode `{record.Mode}`.");
    }

    public static ScheduledRaceCommand[] FromScheduledRecords(
        IReadOnlyList<RaceCommandRecord>? records)
    {
        if (records is null)
        {
            return Array.Empty<ScheduledRaceCommand>();
        }

        return records.Select(record => new ScheduledRaceCommand(
            record.ApplyAtTick ??
                throw new InvalidDataException(
                    $"Race command record `{record.Kind}` has no apply tick."),
            FromRecords(new[] { record }).Single())).ToArray();
    }
}
