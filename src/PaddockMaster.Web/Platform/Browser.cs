using System.Runtime.InteropServices.JavaScript;

namespace PaddockMaster.Web.Platform;

/// <summary>The functions wwwroot/game-worker.js gives the game.</summary>
internal static partial class Browser
{
    public const string Module = "browser";

    [JSImport("write", Module)]
    public static partial void Write(string text);

    [JSImport("keyAvailable", Module)]
    public static partial bool KeyAvailable();

    /// <summary>Waits for a key: character, then ConsoleKey from bit 16 and ConsoleModifiers from bit 24.</summary>
    [JSImport("readKey", Module)]
    public static partial int ReadKey();

    [JSImport("sleep", Module)]
    public static partial void Sleep(int milliseconds);

    /// <summary>True once after the page has resized the text.</summary>
    [JSImport("cellsChanged", Module)]
    public static partial bool CellsChanged();

    [JSImport("storedCount", Module)]
    public static partial int StoredCount();

    [JSImport("storedPath", Module)]
    public static partial string StoredPath(int index);

    [JSImport("storedText", Module)]
    public static partial string StoredText(int index);

    [JSImport("storedTime", Module)]
    public static partial double StoredTime(int index);

    [JSImport("store", Module)]
    public static partial void Store(string path, string text, double time);

    [JSImport("forget", Module)]
    public static partial void Forget(string path);
}
