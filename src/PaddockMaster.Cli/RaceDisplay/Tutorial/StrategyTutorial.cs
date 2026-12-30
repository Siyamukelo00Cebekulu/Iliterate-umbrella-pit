namespace PaddockMaster.Cli.RaceDisplay.Tutorial;

/// <summary>What the player has done on the race strategy screen since it opened.</summary>
public sealed record StrategySignals(
    int PlansLoaded = 0,
    int Moves = 0,
    int Changes = 0,
    int SecondCarPicks = 0,
    int EngineerPlans = 0);

/// <summary>
/// The lessons on the race strategy screen: one card at a time, each asking
/// for one key. A step counts whenever it was done, so one the player has
/// already done is passed over, and nothing stops them from going to the grid.
/// </summary>
public sealed class StrategyTutorial
{
    private static readonly (TutorialStep Card, Func<StrategySignals, bool> Done)[] Lessons =
    {
        (Card(
            "READY PLANS",
            "{READY PLANS} are four ways to run the race. Each time is what the plan",
            "loses to the quickest one, if it stays dry and if it rains.",
            "Press `B` to put the second plan on the car."), now => now.PlansLoaded > 0),
        (Card(
            "THE CAR'S PLAN",
            "Below is the car's own plan: the start tyre, the stop, the tyre after it,",
            "the pace of the first five laps, and when to box if it rains.",
            "Press `DOWN` to move to the next choice."), now => now.Moves > 0),
        (Card(
            "CHANGE A CHOICE",
            "{TYRE LIFE USED} and {FUEL LEFT} follow every change. Past 100% the tyres",
            "are worn out, and a plan marked {no fuel} runs dry before the end.",
            "Press `RIGHT` to change the marked choice."), now => now.Changes > 0),
        (Card(
            "THE SECOND CAR",
            "Each car has its own plan. Two different plans cover more of what the",
            "race can bring; the same plan twice puts both cars at the same risk.",
            "Press `2` to pick car 2."), now => now.SecondCarPicks > 0),
        (Card(
            "THE ENGINEER'S PLAN",
            "The engineer weighs the dry and the rain times by the chance of rain.",
            "When you are not sure, that plan is a safe one.",
            "Press `E` to put it on both cars."), now => now.EngineerPlans > 0),
        (Card(
            "TO THE GRID",
            "Only the start tyre is final. The rest are orders waiting on the pit wall,",
            "and an order you give in the race takes their place.",
            "Press `ENTER` to lock both plans in."), _ => false)
    };

    private int _index;

    public static IReadOnlyList<TutorialStep> Steps { get; } = Lessons.Select(lesson => lesson.Card).ToArray();

    /// <summary>The card on screen. The last one stays until the player leaves for the grid.</summary>
    public TutorialStep Current => Steps[_index];

    /// <summary>1-based number of the card on screen.</summary>
    public int StepNumber => _index + 1;

    public void Update(StrategySignals now)
    {
        while (_index < Lessons.Length - 1 && Lessons[_index].Done(now))
        {
            _index++;
        }
    }

    private static TutorialStep Card(string title, string first, string second, string task) =>
        new(title, new[] { first, second }, task, (_, _) => false);
}
