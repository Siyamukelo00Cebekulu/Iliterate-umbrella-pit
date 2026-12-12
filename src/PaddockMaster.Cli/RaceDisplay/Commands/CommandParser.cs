using System.Globalization;

namespace PaddockMaster.Cli.RaceDisplay.Commands;

public static class CommandParser
{
    private static readonly string[] CommandNames =
    {
        "pit", "pace", "batt", "fuel", "attack", "defend",
        "orders", "radio", "speed", "skip", "help"
    };

    public static CommandParseResult Parse(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return Failure("Enter a command.", "Try `pit`, `pace`, `fuel`, or `speed`.");
        }

        string[] tokens = input.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens[0].StartsWith('?'))
        {
            string topic = string.Join(' ', tokens.Skip(1).Prepend(tokens[0][1..])).Trim();
            return Success(new ShowHelpCommand(topic.Length == 0 ? null : topic));
        }

        // Pause and resume must be typed in full so they never steal the
        // existing `pa`/`p`/`r` abbreviations for pace, pit, and radio.
        if (tokens[0].Equals("pause", StringComparison.OrdinalIgnoreCase) ||
            tokens[0].Equals("resume", StringComparison.OrdinalIgnoreCase))
        {
            bool pause = tokens[0].Equals("pause", StringComparison.OrdinalIgnoreCase);
            return tokens.Length == 1
                ? Success(new SetPausedCommand(pause))
                : Failure(
                    $"{(pause ? "Pause" : "Resume")} does not take arguments.",
                    "Use `pause` or `resume`, or press Space on an empty command line.");
        }

        // Quitting retires both cars, so it is never matched from an abbreviation.
        if (tokens[0].Equals("quit", StringComparison.OrdinalIgnoreCase))
        {
            return tokens.Length == 1
                ? Success(new QuitRaceCommand())
                : Failure("Quit does not take arguments.", "Type `quit` to leave the race (both cars retire).");
        }

        if (!TryResolve(tokens[0], CommandNames, out string? command, out string? error))
        {
            return Failure(error!, "Use one of: pit, pace, batt, fuel, attack, defend, orders, radio, speed, skip, pause, resume, quit, help.");
        }

        return command switch
        {
            "pit" => ParsePit(tokens),
            "pace" => ParseModeCommand(tokens, "pace", new[]
            {
                ("push", PitWallPaceMode.Push),
                ("std", PitWallPaceMode.Standard),
                ("conserve", PitWallPaceMode.Conserve),
                ("tyresave", PitWallPaceMode.TyreSave),
                ("fuelsave", PitWallPaceMode.FuelSave)
            }),
            "batt" => ParseModeCommand(tokens, "batt", new[]
            {
                ("harvest", BatteryDeploymentMode.Harvest),
                ("balanced", BatteryDeploymentMode.Balanced),
                ("attack", BatteryDeploymentMode.Attack),
                ("defend", BatteryDeploymentMode.Defend)
            }),
            "fuel" => ParseModeCommand(tokens, "fuel", new[]
            {
                ("lean", FuelMixMode.Lean),
                ("std", FuelMixMode.Standard),
                ("rich", FuelMixMode.Rich)
            }),
            "attack" => ParseBattleCommand(tokens, attack: true),
            "defend" => ParseBattleCommand(tokens, attack: false),
            "orders" => ParseTeamOrders(tokens),
            "radio" => ParseRadio(tokens),
            "speed" => ParseSpeed(tokens),
            "skip" => ParseSkip(tokens),
            "help" => Success(new ShowHelpCommand(
                tokens.Length == 1 ? null : string.Join(' ', tokens.Skip(1)))),
            _ => throw new InvalidOperationException("Command resolver returned an unknown command.")
        };
    }

    private static CommandParseResult ParsePit(IReadOnlyList<string> tokens)
    {
        if (tokens.Count >= 2 &&
            "cancel".StartsWith(tokens[1], StringComparison.OrdinalIgnoreCase))
        {
            if (tokens.Count > 3 ||
                (tokens.Count == 3 && !TryParseCar(tokens[2], out _)))
            {
                return Failure("Invalid pit-cancel command.", "Use `pit cancel [1|2]`.");
            }

            int? cancelCar = tokens.Count == 3
                ? int.Parse(tokens[2], CultureInfo.InvariantCulture)
                : null;
            return Success(new CancelPitCallCommand(cancelCar));
        }

        int index = 1;
        int? carNumber = null;
        if (index < tokens.Count && TryParseCar(tokens[index], out int parsedCar))
        {
            carNumber = parsedCar;
            index++;
        }

        if (index >= tokens.Count)
        {
            return Failure("Pit timing is missing.", "Use `pit [1|2] now [compound]` or `pit [1|2] in <laps> [compound]`.");
        }

        int lapsFromNow;
        string timing = tokens[index++];
        if ("now".StartsWith(timing, StringComparison.OrdinalIgnoreCase))
        {
            lapsFromNow = 0;
        }
        else if ("in".StartsWith(timing, StringComparison.OrdinalIgnoreCase))
        {
            if (index >= tokens.Count ||
                !int.TryParse(tokens[index++], NumberStyles.None, CultureInfo.InvariantCulture, out lapsFromNow) ||
                lapsFromNow < 1)
            {
                return Failure("Pit lap count must be a positive whole number.", "Example: `pit 1 in 3 hard`.");
            }
        }
        else
        {
            return Failure("Unknown pit timing.", "Use `now` or `in <laps>`.");
        }

        PitWallTyre? tyre = null;
        if (index < tokens.Count)
        {
            string[] tyreNames = { "soft", "medium", "hard", "inter", "wet" };
            if (!TryResolve(tokens[index++], tyreNames, out string? tyreName, out string? error))
            {
                return Failure(error!, "Choose soft, medium, hard, inter, or wet.");
            }

            tyre = tyreName switch
            {
                "soft" => PitWallTyre.Soft,
                "medium" => PitWallTyre.Medium,
                "hard" => PitWallTyre.Hard,
                "inter" => PitWallTyre.Intermediate,
                "wet" => PitWallTyre.Wet,
                _ => throw new InvalidOperationException("Tyre resolver returned an unknown tyre.")
            };
        }

        if (index != tokens.Count)
        {
            return Failure("Too many pit-command arguments.", "Example: `pit 1 now soft`.");
        }

        return Success(new PitCallCommand(carNumber, lapsFromNow, tyre));
    }

    private static CommandParseResult ParseModeCommand<TMode>(
        IReadOnlyList<string> tokens,
        string command,
        IReadOnlyList<(string Name, TMode Mode)> modes)
        where TMode : struct, Enum
    {
        if (!TryReadCarAndMode(tokens, command, out int? car, out string? modeToken, out string? error))
        {
            return Failure(error!, $"Use `{command} [1|2] <mode>`.");
        }

        string[] names = modes.Select(mode => mode.Name).ToArray();
        if (!TryResolve(modeToken!, names, out string? modeName, out error))
        {
            return Failure(error!, $"Valid {command} modes: {string.Join(", ", names)}.");
        }

        TMode mode = modes.Single(candidate => candidate.Name == modeName).Mode;
        PitWallCommand parsed = mode switch
        {
            PitWallPaceMode pace => new SetPaceCommand(car, pace),
            BatteryDeploymentMode battery => new SetBatteryCommand(car, battery),
            FuelMixMode fuel => new SetFuelMixCommand(car, fuel),
            _ => throw new InvalidOperationException("Unsupported mode command.")
        };
        return Success(parsed);
    }

    private static bool TryReadCarAndMode(
        IReadOnlyList<string> tokens,
        string command,
        out int? car,
        out string? mode,
        out string? error)
    {
        car = null;
        mode = null;
        error = null;
        if (tokens.Count < 2)
        {
            error = $"{command} mode is missing.";
            return false;
        }

        int index = 1;
        if (int.TryParse(tokens[index], NumberStyles.None, CultureInfo.InvariantCulture, out int parsedCar))
        {
            if (parsedCar is not (1 or 2))
            {
                error = "Car number must be 1 or 2.";
                return false;
            }

            car = parsedCar;
            index++;
        }

        if (index >= tokens.Count || index + 1 != tokens.Count)
        {
            error = $"Expected one {command} mode.";
            return false;
        }

        mode = tokens[index];
        return true;
    }

    private static CommandParseResult ParseBattleCommand(
        IReadOnlyList<string> tokens,
        bool attack)
    {
        if (tokens.Count > 2 ||
            (tokens.Count == 2 && !TryParseCar(tokens[1], out _)))
        {
            return Failure(
                "Battle command accepts an optional car number.",
                $"Use `{(attack ? "attack" : "defend")} [1|2]`.");
        }

        int? car = tokens.Count == 2
            ? int.Parse(tokens[1], CultureInfo.InvariantCulture)
            : null;
        return Success(new BattleCommand(car, attack));
    }

    private static CommandParseResult ParseTeamOrders(IReadOnlyList<string> tokens)
    {
        if (tokens.Count != 2)
        {
            return Failure("Team order is missing or has extra arguments.", "Use `orders swap|hold|letthrough`.");
        }

        string[] orders = { "swap", "hold", "letthrough" };
        if (!TryResolve(tokens[1], orders, out string? order, out string? error))
        {
            return Failure(error!, "Use `orders swap`, `orders hold`, or `orders letthrough`.");
        }

        TeamOrder parsed = order switch
        {
            "swap" => TeamOrder.Swap,
            "hold" => TeamOrder.Hold,
            "letthrough" => TeamOrder.LetThrough,
            _ => throw new InvalidOperationException("Order resolver returned an unknown order.")
        };
        return Success(new SetTeamOrdersCommand(parsed));
    }

    private static CommandParseResult ParseRadio(IReadOnlyList<string> tokens)
    {
        if (tokens.Count != 3 ||
            !TryParseCar(tokens[1], out int car) ||
            !int.TryParse(tokens[2], NumberStyles.None, CultureInfo.InvariantCulture, out int option) ||
            option < 1)
        {
            return Failure("Radio reply needs a car and positive option number.", "Use `radio <1|2> <option number>`.");
        }

        return Success(new ReplyToRadioCommand(car, option));
    }

    private static CommandParseResult ParseSpeed(IReadOnlyList<string> tokens)
    {
        if (tokens.Count != 2 ||
            !int.TryParse(tokens[1], NumberStyles.None, CultureInfo.InvariantCulture, out int speed) ||
            speed is not (1 or 2 or 4 or 8))
        {
            return Failure("Unsupported race speed.", "Use `speed 1`, `speed 2`, `speed 4`, or `speed 8`.");
        }

        return Success(new SetRaceSpeedCommand(speed));
    }

    private static CommandParseResult ParseSkip(IReadOnlyList<string> tokens)
    {
        return tokens.Count == 1
            ? Success(new SkipToEndCommand())
            : Failure("Skip does not take arguments.", "Use `skip`.");
    }

    private static bool TryParseCar(string value, out int car)
    {
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out car) &&
            car is 1 or 2;
    }

    private static bool TryResolve(
        string input,
        IReadOnlyList<string> options,
        out string? resolved,
        out string? error)
    {
        string[] matches = options
            .Where(option => option.StartsWith(input, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (matches.Length == 1)
        {
            resolved = matches[0];
            error = null;
            return true;
        }

        resolved = null;
        error = matches.Length == 0
            ? $"Unknown option `{input}`."
            : $"Ambiguous option `{input}`: {string.Join(", ", matches)}.";
        return false;
    }

    private static CommandParseResult Success(PitWallCommand command)
    {
        return new CommandParseResult(command, null, null);
    }

    private static CommandParseResult Failure(string error, string hint)
    {
        return new CommandParseResult(null, error, hint);
    }
}

public sealed record CommandParseResult(
    PitWallCommand? Command,
    string? Error,
    string? Hint)
{
    public bool Succeeded => Command is not null;
}
