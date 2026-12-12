namespace PaddockMaster.Core;

public enum NewsKind
{
    /// <summary>A race result.</summary>
    Result,

    /// <summary>A new part spec fitted, or a project that failed.</summary>
    Upgrade,

    /// <summary>A facility built up a level.</summary>
    Facility,

    /// <summary>Parts fitted or worn out.</summary>
    Parts,

    /// <summary>Drivers signed or released.</summary>
    Team,

    /// <summary>What rival teams did.</summary>
    Rival
}

/// <summary>One line of team news, shown on the scrolling ticker. <see cref="Round"/> is 0 before the season.</summary>
public sealed record NewsItem(int Round, NewsKind Kind, string Text);

public static class NewsLog
{
    /// <summary>How many items a save keeps; older ones drop off.</summary>
    public const int Capacity = 24;

    public static IReadOnlyList<NewsItem> Add(IReadOnlyList<NewsItem>? news, NewsItem item)
    {
        return (news ?? Array.Empty<NewsItem>())
            .Append(item)
            .TakeLast(Capacity)
            .ToArray();
    }

    /// <summary>"SPA: Varga wins (Team 3) · Hale P3, Okafor DNF · 15 pts" for the player's team.</summary>
    public static string RaceSummary(string eventName, IReadOnlyList<RaceResult> results, string playerTeam)
    {
        RaceResult? winner = results.FirstOrDefault(result => result.Position == 1);
        string won = winner is null
            ? "race run"
            : winner.TeamName == playerTeam
                ? $"{winner.DriverName ?? winner.TeamName} WINS"
                : $"{winner.DriverName ?? winner.TeamName} wins for {winner.TeamName}";
        RaceResult[] own = results.Where(result => result.TeamName == playerTeam).ToArray();
        string finishes = string.Join(", ", own.Select(result =>
            $"{result.DriverName ?? result.TeamName} {(result.Status == "Retired" ? "DNF" : $"P{result.Position}")}"));
        int points = own.Sum(result => SeasonEngine.GetPoints(result.Position));
        return $"{eventName.ToUpperInvariant()}: {won} · {finishes} · {points} pts";
    }
}
