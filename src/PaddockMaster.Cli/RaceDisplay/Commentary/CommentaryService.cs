using System.Text.Json;
using System.Globalization;
using PaddockMaster.Core;

namespace PaddockMaster.Cli.RaceDisplay.Commentary;

public sealed record CommentaryTemplate(string Text, int Importance);

public sealed record CommentaryLine(
    string EventType,
    int? Lap,
    string Text,
    int Importance,
    bool InvolvesPlayer);

public sealed record CommentaryContext(IReadOnlySet<string> PlayerTeamNames);

public sealed class CommentaryService
{
    public const int DefaultMaximumLinesPerTick = 3;
    public const int DefaultBufferCapacity = 200;

    /// <summary>Templates for one car passing its teammate, keyed beside the event types.</summary>
    public const string TeammateOvertakeTemplates = "TeammateOvertakeEvent";

    private readonly IReadOnlyDictionary<string, IReadOnlyList<CommentaryTemplate>> _templates;
    private readonly SeededRandom _random;
    private readonly int _maximumLinesPerTick;
    private readonly int _bufferCapacity;
    private readonly Queue<CommentaryLine> _history = new();
    private readonly Dictionary<string, int> _lastTemplateIndex =
        new(StringComparer.Ordinal);

    public CommentaryService(
        IReadOnlyDictionary<string, IReadOnlyList<CommentaryTemplate>> templates,
        int seed,
        int maximumLinesPerTick = DefaultMaximumLinesPerTick,
        int bufferCapacity = DefaultBufferCapacity)
    {
        ArgumentNullException.ThrowIfNull(templates);
        if (maximumLinesPerTick < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumLinesPerTick));
        }

        if (bufferCapacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(bufferCapacity));
        }

        ValidateTemplates(templates);
        _templates = templates;
        _random = new SeededRandom(seed);
        _maximumLinesPerTick = maximumLinesPerTick;
        _bufferCapacity = bufferCapacity;
    }

    public IReadOnlyList<CommentaryLine> History => _history.ToArray();

    public static CommentaryService Load(
        string path,
        int seed,
        int maximumLinesPerTick = DefaultMaximumLinesPerTick,
        int bufferCapacity = DefaultBufferCapacity)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Commentary template file was not found.", path);
        }

        Dictionary<string, CommentaryTemplate[]>? templates =
            JsonSerializer.Deserialize<Dictionary<string, CommentaryTemplate[]>>(
                File.ReadAllText(path),
                new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
        if (templates is null)
        {
            throw new InvalidDataException("Commentary templates are invalid or empty.");
        }

        var catalog = templates.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<CommentaryTemplate>)pair.Value,
            StringComparer.Ordinal);
        return new CommentaryService(
            catalog,
            seed,
            maximumLinesPerTick,
            bufferCapacity);
    }

    public IReadOnlyList<CommentaryLine> ProcessTick(
        IReadOnlyList<RaceEvent> events,
        CommentaryContext context)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(context);

        var candidates = events
            .Select((raceEvent, index) => CreateCandidate(raceEvent, context, index))
            .Where(candidate => candidate is not null)
            .Select(candidate => candidate!)
            .ToArray();

        CommentaryCandidate[] playerEvents = candidates
            .Where(candidate => candidate.InvolvesPlayer)
            .ToArray();
        int otherSlots = Math.Max(0, _maximumLinesPerTick - playerEvents.Length);
        CommentaryCandidate[] selected = playerEvents
            .Concat(candidates
                .Where(candidate => !candidate.InvolvesPlayer)
                .OrderByDescending(candidate => candidate.Importance)
                .ThenBy(candidate => candidate.Order)
                .Take(otherSlots))
            .OrderBy(candidate => candidate.Order)
            .ToArray();

        var produced = new List<CommentaryLine>(selected.Length);
        foreach (CommentaryCandidate candidate in selected)
        {
            CommentaryTemplate template = SelectTemplate(candidate.TemplateKey);
            string text = template.Text;
            foreach ((string key, string value) in candidate.Values)
            {
                text = text.Replace(
                    $"{{{key}}}",
                    value,
                    StringComparison.Ordinal);
            }

            var line = new CommentaryLine(
                candidate.EventType,
                candidate.Lap,
                text,
                template.Importance,
                candidate.InvolvesPlayer);
            produced.Add(line);
            _history.Enqueue(line);
            while (_history.Count > _bufferCapacity)
            {
                _history.Dequeue();
            }
        }

        return produced;
    }

    private CommentaryCandidate? CreateCandidate(
        RaceEvent raceEvent,
        CommentaryContext context,
        int order)
    {
        return raceEvent switch
        {
            RaceStartedEvent started => Candidate(
                started,
                null,
                new Dictionary<string, string>
                {
                    ["lapCount"] = started.LapCount.ToString(CultureInfo.InvariantCulture),
                    ["entryCount"] = started.EntryCount.ToString(CultureInfo.InvariantCulture)
                },
                involvesPlayer: false,
                order),
            LapCompletedEvent lap when lap.OrderedTeamNames.Count > 0 => Candidate(
                lap,
                lap.Lap,
                new Dictionary<string, string>
                {
                    ["lap"] = lap.Lap.ToString(CultureInfo.InvariantCulture),
                    ["leader"] = lap.OrderedTeamNames[0]
                },
                involvesPlayer: false,
                order),
            PitCompletedEvent pit => Candidate(
                pit,
                null,
                new Dictionary<string, string>
                {
                    ["team"] = pit.TeamName,
                    ["tyre"] = pit.Tyre.ToString().ToLowerInvariant()
                },
                IsPlayerTeam(context, pit.TeamName),
                order),
            PaceChangedEvent pace => Candidate(
                pace,
                null,
                new Dictionary<string, string>
                {
                    ["team"] = pace.TeamName,
                    ["pace"] = pace.PaceMode.ToString().ToLowerInvariant()
                },
                IsPlayerTeam(context, pace.TeamName),
                order),
            MechanicalFailureEvent failure => Candidate(
                failure,
                failure.Lap,
                new Dictionary<string, string>
                {
                    ["team"] = failure.TeamName,
                    ["lap"] = failure.Lap.ToString(CultureInfo.InvariantCulture)
                },
                IsPlayerTeam(context, failure.TeamName),
                order),
            // Teammates are told apart by their drivers; with no names to
            // go on, a swap inside a team is left out.
            OvertakeEvent overtake when string.Equals(
                    overtake.ChallengerTeamName,
                    overtake.OvertakenTeamName,
                    StringComparison.Ordinal) =>
                overtake.ChallengerDriverName is null || overtake.OvertakenDriverName is null
                    ? null
                    : Candidate(
                        overtake,
                        overtake.Lap,
                        new Dictionary<string, string>
                        {
                            ["challenger"] = overtake.ChallengerDriverName,
                            ["overtaken"] = overtake.OvertakenDriverName,
                            ["team"] = overtake.ChallengerTeamName,
                            ["lap"] = overtake.Lap.ToString(CultureInfo.InvariantCulture)
                        },
                        IsPlayerTeam(context, overtake.ChallengerTeamName),
                        order,
                        TeammateOvertakeTemplates),
            OvertakeEvent overtake => Candidate(
                overtake,
                overtake.Lap,
                new Dictionary<string, string>
                {
                    ["challenger"] = overtake.ChallengerTeamName,
                    ["overtaken"] = overtake.OvertakenTeamName,
                    ["lap"] = overtake.Lap.ToString(CultureInfo.InvariantCulture)
                },
                IsPlayerTeam(context, overtake.ChallengerTeamName) ||
                IsPlayerTeam(context, overtake.OvertakenTeamName),
                order),
            IncidentEvent incident => Candidate(
                incident,
                incident.Lap,
                new Dictionary<string, string>
                {
                    ["team"] = incident.TeamName,
                    ["lap"] = incident.Lap.ToString(CultureInfo.InvariantCulture),
                    ["description"] = incident.Description
                },
                IsPlayerTeam(context, incident.TeamName),
                order),
            FlagChangedEvent flag => Candidate(
                flag,
                flag.Lap,
                new Dictionary<string, string>
                {
                    ["lap"] = flag.Lap.ToString(CultureInfo.InvariantCulture),
                    ["description"] = flag.Description
                },
                involvesPlayer: false,
                order),
            WeatherChangedEvent weather => Candidate(
                weather,
                weather.Lap,
                new Dictionary<string, string>
                {
                    ["lap"] = weather.Lap.ToString(CultureInfo.InvariantCulture),
                    ["description"] = weather.Description
                },
                involvesPlayer: false,
                order),
            CarRetiredEvent retired => Candidate(
                retired,
                retired.Lap,
                new Dictionary<string, string>
                {
                    ["team"] = retired.TeamName,
                    ["lap"] = retired.Lap.ToString(CultureInfo.InvariantCulture)
                },
                IsPlayerTeam(context, retired.TeamName),
                order),
            RaceFinishedEvent finished when finished.Results.Count > 0 => Candidate(
                finished,
                null,
                new Dictionary<string, string>
                {
                    ["winner"] = finished.Results
                        .OrderBy(result => result.Position)
                        .First()
                        .TeamName
                },
                finished.Results.Any(result => IsPlayerTeam(context, result.TeamName)),
                order),
            _ => null
        };
    }

    /// <param name="templateKey">
    /// The templates to use when they are not the event type's own, such as
    /// <see cref="TeammateOvertakeTemplates"/>. No templates, no line.
    /// </param>
    private CommentaryCandidate? Candidate(
        RaceEvent raceEvent,
        int? lap,
        IReadOnlyDictionary<string, string> values,
        bool involvesPlayer,
        int order,
        string? templateKey = null)
    {
        string eventType = raceEvent.GetType().Name;
        templateKey ??= eventType;
        if (!_templates.TryGetValue(templateKey, out IReadOnlyList<CommentaryTemplate>? templates))
        {
            return null;
        }

        return new CommentaryCandidate(
            eventType,
            templateKey,
            lap,
            values,
            templates.Max(template => template.Importance),
            involvesPlayer,
            order);
    }

    private CommentaryTemplate SelectTemplate(string templateKey)
    {
        IReadOnlyList<CommentaryTemplate> templates = _templates[templateKey];
        int index;
        if (templates.Count == 1)
        {
            index = 0;
        }
        else if (_lastTemplateIndex.TryGetValue(templateKey, out int previousIndex))
        {
            index = (previousIndex + 1 + _random.NextInt(0, templates.Count - 1)) %
                templates.Count;
        }
        else
        {
            index = _random.NextInt(0, templates.Count);
        }

        _lastTemplateIndex[templateKey] = index;
        return templates[index];
    }

    private static bool IsPlayerTeam(CommentaryContext context, string teamName)
    {
        return context.PlayerTeamNames.Any(name =>
            string.Equals(name, teamName, StringComparison.OrdinalIgnoreCase));
    }

    private static void ValidateTemplates(
        IReadOnlyDictionary<string, IReadOnlyList<CommentaryTemplate>> templates)
    {
        if (templates.Count == 0)
        {
            throw new InvalidDataException("At least one commentary event template is required.");
        }

        foreach ((string eventType, IReadOnlyList<CommentaryTemplate> variants) in templates)
        {
            if (string.IsNullOrWhiteSpace(eventType) ||
                variants.Count == 0 ||
                variants.Any(template =>
                    string.IsNullOrWhiteSpace(template.Text) ||
                    template.Importance is < 1 or > 5))
            {
                throw new InvalidDataException(
                    $"Commentary templates for `{eventType}` must have text and importance from 1 to 5.");
            }
        }
    }

    private sealed record CommentaryCandidate(
        string EventType,
        string TemplateKey,
        int? Lap,
        IReadOnlyDictionary<string, string> Values,
        int Importance,
        bool InvolvesPlayer,
        int Order);
}
