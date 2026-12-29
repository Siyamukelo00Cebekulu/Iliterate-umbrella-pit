using System.Globalization;

namespace PaddockMaster.Cli.RaceDisplay.Commands;

/// <summary>
/// Reads an order in words, as the order menu sends it. Car orders never name
/// a car: they act on the car picked with 1 or 2, which the controller fills in.
/// </summary>
public static class CommandParser
{
    private const string CarNumberError = "Commands no longer take a car number.";
    private const string CarNumberHint = "Press 1 or 2 on an empty line to pick the car, then type the command.";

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

        // Pause and resume must be given in full so they never steal the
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

        // `box` is the word practice and qualifying use: here it is a pit call now.
        if (tokens[0].Length >= 2 && "box".StartsWith(tokens[0], StringComparison.OrdinalIgnoreCase))
        {
            string[] rest = tokens[1..];
            bool timed = rest.Length > 0 && (IsCarNumber(rest[0]) ||
                new[] { "now", "in", "cancel" }.Contains(rest[0], StringComparer.OrdinalIgnoreCase));
            return ParsePit((timed ? new[] { "pit" } : new[] { "pit", "now" }).Concat(rest).ToArray());
        }

        if (!TryResolve(tokens[0], CommandNames, out string? command, out string? error))
        {
            return Failure(error!, "Use one of: pit or box, pace, batt, fuel, attack, defend, orders, radio, speed, skip, pause, resume, quit, help.");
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
        if (tokens.Count >= 2 && IsCarNumber(tokens[1]))
        {
            return CarNumberFailure();
        }

        if (tokens.Count >= 2 &&
            "cancel".StartsWith(tokens[1], StringComparison.OrdinalIgnoreCase))
        {
            if (tokens.Count == 3 && IsCarNumber(tokens[2]))
            {
                return CarNumberFailure();
            }

            return tokens.Count == 2
                ? Success(new CancelPitCallCommand(null))
                : Failure("Pit cancel does not take arguments.", "Use `pit cancel`.");
        }

        int index = 1;
        if (index >= tokens.Count)
        {
            return Failure("Pit timing is missing.", "Use `pit now [compound]` or `pit in <laps> [compound]`.");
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
                return Failure("Pit lap count must be a positive whole number.", "Example: `pit in 3 hard`.");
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
            return Failure("Too many pit-command arguments.", "Example: `pit now soft`.");
        }

        return Success(new PitCallCommand(null, lapsFromNow, tyre));
    }

    private static CommandParseResult ParseModeCommand<TMode>(
        IReadOnlyList<string> tokens,
        string command,
        IReadOnlyList<(string Name, TMode Mode)> modes)
        where TMode : struct, Enum
    {
        if (tokens.Count >= 2 && IsCarNumber(tokens[1]))
        {
            return CarNumberFailure();
        }

        if (tokens.Count != 2)
        {
            return Failure(
                tokens.Count < 2 ? $"{command} mode is missing." : $"Expected one {command} mode.",
                $"Use `{command} <mode>`.");
        }

        string modeToken = tokens[1];

        string[] names = modes.Select(mode => mode.Name).ToArray();
        if (!TryResolve(modeToken, names, out string? modeName, out string? error))
        {
            return Failure(error!, $"Valid {command} modes: {string.Join(", ", names)}.");
        }

        TMode mode = modes.Single(candidate => candidate.Name == modeName).Mode;
        PitWallCommand parsed = mode switch
        {
            PitWallPaceMode pace => new SetPaceCommand(null, pace),
            BatteryDeploymentMode battery => new SetBatteryCommand(null, battery),
            FuelMixMode fuel => new SetFuelMixCommand(null, fuel),
            _ => throw new InvalidOperationException("Unsupported mode command.")
        };
        return Success(parsed);
    }

    private static CommandParseResult ParseBattleCommand(
        IReadOnlyList<string> tokens,
        bool attack)
    {
        if (tokens.Count == 2 && IsCarNumber(tokens[1]))
        {
            return CarNumberFailure();
        }

        string name = attack ? "attack" : "defend";
        return tokens.Count == 1
            ? Success(new BattleCommand(null, attack))
            : Failure($"{(attack ? "Attack" : "Defend")} does not take arguments.", $"Use `{name}`.");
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
        if (tokens.Count == 3 && IsCarNumber(tokens[1]))
        {
            return CarNumberFailure();
        }

        if (tokens.Count != 2 ||
            !int.TryParse(tokens[1], NumberStyles.None, CultureInfo.InvariantCulture, out int option) ||
            option < 1)
        {
            return Failure("Radio reply needs a positive option number.", "Use `radio <option number>`.");
        }

        return Success(new ReplyToRadioCommand(null, option));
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

    /// <summary>A bare 1 or 2 where the old syntax put the car.</summary>
    private static bool IsCarNumber(string value) => value is "1" or "2";

    private static CommandParseResult CarNumberFailure() => Failure(CarNumberError, CarNumberHint);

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
