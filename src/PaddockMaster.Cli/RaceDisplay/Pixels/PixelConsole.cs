using System.Text;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace PaddockMaster.Cli.RaceDisplay.Pixels;

/// <summary>
/// A console that can show pictures. Spectre.Console writes a frame in many
/// small pieces; here they are kept until the frame is whole, the picture is
/// woven in (<see cref="PixelScreen.Weave"/>) and it goes out in one write.
/// </summary>
public sealed class PixelConsole : IAnsiConsole
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);
    private readonly IAnsiConsole _console;
    private readonly FrameWriter _writer;

    /// <param name="like">The console to stand in for: same size, same colours.</param>
    public PixelConsole(IAnsiConsole like, TextWriter terminal, PixelScreen pixels)
    {
        _writer = new FrameWriter(terminal, pixels);
        _console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.Yes,
            ColorSystem = (ColorSystemSupport)like.Profile.Capabilities.ColorSystem,
            Interactive = like.Profile.Capabilities.Interactive ? InteractionSupport.Yes : InteractionSupport.No,
            Out = new FrameOutput(_writer, like.Profile.Out)
        });
        _console.Profile.Capabilities.Unicode = like.Profile.Capabilities.Unicode;
    }

    public Profile Profile => _console.Profile;

    public IAnsiConsoleCursor Cursor => _console.Cursor;

    public IAnsiConsoleInput Input => _console.Input;

    public IExclusivityMode ExclusivityMode => _console.ExclusivityMode;

    public RenderPipeline Pipeline => _console.Pipeline;

    public void Clear(bool home) => _console.Clear(home);

    public void Write(IRenderable renderable) => _writer.Frame(() => _console.Write(renderable));

    public void WriteAnsi(Action<AnsiWriter> action) => _writer.Frame(() => _console.WriteAnsi(action));

    /// <summary>
    /// Asks the terminal what it can show. Asked before every race: since the
    /// last one the window may have been zoomed, or images switched on.
    /// </summary>
    public static void Ask(PixelScreen pixels)
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            return;
        }

        pixels.Ask(
            Console.Out,
            () => Console.KeyAvailable ? Console.ReadKey(intercept: true).KeyChar : null,
            Console.WindowWidth,
            Console.WindowHeight,
            Patience);
    }

    private sealed class FrameOutput(TextWriter writer, IAnsiConsoleOutput like) : IAnsiConsoleOutput
    {
        public TextWriter Writer => writer;

        public bool IsTerminal => like.IsTerminal;

        public int Width => like.Width;

        public int Height => like.Height;

        public void SetEncoding(Encoding encoding) => like.SetEncoding(encoding);
    }

    private sealed class FrameWriter(TextWriter terminal, PixelScreen pixels) : TextWriter
    {
        private readonly object _gate = new();
        private readonly StringBuilder _frame = new();
        private bool _open;

        public override Encoding Encoding => terminal.Encoding;

        public void Frame(Action write)
        {
            lock (_gate)
            {
                bool outer = !_open;
                _open = true;
                try
                {
                    write();
                }
                finally
                {
                    if (outer)
                    {
                        _open = false;
                        terminal.Write(pixels.Weave(_frame.ToString()));
                        terminal.Flush();
                        _frame.Clear();
                    }
                }
            }
        }

        public override void Write(char value) => Write(value.ToString());

        public override void Write(char[] buffer, int index, int count) => Write(new string(buffer, index, count));

        public override void Write(string? value)
        {
            lock (_gate)
            {
                if (_open)
                {
                    _frame.Append(value);
                }
                else
                {
                    terminal.Write(value);
                }
            }
        }

        public override void Flush()
        {
            if (!_open)
            {
                terminal.Flush();
            }
        }
    }
}
