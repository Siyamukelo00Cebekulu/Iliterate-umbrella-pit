using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using Spectre.Console;

namespace PaddockMaster.Cli;

/// <summary>
/// The one size the game is drawn at. Every screen shows all it has at
/// <see cref="Width"/> by <see cref="Height"/>, so the game opens a window of
/// that size where it can, and a larger window never stretches a screen.
/// </summary>
public static class GameWindow
{
    public const int Width = 160;
    public const int Height = 51;

    /// <summary>Plays in the terminal the game was started from, whatever its size.</summary>
    public const string HereOption = "--here";

    public static bool Fits(int width, int height) => width >= Width && height >= Height;

    /// <summary>
    /// Starts the game again in a Windows Terminal window of the right size.
    /// False when this terminal will do, or when no window can be opened.
    /// </summary>
    public static bool TryOpen(IReadOnlyList<string> arguments)
    {
        if (!OperatingSystem.IsWindows() ||
            Console.IsInputRedirected || Console.IsOutputRedirected ||
            arguments.Contains(HereOption, StringComparer.OrdinalIgnoreCase) ||
            Fits(Console.WindowWidth, Console.WindowHeight) ||
            // Over a remote connection the window would open on the other computer.
            Environment.GetEnvironmentVariable("SSH_CONNECTION") is not null)
        {
            return false;
        }

        string terminal = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "wt.exe");
        if (!File.Exists(terminal) || Environment.ProcessPath is not string program)
        {
            return false;
        }

        // Started as "dotnet game.dll", the program is dotnet and needs the file too.
        string? library = Path.GetFileNameWithoutExtension(program).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            ? Assembly.GetEntryAssembly()?.Location
            : null;
        try
        {
            using Process? opened = Process.Start(StartInfo(terminal, Environment.CurrentDirectory, program, library, arguments));
            return opened is not null;
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>The command that opens the window at the top of the screen, so its foot stays in view.</summary>
    public static ProcessStartInfo StartInfo(
        string terminal, string folder, string program, string? library, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(terminal) { UseShellExecute = false };
        string[] options =
        {
            "--window", "new", "--size", $"{Width},{Height}", "--pos", ",0",
            "new-tab", "--title", "Paddock Master", "--suppressApplicationTitle", "--startingDirectory", folder
        };
        IEnumerable<string> game = new[] { program }
            .Concat(library is null ? Array.Empty<string>() : new[] { library })
            .Concat(arguments)
            .Append(HereOption);
        foreach (string argument in options.Concat(game))
        {
            // Windows Terminal reads a bare semicolon as the start of another command.
            start.ArgumentList.Add(argument.Replace(";", "\\;"));
        }

        return start;
    }

    /// <summary>Asks the terminal to change its own size. Many on Linux and macOS do; the rest ignore it.</summary>
    public static void AskForSize(TextWriter terminal)
    {
        if (!OperatingSystem.IsWindows())
        {
            terminal.Write($"\u001b[8;{Height};{Width}t");
            terminal.Flush();
        }
    }
}

/// <summary>A terminal that is never wider or higher than <see cref="GameWindow"/>, so every screen keeps to its size.</summary>
public sealed class LockedOutput(IAnsiConsoleOutput terminal) : IAnsiConsoleOutput
{
    public TextWriter Writer => terminal.Writer;

    public bool IsTerminal => terminal.IsTerminal;

    public int Width => Math.Min(GameWindow.Width, terminal.Width);

    public int Height => Math.Min(GameWindow.Height, terminal.Height);

    public void SetEncoding(Encoding encoding) => terminal.SetEncoding(encoding);
}
