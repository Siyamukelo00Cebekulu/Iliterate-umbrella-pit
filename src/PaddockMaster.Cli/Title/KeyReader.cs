namespace PaddockMaster.Cli.Title;

/// <summary>Synchronous key input for full-screen menus; replaced by a script in tests.</summary>
public interface IKeyReader
{
    bool KeyAvailable { get; }

    ConsoleKeyInfo ReadKey();
}

public sealed class ConsoleKeyReader : IKeyReader
{
    public bool KeyAvailable => !Console.IsInputRedirected && Console.KeyAvailable;

    public ConsoleKeyInfo ReadKey() => Console.ReadKey(intercept: true);
}
