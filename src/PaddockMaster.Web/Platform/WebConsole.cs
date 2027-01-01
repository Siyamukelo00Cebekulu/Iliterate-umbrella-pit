using System.Text;
using Spectre.Console;

namespace PaddockMaster.Web.Platform;

/// <summary>
/// System.Console for a game in a web page. The game runs in a web worker,
/// which may wait for a key without freezing the page.
/// </summary>
public static class WebConsole
{
    private static readonly PageWriter Page = new();

    public static bool IsInputRedirected => false;

    public static bool IsOutputRedirected => false;

    /// <summary>The page always shows the game's own size and makes the text fit the window.</summary>
    public static int WindowWidth => Cli.GameWindow.Width;

    public static int WindowHeight => Cli.GameWindow.Height;

    public static Encoding OutputEncoding { get; set; } = Encoding.UTF8;

    public static TextWriter Out => Page;

    public static TextWriter Error => System.Console.Error;

    /// <summary>Never raised: Ctrl+C copies in a browser.</summary>
    public static event ConsoleCancelEventHandler? CancelKeyPress
    {
        add { }
        remove { }
    }

    public static bool KeyAvailable
    {
        get
        {
            CatchUp();
            return Browser.KeyAvailable();
        }
    }

    public static ConsoleKeyInfo ReadKey(bool intercept)
    {
        CatchUp();
        int key = Browser.ReadKey();
        var modifiers = (ConsoleModifiers)(key >> 24);
        return new ConsoleKeyInfo(
            (char)(key & 0xFFFF),
            (ConsoleKey)((key >> 16) & 0xFF),
            modifiers.HasFlag(ConsoleModifiers.Shift),
            modifiers.HasFlag(ConsoleModifiers.Alt),
            modifiers.HasFlag(ConsoleModifiers.Control));
    }

    public static void Clear() => Page.Write("\u001b[2J\u001b[3J\u001b[H");

    public static void WriteLine(string text) => Page.Write(text + "\n");

    /// <summary>Before the game waits, the page gets what was drawn and what was saved.</summary>
    internal static void CatchUp()
    {
        Page.Flush();
        CareerStorage.Keep();
    }

    /// <summary>Collects small writes, so the page gets whole frames.</summary>
    private sealed class PageWriter : TextWriter
    {
        private readonly StringBuilder _pending = new();

        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value) => _pending.Append(value);

        public override void Write(char[] buffer, int index, int count) => _pending.Append(buffer, index, count);

        public override void Write(string? value) => _pending.Append(value);

        public override void Flush()
        {
            if (_pending.Length > 0)
            {
                Browser.Write(_pending.ToString());
                _pending.Clear();
            }
        }
    }
}

public static class WebThread
{
    public static void Sleep(TimeSpan time) => Sleep((int)time.TotalMilliseconds);

    public static void Sleep(int milliseconds)
    {
        WebConsole.CatchUp();
        Browser.Sleep(milliseconds);
    }
}

/// <summary>Spectre.Console's output, without the console calls a browser lacks.</summary>
public sealed class WebConsoleOutput(TextWriter writer) : IAnsiConsoleOutput
{
    public TextWriter Writer => writer;

    public bool IsTerminal => true;

    public int Width => WebConsole.WindowWidth;

    public int Height => WebConsole.WindowHeight;

    public void SetEncoding(Encoding encoding)
    {
    }
}
