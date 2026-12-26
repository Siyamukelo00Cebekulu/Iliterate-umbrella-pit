using System.Globalization;

namespace PaddockMaster.Core;

/// <summary>How one of the player's cars was set up and what that did in the race.</summary>
/// <param name="InRange">Settings inside the range practice had found.</param>
/// <param name="Effect">What the setup did compared with the best one.</param>
/// <param name="Misfit">Seconds a lap lost because it did not suit the driver.</param>
/// <param name="Findings">What the setup did, in the engineer's words.</param>
/// <param name="Quote">What the driver said about it.</param>
/// <param name="Changes">Settings to move next time, in words.</param>
public sealed record OwnSetup(
    DebriefCar Car,
    CarSetup Setup,
    SetupRange Range,
    int InRange,
    SetupEffect Effect,
    double Misfit,
    IReadOnlyList<(string Text, DebriefTone Tone)> Findings,
    string Quote,
    IReadOnlyList<string> Changes);

/// <summary>
/// The team's reading of a rival's setup, from speed and onboard video.
/// </summary>
/// <param name="Suspension">Null when it was not seen.</param>
/// <param name="Sureness">3 is sure, 1 is a guess; a guess can be a couple of clicks out.</param>
public sealed record RivalSetup(DebriefCar Car, int Wing, int Gearing, int? Suspension, int Sureness);

public sealed record SetupNote(string Label, string Who, string Text);

/// <summary>
/// The race summary's setups page: the player's settings against the best
/// ones, the rivals' as far as the team can tell, and what to change. Worked
/// out for display from the <see cref="RaceReport"/> and never saved.
/// </summary>
/// <param name="ToSave">The car whose setup is worth keeping for the next visit.</param>
public sealed record SetupDebrief(
    IReadOnlyList<OwnSetup> Own,
    IReadOnlyList<RivalSetup> Rivals,
    IReadOnlyList<SetupNote> Field,
    IReadOnlyList<string> NextTime,
    OwnSetup ToSave)
{
    private const double SmallChange = 2;

    /// <summary>Null for a race run before cars had setups.</summary>
    public static SetupDebrief? Build(RaceDebrief race)
    {
        ArgumentNullException.ThrowIfNull(race);
        bool rain = race.Report.Conditions.Any(lap => lap.NeedsWetTyres);
        OwnSetup[] own = race.OwnCars
            .Select(item => item.Car)
            .Where(car => car.Car is { Dialled: not null, Range: not null, Best: not null })
            .Select(car => ReadOwn(car, rain))
            .ToArray();
        if (own.Length == 0)
        {
            return null;
        }

        RivalSetup[] rivals = race.Cars
            .Where(car => !car.Own && car.Car.Dialled is not null)
            .Select(car => Estimate(car, race.Report.LapCount))
            .ToArray();
        OwnSetup toSave = own.OrderBy(car => car.Misfit).ThenBy(car => car.Car.Car.Position).First();
        return new SetupDebrief(own, rivals, FieldNotes(race, rivals, toSave, rain).ToArray(), NextTimeHere(own, toSave).ToArray(), toSave);
    }

    /// <summary>One number for both wings, the way rivals' are read.</summary>
    public static int Wing(CarSetup setup) =>
        (int)Math.Round(0.4 * setup.FrontWing + 0.6 * setup.RearWing, MidpointRounding.AwayFromZero);

    // The neutral circuit does: the lap mix only shifts pace between corners,
    // and nothing read from the effect here depends on it.
    private static OwnSetup ReadOwn(DebriefCar car, bool rain)
    {
        CarSetup setup = car.Car.Dialled!, best = car.Car.Best!;
        SetupEffect effect = CarSetupRules.Effect(setup, best, CircuitProfile.Neutral);
        double misfit = CarSetupRules.Misfit(setup, best) * RaceSimulation.SecondsPerPacePoint;
        SetupSetting[] wrong = CarSetup.Settings
            .Where(setting => Math.Abs(setup[setting] - best[setting]) > CarSetupRules.FreeClicks)
            .OrderByDescending(setting => Math.Abs(setup[setting] - best[setting]))
            .ToArray();
        return new OwnSetup(
            car,
            setup,
            car.Car.Range!,
            car.Car.Range!.Count(setup),
            effect,
            misfit,
            Findings(setup, best, effect, misfit, wrong, rain).ToArray(),
            Quote(setup, best, effect, wrong, rain),
            CarSetup.Settings.Where(wrong.Contains)
                .Select(setting => $"{CarSetupRules.NameOf(setting).ToLowerInvariant()} {CarSetupRules.ValueOf(setting, setup[setting])} to {CarSetupRules.ValueOf(setting, best[setting])}")
                .ToArray());
    }

    private static IEnumerable<(string, DebriefTone)> Findings(
        CarSetup setup,
        CarSetup best,
        SetupEffect effect,
        double misfit,
        IReadOnlyList<SetupSetting> wrong,
        bool rain)
    {
        if (wrong.Count > 0)
        {
            string settings = string.Join(", ", wrong.Take(3).Select(setting =>
                $"{CarSetupRules.NameOf(setting).ToLowerInvariant()} {TooFar(setting, setup[setting] > best[setting])}"));
            string more = wrong.Count > 3 ? $" and {wrong.Count - 3} more" : string.Empty;
            yield return (Invariant($"{Capital(settings)}{more}: it cost about {misfit:0.00}s a lap."), DebriefTone.Bad);
        }
        else
        {
            yield return ("Every setting suited the driver.", DebriefTone.Good);
        }

        if (Math.Abs(effect.StraightSpeed) >= SmallChange)
        {
            yield return effect.StraightSpeed > 0
                ? ("Set for the straights: better at passing, slower through the corners.", DebriefTone.Plain)
                : ("Set for the corners: harder to pass anyone on the straights.", DebriefTone.Plain);
        }

        int slide = CarSetupRules.SlideWear(setup, best);
        double wear = effect.WearPercent + slide;
        if (Math.Abs(wear) >= SmallChange)
        {
            string balance = effect.Balance switch
            {
                CornerBalance.RearSlides => " The rear slid: too little rear wing for the front.",
                CornerBalance.FrontPushes => " The front pushed wide: too little front wing for the rear.",
                _ => string.Empty
            };
            yield return (
                Invariant($"It wore its tyres {Math.Abs(wear):0}% {(wear > 0 ? "faster" : "slower")}.{balance}"),
                wear < 0 ? DebriefTone.Good : slide >= SmallChange ? DebriefTone.Bad : DebriefTone.Plain);
        }

        if (rain && Math.Abs(effect.WetSeconds) >= 0.2)
        {
            yield return effect.WetSeconds > 0
                ? (Invariant($"In the rain it was nervous: up to {effect.WetSeconds:0.0}s a lap lost."), DebriefTone.Bad)
                : (Invariant($"In the rain it was stable: up to {-effect.WetSeconds:0.0}s a lap gained."), DebriefTone.Good);
        }
    }

    private static string Quote(CarSetup setup, CarSetup best, SetupEffect effect, IReadOnlyList<SetupSetting> wrong, bool rain)
    {
        if (wrong.Count > 0)
        {
            bool high = setup[wrong[0]] > best[wrong[0]];
            return wrong[0] switch
            {
                SetupSetting.FrontWing => high ? "Too much front end. The rear never settled." : "It would not turn in. I was waiting for the front.",
                SetupSetting.RearWing => high ? "Glued in the corners, but a sitting duck on the straights." : "Quick on the straights, but the rear never settled.",
                SetupSetting.Suspension => high ? "Too stiff. It skipped over every kerb." : "Too soft. It rolled in every fast corner.",
                SetupSetting.RideHeight => high ? "It floated through the fast stuff." : "It was hitting the ground all day.",
                SetupSetting.Gearing => high ? "The gears were too long. It bogged down out of slow corners." : "I ran out of revs on every straight.",
                SetupSetting.BrakeBias => high ? "I kept locking the fronts." : "The rear stepped out every time I braked.",
                _ => high ? "The tyres felt like wood. No grip." : "The tyres moved around under me."
            };
        }

        return rain && effect.WetSeconds >= 0.2 ? "Fine in the dry. In the rain I was a passenger."
            : rain && effect.WetSeconds <= -0.2 ? "Good balance. I was happy when the rain came."
            : effect.StraightSpeed >= SmallChange ? "Good on the straights. I could race people."
            : effect.WearPercent <= -SmallChange ? "Kind to its tyres. I could have gone longer."
            : "Good balance. No complaints.";
    }

    private static string TooFar(SetupSetting setting, bool high) => setting switch
    {
        SetupSetting.Suspension => high ? "too firm" : "too soft",
        SetupSetting.Gearing => high ? "too long" : "too short",
        SetupSetting.BrakeBias => high ? "too far forward" : "too far back",
        _ => high ? "too high" : "too low"
    };

    private static IEnumerable<string> NextTimeHere(IReadOnlyList<OwnSetup> own, OwnSetup toSave)
    {
        if (own.Count > 1 && toSave.Changes.Count == 0 && own.Any(car => car.Changes.Count >= 3))
        {
            yield return $"Start both cars from {toSave.Car.ShortName}'s setup.";
        }

        foreach (OwnSetup car in own)
        {
            yield return car.Changes.Count == 0
                ? $"{car.Car.ShortName}: keep these settings."
                : $"{car.Car.ShortName}: {string.Join(", ", car.Changes)}.";
        }

        yield return "If rain is likely, add a click of rear wing.";
    }

    /// <summary>Leaders are on camera all race; a car at the back, or out early, is a guess.</summary>
    private static RivalSetup Estimate(DebriefCar car, int laps)
    {
        CarSetup setup = car.Car.Dialled!;
        int sureness = car.Car.Laps.Count < laps / 2 || car.Car.Position > 15 ? 1 : car.Car.Position > 8 ? 2 : 3;
        // The same race is always misread the same way.
        string about = car.Car.TotalTime.ToString(CultureInfo.InvariantCulture);
        int Read(int click, SetupSetting setting) => Math.Clamp(
            click + CarSetupRules.Taste(car.Car.DriverName, about, setting, 3 - sureness), CarSetup.Minimum, CarSetup.Maximum);
        return new RivalSetup(
            car,
            Read(Wing(setup), SetupSetting.RearWing),
            Read(setup.Gearing, SetupSetting.Gearing),
            sureness == 1 ? null : Read(setup.Suspension, SetupSetting.Suspension),
            sureness);
    }

    private static IEnumerable<SetupNote> FieldNotes(RaceDebrief race, IReadOnlyList<RivalSetup> rivals, OwnSetup own, bool rain)
    {
        if (rivals.Count == 0)
        {
            yield break;
        }

        static string Who(RivalSetup rival) => $"{rival.Car.ShortName}, {rival.Car.Car.TeamName}";
        static string Ended(RivalSetup rival) => rival.Car.Car.Retired ? "did not finish"
            : rival.Car.PlacesGained == 0 ? $"held P{rival.Car.Car.Position}"
            : $"{(rival.Car.PlacesGained > 0 ? "gained" : "lost")} {Math.Abs(rival.Car.PlacesGained)} to finish P{rival.Car.Car.Position}";

        RivalSetup most = rivals.OrderByDescending(rival => rival.Wing).ThenByDescending(rival => rival.Sureness).ThenBy(rival => rival.Car.Car.Position).First();
        RivalSetup least = rivals.OrderBy(rival => rival.Wing).ThenByDescending(rival => rival.Sureness).ThenBy(rival => rival.Car.Car.Position).First();
        yield return new SetupNote("MOST WING", Who(most), $"Wing {most.Wing}: {Ended(most)}.");
        yield return new SetupNote("LEAST WING", Who(least), $"Wing {least.Wing}: {Ended(least)}.");

        int Distance(RivalSetup rival) => Math.Abs(rival.Wing - Wing(own.Setup)) + Math.Abs(rival.Gearing - own.Setup.Gearing) +
            Math.Abs((rival.Suspension ?? 5) - own.Setup.Suspension);
        RivalSetup close = rivals.OrderBy(Distance).ThenBy(rival => Math.Abs(rival.Car.Car.Position - own.Car.Car.Position)).First();
        yield return new SetupNote(
            $"CLOSEST TO {own.Car.ShortName.ToUpperInvariant()}",
            Who(close),
            $"Wing {close.Wing} to your {Wing(own.Setup)}: {Ended(close)}.");

        RivalSetup? quick = rivals.Where(rival => rival.Car.BestLap is not null).MinBy(rival => rival.Car.BestLap);
        if (quick is not null)
        {
            yield return new SetupNote("QUICKEST RIVAL LAP", Who(quick), $"Wing {quick.Wing}, {CarSetupRules.GearingBand(quick.Gearing)} gears: {Ended(quick)}.");
        }

        // Finishers with more wing than the middle of the field against the rest.
        RivalSetup[] finished = rivals.Where(rival => !rival.Car.Car.Retired).OrderBy(rival => rival.Wing).ToArray();
        if (finished.Length == 0)
        {
            yield break;
        }

        int middle = finished[finished.Length / 2].Wing;
        RivalSetup[] high = finished.Where(rival => rival.Wing > middle).ToArray();
        RivalSetup[] low = finished.Where(rival => rival.Wing <= middle).ToArray();
        if (high.Length < 3 || low.Length < 3)
        {
            yield break;
        }

        double difference = high.Average(rival => rival.Car.PlacesGained) - low.Average(rival => rival.Car.PlacesGained);
        string weather = rain ? "With rain about" : "In the dry";
        yield return new SetupNote("READ", string.Empty, Math.Abs(difference) < 1
            ? $"{weather}, wing made little difference to places gained."
            : Invariant($"{weather}, wing {(difference > 0 ? $"{middle + 1} or more" : $"{middle} or less")} did better, by {Math.Abs(difference):0.0} places on average."));
    }

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
