using System.Text.Json;

namespace PaddockMaster.Cli.Help;

public sealed record HelpTopic(
    string Id,
    string Title,
    IReadOnlyList<string> Aliases,
    IReadOnlyList<string> Body);

public sealed record GlossaryEntry(
    string Term,
    IReadOnlyList<string> Aliases,
    string Meaning);

public sealed record HelpLookup(HelpTopic? Topic, string? Message);

/// <summary>
/// Help topics and the glossary, loaded from content/help.json. Every line
/// fits inside an 80-column frame.
/// </summary>
public sealed class HelpContent
{
    public const int MaxLineWidth = 74;
    public const string GlossaryId = "glossary";
    private const int TermWidth = 14;

    private HelpContent(IReadOnlyList<HelpTopic> topics, IReadOnlyList<GlossaryEntry> glossary)
    {
        Glossary = glossary;
        GlossaryTopic = new HelpTopic(
            GlossaryId,
            "Glossary",
            new[] { "terms", "words" },
            BuildGlossaryBody(glossary));
        Topics = topics.Append(GlossaryTopic).ToArray();
    }

    /// <summary>All topics in index order, the glossary last.</summary>
    public IReadOnlyList<HelpTopic> Topics { get; }

    public IReadOnlyList<GlossaryEntry> Glossary { get; }

    public HelpTopic GlossaryTopic { get; }

    public static string DefaultPath =>
        Path.Combine(AppContext.BaseDirectory, "content", "help.json");

    public static HelpContent Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Help content file was not found.", path);
        }

        return Parse(File.ReadAllText(path));
    }

    public static HelpContent Parse(string json)
    {
        HelpFile? file = JsonSerializer.Deserialize<HelpFile>(
            json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (file?.Topics is null || file.Topics.Count == 0)
        {
            throw new InvalidDataException("Help content has no topics.");
        }

        var topics = new List<HelpTopic>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { GlossaryId };
        foreach (TopicFile topic in file.Topics)
        {
            if (string.IsNullOrWhiteSpace(topic.Id) ||
                string.IsNullOrWhiteSpace(topic.Title) ||
                topic.Body is null || topic.Body.Count == 0)
            {
                throw new InvalidDataException("Every help topic needs an id, a title and a body.");
            }

            string[] aliases = topic.Aliases?.ToArray() ?? Array.Empty<string>();
            foreach (string name in aliases.Prepend(topic.Id))
            {
                if (!names.Add(name))
                {
                    throw new InvalidDataException($"Help topic name `{name}` is used twice.");
                }
            }

            foreach (string line in topic.Body)
            {
                if (line.Length > MaxLineWidth)
                {
                    throw new InvalidDataException(
                        $"Help topic `{topic.Id}` has a line longer than {MaxLineWidth} characters: {line}");
                }
            }

            topics.Add(new HelpTopic(topic.Id, topic.Title, aliases, topic.Body.ToArray()));
        }

        GlossaryEntry[] glossary = (file.Glossary ?? new List<GlossaryFile>())
            .Select(entry => string.IsNullOrWhiteSpace(entry.Term) ||
                string.IsNullOrWhiteSpace(entry.Meaning)
                    ? throw new InvalidDataException("Every glossary entry needs a term and a meaning.")
                    : new GlossaryEntry(
                        entry.Term,
                        entry.Aliases?.ToArray() ?? Array.Empty<string>(),
                        entry.Meaning))
            .ToArray();

        return new HelpContent(topics, glossary);
    }

    /// <summary>
    /// Finds a topic by id, alias or title, then a glossary term, then a
    /// unique prefix. An empty query returns no topic (show the index).
    /// </summary>
    public HelpLookup Find(string? query)
    {
        string text = string.Join(
            ' ',
            (query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (text.Length == 0)
        {
            return new HelpLookup(null, null);
        }

        HelpTopic? exact = Topics.FirstOrDefault(topic => Names(topic).Any(name =>
            name.Equals(text, StringComparison.OrdinalIgnoreCase)));
        if (exact is not null)
        {
            return new HelpLookup(exact, null);
        }

        GlossaryEntry? term = Glossary.FirstOrDefault(entry =>
            entry.Aliases.Prepend(entry.Term).Any(name =>
                name.Equals(text, StringComparison.OrdinalIgnoreCase)));
        if (term is not null)
        {
            return new HelpLookup(TermTopic(term), null);
        }

        HelpTopic[] prefixed = Topics
            .Where(topic => Names(topic).Any(name =>
                name.StartsWith(text, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        if (prefixed.Length == 1)
        {
            return new HelpLookup(prefixed[0], null);
        }

        GlossaryEntry[] terms = Glossary
            .Where(entry => entry.Aliases.Prepend(entry.Term).Any(name =>
                name.StartsWith(text, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        if (prefixed.Length == 0 && terms.Length == 1)
        {
            return new HelpLookup(TermTopic(terms[0]), null);
        }

        return new HelpLookup(null, prefixed.Length + terms.Length > 1
            ? $"`{text}` matches more than one topic. Pick one below."
            : $"No help for `{text}`. Pick a topic below.");
    }

    private HelpTopic TermTopic(GlossaryEntry entry)
    {
        var body = new List<string>();
        body.AddRange(Wrap(entry.Meaning, MaxLineWidth));
        body.Add(string.Empty);
        body.Add("All terms: help glossary");
        return new HelpTopic(GlossaryId, entry.Term, Array.Empty<string>(), body);
    }

    private static IEnumerable<string> Names(HelpTopic topic)
    {
        return topic.Aliases.Prepend(topic.Title).Prepend(topic.Id);
    }

    private static IReadOnlyList<string> BuildGlossaryBody(IReadOnlyList<GlossaryEntry> glossary)
    {
        var lines = new List<string>();
        foreach (GlossaryEntry entry in glossary)
        {
            IReadOnlyList<string> meaning = Wrap(entry.Meaning, MaxLineWidth - TermWidth);
            string term = entry.Term.Length >= TermWidth
                ? entry.Term[..(TermWidth - 2)] + ". "
                : entry.Term.PadRight(TermWidth);
            lines.Add(term + meaning[0]);
            lines.AddRange(meaning.Skip(1).Select(line => new string(' ', TermWidth) + line));
        }

        return lines;
    }

    public static IReadOnlyList<string> Wrap(string text, int width)
    {
        var lines = new List<string>();
        var line = new System.Text.StringBuilder();
        foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length > 0 && line.Length + 1 + word.Length > width)
            {
                lines.Add(line.ToString());
                line.Clear();
            }

            if (line.Length > 0)
            {
                line.Append(' ');
            }

            line.Append(word);
        }

        lines.Add(line.ToString());
        return lines;
    }

    private sealed class HelpFile
    {
        public List<TopicFile>? Topics { get; set; }

        public List<GlossaryFile>? Glossary { get; set; }
    }

    private sealed class TopicFile
    {
        public string? Id { get; set; }

        public string? Title { get; set; }

        public List<string>? Aliases { get; set; }

        public List<string>? Body { get; set; }
    }

    private sealed class GlossaryFile
    {
        public string? Term { get; set; }

        public List<string>? Aliases { get; set; }

        public string? Meaning { get; set; }
    }
}
