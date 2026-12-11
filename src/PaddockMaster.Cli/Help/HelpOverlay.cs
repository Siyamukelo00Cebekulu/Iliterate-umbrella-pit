using PaddockMaster.Cli.RaceDisplay;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.Help;

/// <summary>
/// A full-screen help browser: a topic index and a scrollable topic page.
/// Up/Down move or scroll, Enter opens, Backspace/Left goes back to the
/// index, Esc closes. It only holds state and draws frames, so both the race
/// screen and the management menu can drive it with their own key loop.
/// </summary>
public sealed class HelpOverlay
{
    // Title, blank line, "more" marker and footer.
    private const int ChromeLines = 4;
    private readonly HelpContent _content;
    private readonly Theme _theme;
    private int _selected;
    private int _scroll;
    private int _pageSize = 12;

    public HelpOverlay(HelpContent content, Theme theme)
    {
        _content = content;
        _theme = theme;
    }

    public bool IsOpen { get; private set; }

    public HelpTopic? Topic { get; private set; }

    public string? Message { get; private set; }

    public int Scroll => _scroll;

    public void Open(string? query = null)
    {
        HelpLookup lookup = _content.Find(query);
        IsOpen = true;
        Topic = lookup.Topic;
        Message = lookup.Message;
        _scroll = 0;
        if (Message is not null)
        {
            _selected = 0;
        }

        if (Topic is not null)
        {
            int index = IndexOf(Topic);
            if (index >= 0)
            {
                _selected = index;
            }
        }
    }

    public void Close()
    {
        IsOpen = false;
        Topic = null;
        Message = null;
    }

    /// <summary>Handles one key. Returns false once the overlay has closed.</summary>
    public bool HandleKey(ConsoleKeyInfo key)
    {
        if (!IsOpen)
        {
            return false;
        }

        if (key.Key == ConsoleKey.Escape || key.KeyChar is 'q' or 'Q' or '?')
        {
            Close();
            return false;
        }

        if (Topic is null)
        {
            HandleIndexKey(key);
        }
        else
        {
            HandleTopicKey(key);
        }

        return true;
    }

    public IRenderable Build(int width, int height, string? status = null)
    {
        int innerHeight = Math.Max(4, height - 2);
        _pageSize = Math.Max(1, innerHeight - ChromeLines);
        var lines = new List<string>();
        string title = Topic is null ? "HELP" : $"HELP {Separator} {Topic.Title.ToUpperInvariant()}";
        if (!string.IsNullOrWhiteSpace(status))
        {
            title += $" {Separator} {status}";
        }

        lines.Add(_theme.Header(title));
        lines.Add(string.Empty);
        if (Topic is null)
        {
            AddIndex(lines);
        }
        else
        {
            AddTopic(lines);
        }

        while (lines.Count < innerHeight - 1)
        {
            lines.Add(string.Empty);
        }

        lines.Add(_theme.Muted(Topic is null
            ? "UP/DOWN choose  ENTER open  ESC close"
            : "UP/DOWN scroll  BACKSPACE topics  ESC close"));

        return new Panel(new Markup(string.Join(Environment.NewLine,
            lines.Select(line => line.Length == 0 ? " " : line))))
        {
            Border = _theme.Ascii ? BoxBorder.Ascii : BoxBorder.Double,
            Expand = true,
            Height = height,
            Width = width
        };
    }

    private string Separator => _theme.Ascii ? "-" : "·";

    private void HandleIndexKey(ConsoleKeyInfo key)
    {
        int count = _content.Topics.Count;
        switch (key.Key)
        {
            case ConsoleKey.UpArrow:
                _selected = (_selected + count - 1) % count;
                Message = null;
                break;
            case ConsoleKey.DownArrow:
                _selected = (_selected + 1) % count;
                Message = null;
                break;
            case ConsoleKey.Enter:
            case ConsoleKey.RightArrow:
                Topic = _content.Topics[_selected];
                Message = null;
                _scroll = 0;
                break;
        }
    }

    private void HandleTopicKey(ConsoleKeyInfo key)
    {
        int maxScroll = Math.Max(0, Topic!.Body.Count - _pageSize);
        switch (key.Key)
        {
            case ConsoleKey.UpArrow:
                _scroll = Math.Max(0, _scroll - 1);
                break;
            case ConsoleKey.DownArrow:
                _scroll = Math.Min(maxScroll, _scroll + 1);
                break;
            case ConsoleKey.PageUp:
                _scroll = Math.Max(0, _scroll - _pageSize);
                break;
            case ConsoleKey.PageDown:
            case ConsoleKey.Spacebar:
                _scroll = Math.Min(maxScroll, _scroll + _pageSize);
                break;
            case ConsoleKey.Backspace:
            case ConsoleKey.LeftArrow:
                Topic = null;
                _scroll = 0;
                break;
        }
    }

    private void AddIndex(List<string> lines)
    {
        if (Message is not null)
        {
            lines.Add(_theme.NoColor
                ? Markup.Escape(Message)
                : $"[yellow]{Markup.Escape(Message)}[/]");
        }

        IReadOnlyList<HelpTopic> topics = _content.Topics;
        int room = Math.Max(1, _pageSize - (Message is null ? 0 : 1));
        int first = Math.Clamp(_selected - room + 1, 0, Math.Max(0, topics.Count - room));
        foreach ((HelpTopic topic, int index) in topics
            .Select((topic, index) => (topic, index))
            .Skip(first)
            .Take(room))
        {
            string label = $"{topic.Title,-30}help {topic.Id}";
            lines.Add(index == _selected
                ? SelectedRow($" > {label} ")
                : $"   {Markup.Escape(label)}");
        }
    }

    private void AddTopic(List<string> lines)
    {
        IReadOnlyList<string> body = Topic!.Body;
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, body.Count - _pageSize));
        lines.AddRange(body
            .Skip(_scroll)
            .Take(_pageSize)
            .Select(Markup.Escape));
        if (_scroll + _pageSize < body.Count)
        {
            lines.Add(_theme.Muted(_theme.Ascii ? "  v more" : "  ▼ more"));
        }
        else if (_scroll > 0)
        {
            lines.Add(_theme.Muted(_theme.Ascii ? "  ^ top" : "  ▲ top"));
        }
    }

    private string SelectedRow(string text)
    {
        return _theme.NoColor
            ? Markup.Escape(text)
            : $"[black on yellow]{Markup.Escape(text)}[/]";
    }

    private int IndexOf(HelpTopic topic)
    {
        for (int index = 0; index < _content.Topics.Count; index++)
        {
            if (_content.Topics[index].Id == topic.Id)
            {
                return index;
            }
        }

        return -1;
    }
}
