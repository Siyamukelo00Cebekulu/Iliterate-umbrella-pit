using PaddockMaster.Cli.RaceDisplay.Session;
using PaddockMaster.Cli.Screens;
using PaddockMaster.Core;

namespace PaddockMaster.Cli.RaceDisplay.Commands;

public static class CommandFeedback
{
    public static string Format(CommandParseResult result)
    {
        if (!result.Succeeded)
        {
            string error = result.Error ?? "Invalid command.";
            return string.IsNullOrWhiteSpace(result.Hint)
                ? $"INVALID: {error}"
                : $"INVALID: {error} Hint: {result.Hint}";
        }

        return "READY TO SUBMIT";
    }

    /// <summary>The answer to an order: the order again in plain words, or why it was refused.</summary>
    public static string Format(PitWallCommand command, RaceCommandSubmission submission)
    {
        return submission.Status switch
        {
            RaceCommandSubmissionStatus.Accepted or RaceCommandSubmissionStatus.Queued =>
                Describe(command, submission),
            RaceCommandSubmissionStatus.Rejected =>
                $"REJECTED: {submission.Reason ?? "Command rejected."}",
            _ => throw new ArgumentOutOfRangeException(
                nameof(submission),
                submission.Status,
                "Unknown command submission status.")
        };
    }

    private static string Describe(PitWallCommand command, RaceCommandSubmission submission)
    {
        string Car(int? number, string order)
        {
            string who = submission.DriverName is string driver
                ? SessionScreenRenderer.ShortName(driver)
                : number is int car ? $"Car {car}" : "Both cars";
            return $"{who}: {order}.";
        }

        return command switch
        {
            PitCallCommand pit => Car(pit.CarNumber, PitOrder(pit, submission.AppliesOnLap)),
            CancelPitCallCommand cancel => Car(cancel.CarNumber, "pit call cancelled, staying out"),
            SetPaceCommand pace => Car(pace.CarNumber, pace.Mode switch
            {
                PitWallPaceMode.Push => "push pace",
                PitWallPaceMode.Conserve => "save pace",
                PitWallPaceMode.TyreSave => "saving tyres",
                PitWallPaceMode.FuelSave => "saving fuel",
                _ => "standard pace"
            }),
            SetBatteryCommand battery => Car(battery.CarNumber, $"battery on {battery.Mode.ToString().ToLowerInvariant()}"),
            SetFuelMixCommand fuel => Car(fuel.CarNumber, $"{fuel.Mode.ToString().ToLowerInvariant()} fuel mix"),
            BattleCommand battle => Car(
                battle.CarNumber,
                $"{(battle.Attack ? "attack" : "defend")} for {RaceSimulation.BattleStanceLaps} laps"),
            SetTeamOrdersCommand { Order: TeamOrder.Swap } => "Team order: swap places.",
            SetTeamOrdersCommand { Order: TeamOrder.LetThrough } => "Team order: let the faster car through.",
            SetTeamOrdersCommand => "Team order: hold position.",
            ReplyToRadioCommand or AnswerRadioCommand => submission.Order is PitWallCommand order
                ? Describe(order, submission)
                : Car(null, submission.KeepsPace ? "keeping this pace" : "staying out"),
            SetRaceSpeedCommand speed => $"Race speed {speed.Multiplier}x.",
            SkipToEndCommand => "Running to the flag.",
            _ => "Done."
        };
    }

    private static string PitOrder(PitCallCommand pit, int? boxLap)
    {
        string when = pit.LapsFromNow == 0 ? "box this lap"
            : boxLap is int lap ? $"box on lap {lap}"
            : $"box in {pit.LapsFromNow} laps";
        string? tyres = pit.Tyre switch
        {
            null => null,
            PitWallTyre.Intermediate => "inters",
            PitWallTyre.Wet => "full wets",
            PitWallTyre tyre => $"{tyre.ToString().ToLowerInvariant()} tyres"
        };
        return tyres is null ? when : $"{when}, {tyres}";
    }

    public static string PendingPit(PitCallCommand? command)
    {
        if (command is null)
        {
            return string.Empty;
        }

        string timing = command.LapsFromNow == 0
            ? "BOX THIS LAP"
            : $"BOX IN {command.LapsFromNow}";
        string? tyre = command.Tyre switch
        {
            PitWallTyre.Soft => "SOFT",
            PitWallTyre.Medium => "MEDIUM",
            PitWallTyre.Hard => "HARD",
            PitWallTyre.Intermediate => "INTER",
            PitWallTyre.Wet => "WET",
            null => null,
            _ => throw new ArgumentOutOfRangeException(nameof(command), command.Tyre, null)
        };
        return tyre is null ? timing : $"{timing} · {tyre}";
    }
}
