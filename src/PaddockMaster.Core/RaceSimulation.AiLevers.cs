namespace PaddockMaster.Core;

/// <summary>
/// The AI strategist's lap-by-lap lever calls: pace mode, battery, fuel mix,
/// attack/defend and simple team orders. AI cars get the same levers as the
/// player and nothing more. A better Head of Race Strategy reviews the levers
/// more often; a weak one reacts laps late.
/// </summary>
public sealed partial class RaceSimulation
{
    /// <summary>Laps before an AI team may order another swap, so team-mates do not trade places back and forth.</summary>
    private const int AiSwapCooldownLaps = 5;

    /// <summary>How much quicker (seconds per lap) the following team-mate must be to be waved through.</summary>
    private const double AiSwapPaceAdvantage = 0.4;

    /// <summary>Fewer fresh-tyre laps than this and the AI does not push to the flag.</summary>
    private const int AiFinalPushLaps = 3;

    private readonly Dictionary<string, int> _aiSwapLap = new(StringComparer.Ordinal);

    /// <summary>The lever plan for one car for the coming laps.</summary>
    internal sealed record AiLeverPlan(PaceMode Pace, BatteryMode Battery, FuelMix Mix, BattleStance Stance);

    /// <summary>Laps between an AI car's lever reviews for a strategist rating: 1 for the best, 3 for the weakest.</summary>
    public static int AiLeverInterval(int strategyRating) =>
        strategyRating >= 75 ? 1 : strategyRating >= 45 ? 2 : 3;

    /// <summary>
    /// Runs at the end of each lap, after pit stops are served, for every
    /// running car the player does not control.
    /// </summary>
    private void RunAiLevers()
    {
        if (!_settings.AiStrategy)
        {
            return;
        }

        RuntimeEntry[] running = OrderedRuntimes().Where(runtime => !runtime.Retired).ToArray();
        for (int position = 0; position < running.Length; position++)
        {
            RuntimeEntry runtime = running[position];
            if (_settings.IsPlayerTeam(runtime.Entry.TeamName) ||
                (runtime.LapsCompleted + runtime.Index) % AiLeverInterval(runtime.Entry.StrategyRating) != 0)
            {
                continue;
            }

            RuntimeEntry? ahead = position > 0 ? running[position - 1] : null;
            RuntimeEntry? behind = position + 1 < running.Length ? running[position + 1] : null;
            AiLeverPlan plan = PlanAiLevers(runtime, ahead, behind);
            runtime.PaceMode = plan.Pace;
            runtime.BatteryMode = plan.Battery;
            runtime.FuelMix = plan.Mix;
            if (plan.Stance != BattleStance.None && runtime.Stance == BattleStance.None)
            {
                runtime.Stance = plan.Stance;
                // Same length as a player's stance command applied next tick.
                runtime.StanceUntilTick = _currentTick + 1 + BattleStanceLaps * SectorsPerLap;
            }
        }

        RunAiTeamOrders(running);
    }

    private AiLeverPlan PlanAiLevers(RuntimeEntry runtime, RuntimeEntry? ahead, RuntimeEntry? behind)
    {
        int remaining = _lapCount - runtime.LapsCompleted;
        if (_flag != TrackFlag.Green || remaining < 1)
        {
            // Nothing to gain behind a safety car: recharge and save the car.
            return new AiLeverPlan(PaceMode.Neutral, BatteryMode.Harvest, FuelMix.Standard, BattleStance.None);
        }

        double wearPerLap = NeutralLapWear(runtime);
        double life = TyreLife(runtime.Tyre);
        bool tyresLastAtNeutral = runtime.TyreWear + remaining * wearPerLap <= life;
        bool stretchTyres = !tyresLastAtNeutral && CanStretchTyresToFinish(runtime, remaining);

        // Fuel only has to last until the next stop, which refuels the car.
        int lapsToNextStop = KeepsToPlan(runtime) ? (runtime.Plan!.StopLap ?? _lapCount) - runtime.LapsCompleted
            : tyresLastAtNeutral || stretchTyres ? remaining
            : Math.Max(1, (int)Math.Floor((life * 0.95 - runtime.TyreWear) / wearPerLap) + 1);
        double neutralBurn = FuelPerLap(runtime, PaceMode.Neutral, FuelMix.Standard);
        double fuelShort = neutralBurn * Math.Min(remaining, lapsToNextStop) - runtime.Fuel;
        double horizonBurn = neutralBurn * Math.Min(remaining, lapsToNextStop);
        bool leanEnough = fuelShort > 0 && fuelShort <= horizonBurn * 0.1;
        bool fuelSaveNeeded = fuelShort > horizonBurn * 0.1 && fuelShort <= horizonBurn * 0.3;

        // Only fight a real battle: attack a car that was slower last lap,
        // defend from one that was quicker.
        bool battleAhead = ahead is not null &&
            runtime.TotalTime - ahead.TotalTime <= OvertakeWindowSeconds &&
            IsQuicker(runtime, ahead);
        bool threatBehind = behind is not null &&
            behind.TotalTime - runtime.TotalTime <= OvertakeWindowSeconds &&
            IsQuicker(behind, runtime);

        PaceMode pace = PaceMode.Neutral;
        FuelMix mix = FuelMix.Standard;
        if (stretchTyres)
        {
            pace = PaceMode.TyreSave;
        }
        else if (fuelSaveNeeded)
        {
            pace = PaceMode.FuelSave;
            mix = FuelMix.Lean;
        }
        else if (leanEnough)
        {
            mix = FuelMix.Lean;
        }
        else if (remaining <= AiFinalPushLaps &&
            runtime.TyreWear + remaining * wearPerLap * PaceWear(PaceMode.Push) <= life &&
            runtime.Fuel >= remaining * FuelPerLap(runtime, PaceMode.Push, FuelMix.Rich) + neutralBurn * 0.5)
        {
            // Run to the flag flat out when the tyres and the tank allow it.
            pace = PaceMode.Push;
            mix = FuelMix.Rich;
        }

        BatteryMode battery = BatteryMode.Balanced;
        BattleStance stance = BattleStance.None;
        if (battleAhead && pace != PaceMode.TyreSave)
        {
            stance = BattleStance.Attack;
            battery = runtime.Battery >= 25 ? BatteryMode.Attack : BatteryMode.Balanced;
        }
        else if (threatBehind)
        {
            stance = BattleStance.Defend;
            battery = BatteryMode.Defend;
        }
        else if (remaining <= 2 && runtime.Battery >= 30)
        {
            battery = BatteryMode.Attack;
        }
        else if (runtime.Battery < 20)
        {
            battery = BatteryMode.Harvest;
        }

        return new AiLeverPlan(pace, battery, mix, stance);
    }

    /// <summary>
    /// Waves a quicker AI team-mate through when the two are close and the
    /// follower's expected lap (driver, tyres, fuel) is clearly faster. Needs a
    /// decent strategist and respects a cooldown.
    /// </summary>
    private void RunAiTeamOrders(IReadOnlyList<RuntimeEntry> running)
    {
        if (_flag != TrackFlag.Green)
        {
            return;
        }

        int lap = _currentTick / SectorsPerLap + 1;
        foreach (IGrouping<string, RuntimeEntry> team in running
            .Where(runtime => !_settings.IsPlayerTeam(runtime.Entry.TeamName))
            .GroupBy(runtime => runtime.Entry.TeamName, StringComparer.Ordinal))
        {
            RuntimeEntry[] mates = team.ToArray();
            if (mates.Length < 2 ||
                mates[0].Entry.StrategyRating < 60 ||
                (_aiSwapLap.TryGetValue(team.Key, out int lastSwap) && lap - lastSwap < AiSwapCooldownLaps))
            {
                continue;
            }

            RuntimeEntry leader = mates[0];
            RuntimeEntry follower = mates[1];
            // Expected pace on the current tyres, not last lap, so one lucky lap never triggers a swap.
            if (follower.TotalTime - leader.TotalTime <= OvertakeWindowSeconds &&
                ExpectedNeutralLap(follower) < ExpectedNeutralLap(leader) - AiSwapPaceAdvantage)
            {
                _aiSwapLap[team.Key] = lap;
                ApplyTeamOrder(new TeamOrderCommand(TeamOrderKind.Swap, team.Key));
            }
        }
    }

    private double ExpectedNeutralLap(RuntimeEntry runtime) =>
        CalculateExpectedLapTime(
            runtime, runtime.Tyre, runtime.TyreWear, runtime.Fuel, PaceMode.Neutral, FuelMix.Standard);

    private static bool IsQuicker(RuntimeEntry car, RuntimeEntry other) =>
        car.LastLapTime is double carLap &&
        other.LastLapTime is double otherLap &&
        carLap < otherLap;

    /// <summary>Tyre wear for one lap at neutral pace in the current conditions.</summary>
    private double NeutralLapWear(RuntimeEntry runtime) =>
        Math.Max(0.01, runtime.TyreWearFactor * RaceWeather.WearMultiplier(runtime.Tyre, _wetness));

    /// <summary>Whether tyre-saving would get the current set to the flag short of the cliff.</summary>
    private bool CanStretchTyresToFinish(RuntimeEntry runtime, int remaining) =>
        remaining <= 6 &&
        runtime.TyreWear + remaining * NeutralLapWear(runtime) * PaceWear(PaceMode.TyreSave) <=
            TyreLife(runtime.Tyre) * 1.05;
}
