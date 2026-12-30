using System.Diagnostics;
using System.Text;

namespace PaddockMaster.AcceptanceTests;

/// <summary>
/// Plays the real game the way a person does: starts the program in a
/// terminal, reads the screen and presses keys. It always waits to see
/// something before it acts, so a slow machine makes a test slower, not
/// different.
/// </summary>
internal sealed class GamePlayer : IDisposable
{
    public const string Enter = "\r";
    public const string Escape = "\u001b";
    public const string Up = "\u001b[A";
    public const string Down = "\u001b[B";
    public const string Right = "\u001b[C";
    public const string Left = "\u001b[D";

    /// <summary>Far longer than any wait should take; only a stuck game reaches it.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    private readonly PseudoTerminal _terminal;
    private readonly TerminalScreen _screen;
    private readonly object _sync = new();
    private readonly object _typing = new();
    private readonly Thread _reader;

    /// <param name="saves">The folder for this test's careers. Never the player's own.</param>
    public GamePlayer(string saves, int columns, int rows)
    {
        // The release build sets this to play the file that people download.
        string? executable = Environment.GetEnvironmentVariable("PADDOCK_MASTER_EXE");
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";
        string game = Path.Combine(AppContext.BaseDirectory, "PaddockMaster.Cli.dll");
        _screen = new TerminalScreen(columns, rows, Send);
        // "--here": a test plays in its own terminal, never in a window on the desktop.
        _terminal = string.IsNullOrEmpty(executable)
            ? PseudoTerminal.Start(dotnet, new[] { game, "--saves", saves, "--here" }, columns, rows)
            : PseudoTerminal.Start(executable, new[] { "--saves", saves, "--here" }, columns, rows);
        _reader = new Thread(ReadOutput) { IsBackground = true };
        _reader.Start();
    }

    public string Screen
    {
        get
        {
            lock (_sync)
            {
                return string.Join('\n', _screen.Lines);
            }
        }
    }

    public void Press(string key) => Send(key);

    /// <summary>Waits until all of these are on screen together.</summary>
    public void See(params string[] texts) => SeeWithin(Patience, texts);

    public void SeeWithin(TimeSpan patience, params string[] texts) => WaitUntil(
        () =>
        {
            string screen = Screen;
            return texts.All(text => screen.Contains(text, StringComparison.Ordinal));
        },
        $"\"{string.Join("\" and \"", texts)}\" on screen",
        patience);

    /// <summary>Types a line and waits to see it before pressing Enter.</summary>
    public void Type(string text)
    {
        Send(text);
        See(text);
        Send(Enter);
    }

    /// <summary>The last choice of the last list in the order menu of a race or session.</summary>
    public void PickLast(string label)
    {
        Send(Enter);
        See("▸");
        Send(Left);
        Send(Enter);
        See(label);
        Send(Left);
        Send(Enter);
    }

    /// <summary>
    /// Moves the bar to a menu item with the arrow keys and presses Enter.
    /// The bar's place is read off the screen after every key, once it has
    /// come to rest: a screen half redrawn can show no bar, or part of one.
    /// </summary>
    public void Choose(string label)
    {
        for (int step = 0; step < 60; step++)
        {
            (int row, int column, (int Row, int From, int To) bar) = AtRest(label);
            if (bar.Row == row && column >= bar.From && column <= bar.To)
            {
                Send(Enter);
                return;
            }

            // The bar across the whole screen, above the columns, is left first;
            // then the column is matched, then the row.
            bool acrossTheScreen = bar.To - bar.From > _screen.Columns * 2 / 3;
            string key = bar.Row != row && acrossTheScreen ? row > bar.Row ? Down : Up
                : column > bar.To ? Right
                : column < bar.From ? Left
                : row > bar.Row ? Down : Up;
            Send(key);
            WaitUntil(() => Bar() is { } now && now != bar, $"the bar to move towards \"{label}\"", Patience);
        }

        throw Failed($"Could not reach \"{label}\" with the arrow keys.");
    }

    /// <summary>Plays on in a window smaller than the game, after it has said what is missing.</summary>
    public void PlayInASmallWindow()
    {
        See("MAKE ROOM FOR THE PIT WALL", $"{_screen.Columns} of 160");
        Send(Enter);
    }

    public void SeeItClose()
    {
        if (!_terminal.WaitForExit(Patience, out int exitCode))
        {
            throw Failed("The game did not close.");
        }

        Assert.Equal(0, exitCode);
    }

    public void Dispose()
    {
        _terminal.Dispose();
        _reader.Join(TimeSpan.FromSeconds(5));
    }

    /// <summary>Where the item and the bar are, once both have stayed in place for a few looks.</summary>
    private (int Row, int Column, (int Row, int From, int To) Bar) AtRest(string label)
    {
        (int Row, int Column, (int Row, int From, int To) Bar)? last = null;
        int looks = 0;
        WaitUntil(
            () =>
            {
                lock (_sync)
                {
                    (int Row, int Column, (int Row, int From, int To) Bar)? now =
                        Find(label) is { } item && Bar() is { } bar ? (item.Row, item.Column, bar) : null;
                    looks = now is not null && now == last ? looks + 1 : 0;
                    last = now;
                    return looks >= 4;
                }
            },
            $"a menu with \"{label}\"",
            Patience);
        return last!.Value;
    }

    private void Send(string keys)
    {
        lock (_typing)
        {
            _terminal.Input.Write(Encoding.UTF8.GetBytes(keys));
            _terminal.Input.Flush();
        }
    }

    private (int Row, int Column)? Find(string label)
    {
        lock (_sync)
        {
            string[] lines = _screen.Lines;
            // Menus are at the bottom: the same words higher up are a title. An
            // item has a gap or a marker before it; words in a sentence do not,
            // and the line that explains the chosen item has a colon after it.
            for (int row = lines.Length - 1; row >= 0; row--)
            {
                int column = lines[row].IndexOf(label, StringComparison.Ordinal);
                int after = column + label.Length;
                bool explained = column >= 0 && after < lines[row].Length && lines[row][after] == ':';
                if (column >= 2 && !explained && lines[row][column - 1] == ' ' && !char.IsLetterOrDigit(lines[row][column - 2]))
                {
                    return (row, column);
                }
            }

            return null;
        }
    }

    /// <summary>The lit bar under the chosen menu item: the lowest one on screen.</summary>
    private (int Row, int From, int To)? Bar()
    {
        lock (_sync)
        {
            for (int row = _screen.Rows - 1; row >= 0; row--)
            {
                int[] lit = Enumerable.Range(0, _screen.Columns).Where(column => _screen.IsLit(row, column)).ToArray();
                if (lit.Length > 0)
                {
                    return (row, lit[0], lit[^1]);
                }
            }

            return null;
        }
    }

    private void WaitUntil(Func<bool> condition, string what, TimeSpan patience)
    {
        var waited = Stopwatch.StartNew();
        while (!condition())
        {
            if (waited.Elapsed > patience)
            {
                throw Failed($"Waited {patience.TotalSeconds:0} seconds for {what}.");
            }

            Thread.Sleep(20);
        }
    }

    private Xunit.Sdk.XunitException Failed(string message) => new($"{message}\nThe screen shows:\n{Screen}");

    private void ReadOutput()
    {
        var decoder = new UTF8Encoding(false).GetDecoder();
        byte[] bytes = new byte[8192];
        char[] characters = new char[8192];
        try
        {
            int read;
            while ((read = _terminal.Output.Read(bytes)) > 0)
            {
                int count = decoder.GetChars(bytes, 0, read, characters, 0);
                lock (_sync)
                {
                    _screen.Write(characters.AsSpan(0, count));
                }
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The game has closed its terminal.
        }
    }
}
